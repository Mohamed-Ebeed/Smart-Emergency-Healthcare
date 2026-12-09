using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Doctor;

public sealed class DoctorDashboardViewModel
{
    public string DoctorName { get; set; } = "";
    public string DepartmentName { get; set; } = "";
    public string HospitalName { get; set; } = "";
    public int AssignedCases { get; set; }
    public int PendingAssessment { get; set; }
    public int CompletedAssessments { get; set; }
    public int CriticalCases { get; set; }
    public List<DoctorCaseListItemViewModel> Cases { get; set; } = new();
}

public class DoctorCaseListItemViewModel
{
    public long EmergencyRequestId { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public string? Description { get; set; }
    public string? EmergencyType { get; set; }
    public Priority? Priority { get; set; }
    public RequestStatus Status { get; set; }
    public DateTime AssignedAt { get; set; }
    public AssignmentStatus AssignmentStatus { get; set; }
    public bool AssessmentCompleted { get; set; }
    public bool IsDepartmentCase { get; set; }
}

public sealed class DoctorCaseDetailsViewModel : DoctorCaseListItemViewModel
{
    public DateTime CreatedAt { get; set; }
    public string? Address { get; set; }
    public string? BloodType { get; set; }
    public string? MedicalConditions { get; set; }
    public string? MedicalNotes { get; set; }
    public List<string> ChronicDiseases { get; set; } = new();
    public List<string> Allergies { get; set; } = new();
    public List<string> Medications { get; set; } = new();
    public string? AmbulanceNumber { get; set; }
    public string? ParamedicName { get; set; }
    public List<DoctorTimelineItemViewModel> StatusHistory { get; set; } = new();
    public List<DoctorNoteViewModel> Notes { get; set; } = new();
    public List<DoctorTreatmentViewModel> Treatments { get; set; } = new();
    public List<DoctorAssessmentViewModel> Assessments { get; set; } = new();
    public bool IsCompleted { get; set; }
    public bool CanEdit { get; set; }
}

public sealed class DoctorTimelineItemViewModel
{
    public RequestStatus Status { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? Notes { get; set; }
}
public sealed class DoctorNoteViewModel
{
    public string DoctorName { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
public sealed class DoctorTreatmentViewModel
{
    public string? DoctorName { get; set; }
    public string Details { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}
public sealed class DoctorAssessmentViewModel
{
    public string DoctorName { get; set; } = "";
    public Priority? Priority { get; set; }
    public string? Notes { get; set; }
    public DateTime AssessedAt { get; set; }
}
public sealed class SaveDoctorAssessmentViewModel
{
    public long RequestId { get; set; }
    public Priority? AssessedPriority { get; set; }
    public string AssessmentNotes { get; set; } = "";
    public string? DoctorNote { get; set; }
    public string? TreatmentDetails { get; set; }
}
