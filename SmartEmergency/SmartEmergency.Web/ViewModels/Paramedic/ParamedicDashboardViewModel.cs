using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Paramedic;

public class ParamedicDashboardViewModel
{
    public IReadOnlyList<ParamedicAssignmentViewModel> Assignments { get; set; }
        = Array.Empty<ParamedicAssignmentViewModel>();

    public string? ErrorMessage { get; set; }
}

public class ParamedicAssignmentViewModel
{
    public long AssignmentId { get; set; }
    public long EmergencyRequestId { get; set; }
    public int AmbulanceId { get; set; }
    public string VehicleNumber { get; set; } = string.Empty;
    public string ParamedicName { get; set; } = string.Empty;

    public AssignmentStatus AssignmentStatus { get; set; }
    public string AssignmentStatusText { get; set; } = string.Empty;
    public string AssignmentStatusBadgeClass { get; set; } = string.Empty;

    public RequestStatus? RequestStatus { get; set; }
    public string RequestStatusText { get; set; } = string.Empty;
    public string RequestStatusBadgeClass { get; set; } = string.Empty;

    public string EmergencyTypeName { get; set; } = string.Empty;
    public Priority? Priority { get; set; }
    public string PriorityText { get; set; } = string.Empty;
    public string PriorityBadgeClass { get; set; } = string.Empty;

    public string? AddressText { get; set; }
    public DateTime? RequestCreatedAt { get; set; }
    public DateTime AssignedAt { get; set; }

    /// <summary>
    /// Set when the request details could not be loaded for this assignment;
    /// the card can still be shown with the assignment data.
    /// </summary>
    public string? LoadWarning { get; set; }
}
