using System.ComponentModel.DataAnnotations;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Hospital;

public class HospitalOptionViewModel
{
    public int HospitalId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class AmbulanceViewModel
{
    public int AmbulanceId { get; set; }
    public string VehicleNumber { get; set; } = string.Empty;
    public AmbulanceStatus Status { get; set; }
    public string StatusText => Status.ToString();
    public string BadgeClass => Status switch
    {
        AmbulanceStatus.Available => "bg-success",
        AmbulanceStatus.Busy => "bg-warning text-dark",
        _ => "bg-secondary"
    };
}

public class HospitalDashboardViewModel
{
    public List<HospitalOptionViewModel> Hospitals { get; set; } = new();
    public int? SelectedHospitalId { get; set; }
    public List<AmbulanceViewModel> Ambulances { get; set; } = new();
    public int AvailableCount => Ambulances.Count(a => a.Status == AmbulanceStatus.Available);
    public int BusyCount => Ambulances.Count(a => a.Status == AmbulanceStatus.Busy);
    public int OfflineCount => Ambulances.Count(a => a.Status == AmbulanceStatus.Offline);

    /// <summary>Whether the current hospital staff user can load all incoming assignments.</summary>
    public bool IncomingListAvailable { get; set; }

    public string? AmbulancesError { get; set; }
    public string? LoadError { get; set; }
}

public class HospitalAssignmentViewModel
{
    public long AssignmentId { get; set; }
    public long RequestId { get; set; }
    public int HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public AssignmentStatus Status { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public string? ResponseNotes { get; set; }

    public bool IsPending => Status == AssignmentStatus.Pending;
    public bool IsAccepted => Status == AssignmentStatus.Accepted;
    public bool IsRejected => Status == AssignmentStatus.Rejected;
    public string StatusText => Status.ToString();
    public string BadgeClass => Status switch
    {
        AssignmentStatus.Pending => "bg-warning text-dark",
        AssignmentStatus.Accepted => "bg-success",
        AssignmentStatus.Rejected => "bg-danger",
        _ => "bg-secondary"
    };
}

public class HospitalAssignmentsPageViewModel
{
    public long? RequestId { get; set; }
    public List<HospitalAssignmentViewModel> Items { get; set; } = new();
    public bool Searched { get; set; }
    public string? LoadError { get; set; }
}

public class AmbulanceAssignmentViewModel
{
    public long AssignmentId { get; set; }
    public int AmbulanceId { get; set; }
    public string VehicleNumber { get; set; } = string.Empty;
    public int ParamedicId { get; set; }
    public string ParamedicName { get; set; } = string.Empty;
    public AssignmentStatus Status { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string StatusText => Status.ToString();
}

/// <summary>Accept / reject form. Rejecting requires a reason.</summary>
public class RespondToAssignmentViewModel
{
    [Range(1, long.MaxValue)]
    public long AssignmentId { get; set; }

    [Range(1, long.MaxValue)]
    public long RequestId { get; set; }

    [Required]
    public bool? Accept { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

public class DoctorOptionViewModel
{
    public int DoctorId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Specialization { get; set; }
}

public class AssignDoctorViewModel
{
    public long RequestId { get; set; }
    public int HospitalId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Please choose a doctor.")]
    public int DoctorId { get; set; }
    public List<DoctorOptionViewModel> Doctors { get; set; } = new();
}

public class HospitalDoctorReportViewModel
{
    public string DoctorName { get; set; } = "";
    public string? Specialization { get; set; }
    public AssignmentStatus AssignmentStatus { get; set; }
    public DateTime AssignedAt { get; set; }
    public List<HospitalDoctorAssessmentViewModel> Assessments { get; set; } = new();
    public List<HospitalDoctorNoteViewModel> Notes { get; set; } = new();
    public List<HospitalDoctorTreatmentViewModel> Treatments { get; set; } = new();
}

public class HospitalDoctorAssessmentViewModel
{
    public Priority? Priority { get; set; }
    public string? Notes { get; set; }
    public DateTime AssessedAt { get; set; }
}

public class HospitalDoctorNoteViewModel
{
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class HospitalDoctorTreatmentViewModel
{
    public string Details { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}

public class HospitalAssignmentDetailsViewModel
{
    public long RequestId { get; set; }
    public string? EmergencyType { get; set; }
    public string? Description { get; set; }
    public string? AddressText { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? Priority { get; set; }
    public string RequestStatus { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public List<HospitalAssignmentViewModel> Assignments { get; set; } = new();
    public List<AmbulanceAssignmentViewModel> AmbulanceAssignments { get; set; } = new();
    public List<DoctorOptionViewModel> Doctors { get; set; } = new();
    public bool HasDoctorAssigned { get; set; }
    public bool DoctorAssignedElsewhere { get; set; }
    public string? CurrentDoctorName { get; set; }
    public string? CurrentDoctorSpecialization { get; set; }
    public DateTime? DoctorAssignedAt { get; set; }
    public HospitalDoctorReportViewModel? DoctorReport { get; set; }

    public HospitalAssignmentViewModel? PendingAssignment => Assignments.FirstOrDefault(a => a.IsPending);
    public HospitalAssignmentViewModel? AcceptedAssignment => Assignments.FirstOrDefault(a => a.IsAccepted);

    /// <summary>Only after the hospital accepted, and only while no active ambulance assignment exists.</summary>
    public bool CanAssignAmbulance =>
        AcceptedAssignment is not null &&
        !AmbulanceAssignments.Any(a => a.Status is AssignmentStatus.Pending or AssignmentStatus.Accepted);

    public string? LoadError { get; set; }
}

public class AmbulanceOptionViewModel
{
    public int AmbulanceId { get; set; }
    public string VehicleNumber { get; set; } = string.Empty;
}

public class ParamedicOptionViewModel
{
    public int ParamedicId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
}

public class AssignAmbulanceViewModel
{
    public long RequestId { get; set; }
    public int HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Please choose an ambulance.")]
    public int AmbulanceId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please enter a valid paramedic id.")]
    public int ParamedicId { get; set; }

    public List<AmbulanceOptionViewModel> AvailableAmbulances { get; set; } = new();
    public List<ParamedicOptionViewModel> AvailableParamedics { get; set; } = new();
}
