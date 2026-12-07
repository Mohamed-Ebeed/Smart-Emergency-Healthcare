using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SmartEmergency.Application.Common.Interfaces;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.API.Services;

public sealed class GeminiTriageService : IAiTriageService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly IAppDbContext _db;
    private readonly ILogger<GeminiTriageService> _logger;

    public GeminiTriageService(
        HttpClient httpClient,
        IConfiguration configuration,
        IAppDbContext db,
        ILogger<GeminiTriageService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _db = db;
        _logger = logger;
    }

    public async Task<AiTriageResultDto> AnalyzeAsync(long requestId, CancellationToken cancellationToken = default)
    {
        var request = await _db.EmergencyRequests.AsNoTracking()
            .FirstOrDefaultAsync(x => x.EmergencyRequestId == requestId, cancellationToken);

        if (request is null)
            throw new KeyNotFoundException("Emergency request not found.");

        var apiKey = _configuration["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new AiTriageResultDto
            {
                Available = false,
                Message = "AI triage is not configured. Add the Gemini API key to the API project's user-secrets or environment variables."
            };
        }

        var emergencyTypes = await _db.EmergencyTypes.AsNoTracking()
            .OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var departments = await _db.Departments.AsNoTracking()
            .Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(cancellationToken);

        if (emergencyTypes.Count == 0)
        {
            return new AiTriageResultDto
            {
                Available = false,
                Message = "AI triage is unavailable because no emergency types are configured."
            };
        }

        var safeDescription = RedactPotentialIdentifiers(request.Description ?? string.Empty);
        if (string.IsNullOrWhiteSpace(safeDescription))
        {
            return new AiTriageResultDto
            {
                Available = false,
                Message = "The description is empty after privacy filtering. Please provide the symptoms without personal names, phone numbers, email addresses, or addresses."
            };
        }

        var prompt = BuildPrompt(safeDescription, emergencyTypes.Select(x => x.Name), departments.Select(x => x.Name));
        var model = _configuration["Gemini:Model"];
        if (string.IsNullOrWhiteSpace(model))
        {
            return Unavailable(
                "AI triage is not fully configured. Set Gemini:Model to a model currently enabled for your Google AI Studio API key.");
        }

        var endpoint = "https://generativelanguage.googleapis.com/v1beta/interactions";
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint);
        message.Headers.Add("x-goog-api-key", apiKey);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Content = new StringContent(
            JsonSerializer.Serialize(new
            {
                model,
                input = prompt,
                store = false,
                response_format = new
                {
                    type = "text",
                    mime_type = "application/json",
                    schema = new
                    {
                        type = "object",
                        properties = new
                        {
                            emergencyType = new { type = "string" },
                            priority = new { type = "string", @enum = new[] { "Low", "Medium", "High", "Critical" } },
                            department = new { type = "string" },
                            confidenceScore = new { type = "number" },
                            reasoningSummary = new { type = "string" }
                        },
                        required = new[] { "emergencyType", "priority", "department", "confidenceScore", "reasoningSummary" },
                        additionalProperties = false
                    }
                }
            }),
            Encoding.UTF8,
            "application/json");

        try
        {
            using var response = await _httpClient.SendAsync(message, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var providerError = TryGetProviderError(responseBody);
                _logger.LogWarning(
                    "Gemini triage failed. HTTP {StatusCode}; provider error: {ProviderError}",
                    (int)response.StatusCode,
                    providerError ?? "No provider error message was returned.");

                var userMessage = response.StatusCode switch
                {
                    System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                        "Gemini rejected the API key or its permissions. Check the Gemini API key in SmartEmergency.API User Secrets.",
                    System.Net.HttpStatusCode.TooManyRequests =>
                        "Gemini rate limit or quota reached. Check the API quota and try again later.",
                    System.Net.HttpStatusCode.BadRequest =>
                        "Gemini rejected the request. Check the API model and request configuration; the detailed reason is in the API Output log.",
                    _ =>
                        "Gemini is temporarily unavailable. The detailed provider error is in the API Output log."
                };

                return Unavailable(userMessage + " The emergency request has not been changed.");
            }

            var generatedText = ExtractInteractionText(responseBody);
            var output = JsonSerializer.Deserialize<GeminiTriageOutput>(
                StripJsonFences(generatedText),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (output is null)
                throw new JsonException("Gemini returned an empty triage result.");

            var suggestedType = emergencyTypes.FirstOrDefault(x =>
                string.Equals(x.Name, output.EmergencyType, StringComparison.OrdinalIgnoreCase));
            var suggestedDepartment = departments.FirstOrDefault(x =>
                string.Equals(x.Name, output.Department, StringComparison.OrdinalIgnoreCase));

            if (!Enum.TryParse<Priority>(output.Priority, true, out var suggestedPriority) ||
                !Enum.IsDefined(suggestedPriority))
                suggestedPriority = request.Priority ?? Priority.Medium;

            var confidence = Math.Clamp(output.ConfidenceScore, 0m, 1m);
            var summary = string.IsNullOrWhiteSpace(output.ReasoningSummary)
                ? "AI-generated suggestion. A qualified staff member must review the case."
                : output.ReasoningSummary.Trim();
            if (summary.Length > 1000)
                summary = summary[..1000];

            var result = new AITriageResult
            {
                EmergencyRequestId = requestId,
                SuggestedEmergencyTypeId = suggestedType?.EmergencyTypeId,
                SuggestedPriority = suggestedPriority,
                SuggestedDepartmentId = suggestedDepartment?.DepartmentId,
                ConfidenceScore = confidence,
                ReasoningSummary = summary,
                CreatedAt = DateTime.UtcNow
            };

            _db.AITriageResults.Add(result);
            await _db.SaveChangesAsync(cancellationToken);

            return new AiTriageResultDto
            {
                Available = true,
                Message = "AI suggestions are ready for human review. This is not a medical diagnosis and has not changed the emergency request.",
                AITriageResultId = result.AITriageResultId,
                SuggestedEmergencyTypeId = result.SuggestedEmergencyTypeId,
                SuggestedEmergencyType = suggestedType?.Name,
                SuggestedPriority = result.SuggestedPriority,
                SuggestedDepartmentId = result.SuggestedDepartmentId,
                SuggestedDepartment = suggestedDepartment?.Name,
                ConfidenceScore = result.ConfidenceScore,
                ReasoningSummary = result.ReasoningSummary,
                CreatedAt = result.CreatedAt
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Gemini triage timed out for request {RequestId}.", requestId);
            return Unavailable("The AI service timed out. The emergency request has not been changed; continue with normal operator review.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Gemini network request failed for request {RequestId}.", requestId);
            return Unavailable("The AI service could not be reached. The emergency request has not been changed; continue with normal operator review.");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Gemini returned an invalid response for request {RequestId}.", requestId);
            return Unavailable("The AI service returned an invalid response. Check the API Output log for details. The emergency request has not been changed.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Unexpected error during Gemini triage for request {RequestId}.", requestId);
            return Unavailable("AI analysis could not be completed because of an internal API error. Check the API Output log. The emergency request has not been changed.");
        }
    }

    public async Task ApproveAsync(
        long requestId,
        long aiTriageResultId,
        string operatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            throw new UnauthorizedAccessException("The reviewing operator could not be identified.");

        var request = await _db.EmergencyRequests
            .FirstOrDefaultAsync(
                x => x.EmergencyRequestId == requestId,
                cancellationToken);

        if (request is null)
            throw new KeyNotFoundException("Emergency request not found.");

        if (request.CurrentStatus is not RequestStatus.Submitted and not RequestStatus.Confirmed)
        {
            throw new InvalidOperationException(
                "AI suggestions can only be approved before the request is sent to a hospital or assigned to an ambulance.");
        }

        var hasActiveAmbulanceAssignment = await _db.AmbulanceAssignments
            .AnyAsync(x =>
                x.EmergencyRequestId == requestId &&
                x.CompletedAt == null &&
                x.AssignmentStatus == AssignmentStatus.Accepted,
                cancellationToken);

        if (hasActiveAmbulanceAssignment)
            throw new InvalidOperationException("AI suggestions cannot be applied after an ambulance has been assigned.");

        var aiResult = await _db.AITriageResults
            .FirstOrDefaultAsync(
                x => x.AITriageResultId == aiTriageResultId &&
                     x.EmergencyRequestId == requestId,
                cancellationToken);

        if (aiResult is null)
            throw new KeyNotFoundException("The selected AI triage result was not found for this emergency request.");

        if (!aiResult.SuggestedEmergencyTypeId.HasValue ||
            !aiResult.SuggestedPriority.HasValue ||
            !aiResult.SuggestedDepartmentId.HasValue ||
            !Enum.IsDefined(aiResult.SuggestedPriority.Value))
        {
            throw new InvalidOperationException(
                "This AI result is missing a valid emergency type, priority, or department and cannot be approved.");
        }

        var emergencyType = await _db.EmergencyTypes
            .FirstOrDefaultAsync(
                x => x.EmergencyTypeId == aiResult.SuggestedEmergencyTypeId.Value,
                cancellationToken);

        var department = await _db.Departments
            .FirstOrDefaultAsync(
                x => x.DepartmentId == aiResult.SuggestedDepartmentId.Value && x.IsActive,
                cancellationToken);

        if (emergencyType is null || department is null)
            throw new InvalidOperationException("The suggested emergency type or department is no longer available.");

        var now = DateTime.UtcNow;

        var previousDepartmentAssignments = await _db.CaseDepartmentAssignments
            .Where(x =>
                x.EmergencyRequestId == requestId &&
                (x.AssignmentStatus == AssignmentStatus.Pending ||
                 x.AssignmentStatus == AssignmentStatus.Accepted))
            .ToListAsync(cancellationToken);

        foreach (var assignment in previousDepartmentAssignments)
            assignment.AssignmentStatus = AssignmentStatus.Cancelled;

        request.EmergencyTypeId = emergencyType.EmergencyTypeId;
        request.Priority = aiResult.SuggestedPriority;

        _db.CaseDepartmentAssignments.Add(new CaseDepartmentAssignment
        {
            EmergencyRequestId = requestId,
            DepartmentId = department.DepartmentId,
            AssignedByUserId = operatorId,
            AssignedAt = now,
            AssignmentStatus = AssignmentStatus.Accepted
        });

        _db.EmergencyReviewDecisions.Add(new EmergencyReviewDecision
        {
            EmergencyRequestId = requestId,
            OperatorId = operatorId,
            ConfirmedEmergencyTypeId = emergencyType.EmergencyTypeId,
            ConfirmedPriority = aiResult.SuggestedPriority,
            Decision = "ApprovedAI",
            Notes = $"Approved AI triage result #{aiResult.AITriageResultId}. {aiResult.ReasoningSummary}",
            ReviewedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
    }

    private static string? TryGetProviderError(string responseBody)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
            {
                var value = message.GetString();
                return string.IsNullOrWhiteSpace(value)
                    ? null
                    : value.Length <= 500 ? value : value[..500];
            }
        }
        catch (JsonException)
        {
            // Do not log an unstructured provider response.
        }

        return null;
    }

    private static AiTriageResultDto Unavailable(string message) =>
        new() { Available = false, Message = message };

    private static string BuildPrompt(string description, IEnumerable<string> emergencyTypes, IEnumerable<string> departments)
    {
        var types = string.Join(", ", emergencyTypes);
        var departmentNames = string.Join(", ", departments);
        return $"""
            You are an assistive emergency-intake classification tool, not a doctor.
            Analyze only the anonymized emergency description. Do not diagnose or invent facts.
            Choose EmergencyType only from this exact list: [{types}].
            Choose Department only from this exact list: [{departmentNames}]. If none fits, return an empty string.
            Priority must be exactly Low, Medium, High, or Critical.
            ConfidenceScore must be a number from 0 to 1 and describes classification confidence, not clinical certainty.
            Return only valid JSON with properties emergencyType, priority, department, confidenceScore, reasoningSummary.
            reasoningSummary must be brief and based only on the supplied description.
            Emergency description:
            {description}
            """;
    }

    private static string RedactPotentialIdentifiers(string value)
    {
        var redacted = Regex.Replace(value,
            @"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}",
            "[REDACTED_EMAIL]", RegexOptions.IgnoreCase);
        redacted = Regex.Replace(redacted,
            @"(?<!\w)(?:\+?\d[\d\s().-]{7,}\d)(?!\w)",
            "[REDACTED_PHONE_OR_NUMBER]");
        redacted = Regex.Replace(redacted,
            @"(?i)\b(?:my name is|patient name|name)\s*[:is-]*\s*[\p{L}][\p{L}\s'-]{1,50}",
            "[REDACTED_NAME]");
        redacted = Regex.Replace(redacted,
            @"(?i)\b(?:my address is|home address|address)\s*[:is-]*\s*[^,;\n]{3,100}",
            "[REDACTED_ADDRESS]");
        return redacted.Trim();
    }

    private static string ExtractInteractionText(string responseBody)
    {
        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;

        if (root.TryGetProperty("output_text", out var outputText) &&
            outputText.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(outputText.GetString()))
        {
            return outputText.GetString()!;
        }

        if (root.TryGetProperty("steps", out var steps) &&
            steps.ValueKind == JsonValueKind.Array)
        {
            var textParts = new List<string>();
            foreach (var step in steps.EnumerateArray())
            {
                if (!step.TryGetProperty("type", out var stepType) ||
                    !string.Equals(stepType.GetString(), "model_output", StringComparison.OrdinalIgnoreCase) ||
                    !step.TryGetProperty("content", out var content) ||
                    content.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var part in content.EnumerateArray())
                {
                    if (part.TryGetProperty("type", out var partType) &&
                        string.Equals(partType.GetString(), "text", StringComparison.OrdinalIgnoreCase) &&
                        part.TryGetProperty("text", out var text) &&
                        text.ValueKind == JsonValueKind.String)
                    {
                        textParts.Add(text.GetString() ?? string.Empty);
                    }
                }
            }

            var combined = string.Concat(textParts);
            if (!string.IsNullOrWhiteSpace(combined))
                return combined;
        }

        throw new JsonException("Gemini interaction did not contain model output text.");
    }

    private static string StripJsonFences(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstLineEnd = text.IndexOf('\n');
            if (firstLineEnd >= 0)
                text = text[(firstLineEnd + 1)..];
            if (text.EndsWith("```", StringComparison.Ordinal))
                text = text[..^3];
        }
        return text.Trim();
    }

    private sealed class GeminiTriageOutput
    {
        public string EmergencyType { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public decimal ConfidenceScore { get; set; }
        public string ReasoningSummary { get; set; } = string.Empty;
    }
}
