using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartEmergency.Application.Common.Interfaces;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.API.Controllers;

[ApiController]
[Route("api/doctor")]
[Authorize(Roles = Roles.Doctor)]
public sealed class DoctorWorkflowController : ControllerBase
{
    private readonly IAppDbContext _db;

    public DoctorWorkflowController(IAppDbContext db) => _db = db;

    [HttpGet("dashboard")]
    public async Task<ActionResult<DoctorDashboardDto>> Dashboard(CancellationToken ct)
    {
        var doctor = await GetDoctorAsync(ct);
        if (doctor is null) return NotFound("No active doctor profile is linked to this account.");

        var assignments = _db.CaseDoctorAssignments
            .AsNoTracking()
            .Where(x => x.DoctorId == doctor.DoctorId &&
                        x.AssignmentStatus != AssignmentStatus.Cancelled &&
                        x.AssignmentStatus != AssignmentStatus.Rejected);

        var cases = await assignments
            .OrderByDescending(x => x.AssignedAt)
            .Select(x => new DoctorCaseListItemDto
            {
                EmergencyRequestId = x.EmergencyRequestId,
                PatientId = x.EmergencyRequest.PatientId,
                PatientName = "Patient #" + x.EmergencyRequest.PatientId,
                Description = x.EmergencyRequest.Description,
                EmergencyType = x.EmergencyRequest.EmergencyType == null ? null : x.EmergencyRequest.EmergencyType.Name,
                Priority = x.EmergencyRequest.Priority,
                Status = x.EmergencyRequest.CurrentStatus,
                AssignedAt = x.AssignedAt,
                AssignmentStatus = x.AssignmentStatus,
                AssessmentCompleted = x.EmergencyRequest.HospitalCaseAssessments.Any(a => a.AssessedByDoctorId == doctor.DoctorId)
            })
            .ToListAsync(ct);

        return Ok(new DoctorDashboardDto
        {
            DoctorName = doctor.FullName,
            DepartmentName = doctor.Department.Name,
            HospitalName = doctor.Department.Hospital.Name,
            AssignedCases = cases.Count,
            PendingAssessment = cases.Count(x => !x.AssessmentCompleted),
            CompletedAssessments = cases.Count(x => x.AssessmentCompleted),
            CriticalCases = cases.Count(x => x.Priority == Priority.Critical),
            Cases = cases
        });
    }

    [HttpGet("cases/{requestId:long}")]
    public async Task<ActionResult<DoctorCaseDetailsDto>> Details(long requestId, CancellationToken ct)
    {
        var doctor = await GetDoctorAsync(ct);
        if (doctor is null) return NotFound("No active doctor profile is linked to this account.");

        var request = await _db.CaseDoctorAssignments
            .AsNoTracking()
            .Where(x => x.DoctorId == doctor.DoctorId &&
                        x.EmergencyRequestId == requestId &&
                        x.AssignmentStatus != AssignmentStatus.Cancelled &&
                        x.AssignmentStatus != AssignmentStatus.Rejected)
            .Select(x => x.EmergencyRequest)
            .Include(x => x.Patient).ThenInclude(x => x.MedicalProfile)
            .Include(x => x.Patient).ThenInclude(x => x.PatientChronicDiseases).ThenInclude(x => x.ChronicDisease)
            .Include(x => x.Patient).ThenInclude(x => x.PatientAllergies).ThenInclude(x => x.Allergy)
            .Include(x => x.Patient).ThenInclude(x => x.PatientMedications).ThenInclude(x => x.Medication)
            .Include(x => x.EmergencyType)
            .Include(x => x.CaseStatusHistories)
            .Include(x => x.AmbulanceAssignments).ThenInclude(x => x.Ambulance)
            .Include(x => x.AmbulanceAssignments).ThenInclude(x => x.Paramedic)
            .Include(x => x.DoctorNotes).ThenInclude(x => x.Doctor)
            .Include(x => x.PatientTreatmentHistories).ThenInclude(x => x.Doctor)
            .Include(x => x.HospitalCaseAssessments).ThenInclude(x => x.AssessedByDoctor)
            .FirstOrDefaultAsync(ct);

        if (request is null) return NotFound("The case is not assigned to this doctor.");

        var latestAmbulance = request.AmbulanceAssignments.OrderByDescending(x => x.AssignedAt).FirstOrDefault();
        return Ok(new DoctorCaseDetailsDto
        {
            EmergencyRequestId = request.EmergencyRequestId,
            PatientId = request.PatientId,
            PatientName = "Patient #" + request.PatientId,
            Description = request.Description,
            EmergencyType = request.EmergencyType?.Name,
            Priority = request.Priority,
            Status = request.CurrentStatus,
            CreatedAt = request.CreatedAt,
            Address = request.AddressText,
            BloodType = request.Patient.MedicalProfile?.BloodType,
            MedicalConditions = request.Patient.MedicalProfile?.PrimaryConditions,
            MedicalNotes = request.Patient.MedicalProfile?.CurrentNotes,
            ChronicDiseases = request.Patient.PatientChronicDiseases.Select(x => x.ChronicDisease.Name).ToList(),
            Allergies = request.Patient.PatientAllergies.Select(x => x.Allergy.Name).ToList(),
            Medications = request.Patient.PatientMedications.Select(x => x.Medication.Name).ToList(),
            AmbulanceNumber = latestAmbulance?.Ambulance.VehicleNumber,
            ParamedicName = latestAmbulance?.Paramedic.FullName,
            StatusHistory = request.CaseStatusHistories.OrderBy(x => x.ChangedAt)
                .Select(x => new DoctorTimelineItemDto { Status = x.Status, ChangedAt = x.ChangedAt, Notes = x.Notes }).ToList(),
            Notes = request.DoctorNotes.OrderByDescending(x => x.CreatedAt)
                .Select(x => new DoctorNoteDto { DoctorName = x.Doctor.FullName, Text = x.NoteText, CreatedAt = x.CreatedAt }).ToList(),
            Treatments = request.PatientTreatmentHistories.OrderByDescending(x => x.RecordedAt)
                .Select(x => new DoctorTreatmentDto { DoctorName = x.Doctor == null ? null : x.Doctor.FullName, Details = x.TreatmentDetails, RecordedAt = x.RecordedAt }).ToList(),
            Assessments = request.HospitalCaseAssessments.OrderByDescending(x => x.AssessedAt)
                .Select(x => new DoctorAssessmentDto { DoctorName = x.AssessedByDoctor.FullName, Priority = x.AssessedPriority, Notes = x.AssessmentNotes, AssessedAt = x.AssessedAt }).ToList(),
            IsCompleted = await _db.CaseDoctorAssignments.AnyAsync(x => x.DoctorId == doctor.DoctorId &&
                x.EmergencyRequestId == requestId && x.AssignmentStatus == AssignmentStatus.Completed, ct)
        });
    }

    [HttpPost("cases/{requestId:long}/assessment")]
    public async Task<IActionResult> SaveAssessment(long requestId, [FromBody] SaveDoctorAssessmentRequest body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.AssessmentNotes))
            return BadRequest("Initial assessment is required.");

        var doctor = await GetDoctorAsync(ct);
        if (doctor is null) return NotFound("No active doctor profile is linked to this account.");

        var assignment = await _db.CaseDoctorAssignments.FirstOrDefaultAsync(x =>
            x.DoctorId == doctor.DoctorId && x.EmergencyRequestId == requestId &&
            x.AssignmentStatus != AssignmentStatus.Cancelled &&
            x.AssignmentStatus != AssignmentStatus.Rejected, ct);
        if (assignment is null) return Forbid();
        if (assignment.AssignmentStatus == AssignmentStatus.Completed)
            return Conflict("This doctor's work is already marked as complete.");

        var request = await _db.EmergencyRequests
            .Include(x => x.EmergencyHospitalAssignments)
            .FirstOrDefaultAsync(x => x.EmergencyRequestId == requestId, ct);
        if (request is null) return NotFound();

        var hospitalId = doctor.Department.HospitalId;
        if (!request.EmergencyHospitalAssignments.Any(x => x.HospitalId == hospitalId && x.AssignmentStatus == AssignmentStatus.Accepted))
            return Conflict("The case has not been accepted by your hospital.");

        var now = DateTime.UtcNow;
        _db.HospitalCaseAssessments.Add(new HospitalCaseAssessment
        {
            EmergencyRequestId = requestId,
            HospitalId = hospitalId,
            AssessedByDoctorId = doctor.DoctorId,
            AssessedPriority = body.AssessedPriority,
            AssessmentNotes = body.AssessmentNotes.Trim(),
            AssessedAt = now
        });

        if (!string.IsNullOrWhiteSpace(body.DoctorNote))
            _db.DoctorNotes.Add(new DoctorNote { EmergencyRequestId = requestId, DoctorId = doctor.DoctorId, NoteText = body.DoctorNote.Trim(), CreatedAt = now });

        if (!string.IsNullOrWhiteSpace(body.TreatmentDetails))
            _db.PatientTreatmentHistories.Add(new PatientTreatmentHistory
            {
                EmergencyRequestId = requestId,
                PatientId = request.PatientId,
                DoctorId = doctor.DoctorId,
                TreatmentDetails = body.TreatmentDetails.Trim(),
                RecordedAt = now
            });

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("cases/{requestId:long}/complete")]
    public async Task<IActionResult> CompleteDoctorWork(long requestId, CancellationToken ct)
    {
        var doctor = await GetDoctorAsync(ct);
        if (doctor is null) return NotFound("No active doctor profile is linked to this account.");

        var assignment = await _db.CaseDoctorAssignments.FirstOrDefaultAsync(x =>
            x.DoctorId == doctor.DoctorId && x.EmergencyRequestId == requestId &&
            x.AssignmentStatus != AssignmentStatus.Cancelled &&
            x.AssignmentStatus != AssignmentStatus.Rejected, ct);
        if (assignment is null) return Forbid();

        var hasAssessment = await _db.HospitalCaseAssessments.AnyAsync(x =>
            x.EmergencyRequestId == requestId && x.AssessedByDoctorId == doctor.DoctorId, ct);
        if (!hasAssessment) return Conflict("Save the initial assessment before completing your work.");

        assignment.AssignmentStatus = AssignmentStatus.Completed;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<Doctor?> GetDoctorAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return Task.FromResult<Doctor?>(null);
        return _db.Doctors
            .Include(x => x.Department).ThenInclude(x => x.Hospital)
            .FirstOrDefaultAsync(x => x.UserId == userId && x.IsActive && x.Department.IsActive && x.Department.Hospital.IsActive, ct);
    }
}

public sealed class DoctorDashboardDto
{
    public string DoctorName { get; set; } = "";
    public string DepartmentName { get; set; } = "";
    public string HospitalName { get; set; } = "";
    public int AssignedCases { get; set; }
    public int PendingAssessment { get; set; }
    public int CompletedAssessments { get; set; }
    public int CriticalCases { get; set; }
    public List<DoctorCaseListItemDto> Cases { get; set; } = new();
}

public class DoctorCaseListItemDto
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
}

public sealed class DoctorCaseDetailsDto : DoctorCaseListItemDto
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
    public List<DoctorTimelineItemDto> StatusHistory { get; set; } = new();
    public List<DoctorNoteDto> Notes { get; set; } = new();
    public List<DoctorTreatmentDto> Treatments { get; set; } = new();
    public List<DoctorAssessmentDto> Assessments { get; set; } = new();
    public bool IsCompleted { get; set; }
}

public sealed class DoctorTimelineItemDto
{
    public RequestStatus Status { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? Notes { get; set; }
}
public sealed class DoctorNoteDto
{
    public string DoctorName { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
public sealed class DoctorTreatmentDto
{
    public string? DoctorName { get; set; }
    public string Details { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}
public sealed class DoctorAssessmentDto
{
    public string DoctorName { get; set; } = "";
    public Priority? Priority { get; set; }
    public string? Notes { get; set; }
    public DateTime AssessedAt { get; set; }
}
public sealed class SaveDoctorAssessmentRequest
{
    public Priority? AssessedPriority { get; set; }
    public string AssessmentNotes { get; set; } = "";
    public string? DoctorNote { get; set; }
    public string? TreatmentDetails { get; set; }
}
