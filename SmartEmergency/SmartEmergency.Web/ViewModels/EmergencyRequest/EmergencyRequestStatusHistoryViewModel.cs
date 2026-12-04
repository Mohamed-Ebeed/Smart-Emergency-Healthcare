using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.EmergencyRequest;

/// <summary>
/// Kept as a separate model so a status-history section can be reused
/// (for example in a future live-refresh partial).
/// </summary>
public class EmergencyRequestStatusHistoryViewModel
{
    public long EmergencyRequestId { get; set; }
    public RequestStatus Status { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public string StatusBadgeClass { get; set; } = string.Empty;
    public string? ChangedByUserId { get; set; }
    public string? Notes { get; set; }
    public DateTime ChangedAt { get; set; }
}
