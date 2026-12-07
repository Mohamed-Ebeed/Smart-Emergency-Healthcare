using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Operator;

public sealed class AiTriageViewModel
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
