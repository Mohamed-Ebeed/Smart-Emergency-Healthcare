using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.EmergencyRequest;

public class EmergencyRequestDetailsViewModel
{
    public long EmergencyRequestId { get; set; }
    public int PatientId { get; set; }
    public string EmergencyTypeName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? AddressText { get; set; }

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public bool HasLocation => Latitude.HasValue && Longitude.HasValue;
    public string? MapUrl { get; set; }

    public Priority? Priority { get; set; }
    public string PriorityText { get; set; } = string.Empty;
    public string PriorityBadgeClass { get; set; } = string.Empty;

    public RequestStatus CurrentStatus { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public string StatusBadgeClass { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? ArrivedAtHospitalAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public bool CanCancel { get; set; }

    public IReadOnlyList<EmergencyRequestStatusHistoryViewModel> StatusHistory { get; set; }
        = Array.Empty<EmergencyRequestStatusHistoryViewModel>();

    public IReadOnlyList<EmergencyHospitalAssignmentViewModel> HospitalAssignments { get; set; }
        = Array.Empty<EmergencyHospitalAssignmentViewModel>();

    public IReadOnlyList<EmergencyAmbulanceAssignmentViewModel> AmbulanceAssignments { get; set; }
        = Array.Empty<EmergencyAmbulanceAssignmentViewModel>();

    public string? LoadWarning { get; set; }
}

public class EmergencyHospitalAssignmentViewModel
{
    public long AssignmentId { get; set; }
    public int HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public AssignmentStatus AssignmentStatus { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public string StatusBadgeClass { get; set; } = string.Empty;
    public DateTime AssignedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public string? ResponseNotes { get; set; }
}

public class EmergencyAmbulanceAssignmentViewModel
{
    public long AssignmentId { get; set; }
    public int AmbulanceId { get; set; }
    public string VehicleNumber { get; set; } = string.Empty;
    public string ParamedicName { get; set; } = string.Empty;
    public AssignmentStatus AssignmentStatus { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public string StatusBadgeClass { get; set; } = string.Empty;
    public DateTime AssignedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
