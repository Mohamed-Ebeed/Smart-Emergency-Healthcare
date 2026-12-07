using Microsoft.AspNetCore.SignalR;
using SmartEmergency.Application.Notifications.Interfaces;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.API.Hubs;

public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<EmergencyHub> _hub;
    private readonly ILogger<SignalRRealtimeNotifier> _logger;

    public SignalRRealtimeNotifier(
        IHubContext<EmergencyHub> hub,
        ILogger<SignalRRealtimeNotifier> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public Task RequestStatusChangedAsync(
        long requestId,
        RequestStatus status,
        CancellationToken ct = default)
    {
        return SendAsync(
            "RequestStatusChanged",
            new
            {
                requestId,
                status = status.ToString(),
                changedAt = DateTime.UtcNow
            },
            ct,
            EmergencyHub.RequestGroup(requestId),
            StaffGroups());
    }

    public Task HospitalAssignmentChangedAsync(
        int hospitalId,
        long requestId,
        long assignmentId,
        AssignmentStatus status,
        CancellationToken ct = default)
    {
        return SendAsync(
            "HospitalAssignmentChanged",
            new
            {
                hospitalId,
                requestId,
                assignmentId,
                status = status.ToString()
            },
            ct,
            EmergencyHub.HospitalGroup(hospitalId),
            EmergencyHub.RequestGroup(requestId),
            StaffGroups());
    }

    public Task AmbulanceChangedAsync(
        int ambulanceId,
        int hospitalId,
        AmbulanceStatus status,
        decimal? latitude,
        decimal? longitude,
        long? requestId,
        CancellationToken ct = default)
    {
        var groups = new List<string>
        {
            StaffGroups(),
            EmergencyHub.HospitalGroup(hospitalId)
        };

        if (requestId.HasValue)
        {
            groups.Add(
                EmergencyHub.RequestGroup(requestId.Value));
        }

        return SendAsync(
            "AmbulanceChanged",
            new
            {
                ambulanceId,
                hospitalId,
                status = status.ToString(),
                latitude,
                longitude,
                requestId
            },
            ct,
            groups.ToArray());
    }

    private static string StaffGroups()
        => EmergencyHub.RoleGroup(Roles.Operator);

    private async Task SendAsync(
        string eventName,
        object payload,
        CancellationToken ct,
        params string[] groups)
    {
        try
        {
            var allGroups = groups
                .Append(EmergencyHub.RoleGroup(Roles.Admin))
                .Distinct()
                .ToList();

            await _hub.Clients
                .Groups(allGroups)
                .SendAsync(eventName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Live update {EventName} was not sent.",
                eventName);
        }
    }
}

public class SignalRNotificationSender : INotificationSender
{
    private readonly IHubContext<EmergencyHub> _hub;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SignalRNotificationSender> _logger;

    public SignalRNotificationSender(
        IHubContext<EmergencyHub> hub,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<SignalRNotificationSender> logger)
    {
        _hub = hub;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<bool> SendAsync(
        string recipient,
        string title,
        string message,
        NotificationChannel channel,
        CancellationToken cancellationToken = default)
    {
        if (channel == NotificationChannel.InApp)
            return await SendInAppAsync(recipient, title, message, cancellationToken);

        if (channel == NotificationChannel.SMS)
            return await SendSmsAsync(recipient, $"{title}: {message}", cancellationToken);

        // Email is not reported as sent until an email provider is configured.
        return false;
    }

    private async Task<bool> SendInAppAsync(
        string recipient, string title, string message, CancellationToken ct)
    {
        try
        {
            await _hub.Clients.User(recipient)
                .SendAsync("Notification", new { title, message }, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "In-app notification was not sent.");
            return false;
        }
    }

    private async Task<bool> SendSmsAsync(string recipient, string message, CancellationToken ct)
    {
        var accountSid = _configuration["Twilio:AccountSid"];
        var authToken = _configuration["Twilio:AuthToken"];
        var fromNumber = _configuration["Twilio:FromNumber"];

        if (string.IsNullOrWhiteSpace(accountSid) ||
            string.IsNullOrWhiteSpace(authToken) ||
            string.IsNullOrWhiteSpace(fromNumber))
        {
            _logger.LogWarning("SMS was not sent because Twilio credentials are not configured.");
            return false;
        }

        var normalizedPhone = recipient.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedPhone, @"^\+[1-9]\d{7,14}$"))
        {
            _logger.LogWarning("SMS was not sent because the recipient phone number is not in E.164 format.");
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(accountSid)}/Messages.json");

            var credentials = Convert.ToBase64String(
                System.Text.Encoding.ASCII.GetBytes($"{accountSid}:{authToken}"));
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);

            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = normalizedPhone,
                ["From"] = fromNumber,
                ["Body"] = message
            });

            using var client = _httpClientFactory.CreateClient();
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var providerResponse = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning(
                    "Twilio rejected an SMS request with status {StatusCode}. Provider response: {ProviderResponse}",
                    (int)response.StatusCode, providerResponse);
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "SMS provider request failed.");
            return false;
        }
    }
}
