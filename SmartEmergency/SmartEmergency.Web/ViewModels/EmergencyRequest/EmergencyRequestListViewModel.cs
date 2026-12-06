using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.EmergencyRequest;

public class EmergencyRequestListViewModel
{
    public IReadOnlyList<EmergencyRequestListItemViewModel> Requests { get; set; }
        = Array.Empty<EmergencyRequestListItemViewModel>();

    public string? ErrorMessage { get; set; }
}

public class EmergencyRequestListItemViewModel
{
    public long EmergencyRequestId { get; set; }
    public string EmergencyTypeName { get; set; } = string.Empty;
    public Priority? Priority { get; set; }
    public string PriorityText { get; set; } = string.Empty;
    public string PriorityBadgeClass { get; set; } = string.Empty;
    public RequestStatus CurrentStatus { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public string StatusBadgeClass { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? AddressText { get; set; }
    public bool CanCancel { get; set; }
}
