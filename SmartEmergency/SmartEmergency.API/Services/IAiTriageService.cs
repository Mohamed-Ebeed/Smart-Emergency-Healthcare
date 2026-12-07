using SmartEmergency.Domain.Enums;

namespace SmartEmergency.API.Services;

public sealed class AiTriageResultDto
{
    public bool Available { get; set; }
    public string? Message { get; set; }
    public long? AITriageResultId { get; set; }
    public int? SuggestedEmergencyTypeId { get; set; }
    public string? SuggestedEmergencyType { get; set; }
    public Priority? SuggestedPriority { get; set; }
    public int? SuggestedDepartmentId { get; set; }
    public string? SuggestedDepartment { get; set; }
    public decimal? ConfidenceScore { get; set; }
    public string? ReasoningSummary { get; set; }
    public DateTime? CreatedAt { get; set; }
}

public interface IAiTriageService
{
    Task<AiTriageResultDto> AnalyzeAsync(
        long requestId,
        CancellationToken cancellationToken = default);

    Task ApproveAsync(
        long requestId,
        long aiTriageResultId,
        string operatorId,
        CancellationToken cancellationToken = default);
}
