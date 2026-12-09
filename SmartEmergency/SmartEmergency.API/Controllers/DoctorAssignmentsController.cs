using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartEmergency.Application.Common.Interfaces;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Application.Hospitals.Interfaces;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.API.Controllers;

[ApiController]
[Route("api/hospitals/{hospitalId:int}")]
[Authorize(Roles = Roles.HospitalStaff + "," + Roles.Admin)]
public sealed class DoctorAssignmentsController : ControllerBase
{
    private readonly IAppDbContext _db;
    private readonly IStaffProfileService _staff;

    public DoctorAssignmentsController(IAppDbContext db, IStaffProfileService staff)
    {
        _db = db;
        _staff = staff;
    }

    [HttpGet("doctors")]
    public async Task<ActionResult<List<DoctorProfileDto>>> GetDoctors(int hospitalId, CancellationToken ct)
    {
        await EnsureHospitalAccessAsync(hospitalId, ct);
        var doctors = await _staff.GetDoctorsByHospitalAsync(hospitalId, ct);
        return Ok(doctors.Where(x => x.IsActive).ToList());
    }

    [HttpGet("requests/{requestId:long}/doctor-assignments")]
    public async Task<ActionResult<DoctorAssignmentResultDto?>> GetAssignment(int hospitalId, long requestId, CancellationToken ct)
    {
        await EnsureHospitalAccessAsync(hospitalId, ct);
        var assignment = await _db.CaseDoctorAssignments
            .AsNoTracking()
            .Where(x => x.EmergencyRequestId == requestId &&
                        x.AssignmentStatus != AssignmentStatus.Cancelled &&
                        x.AssignmentStatus != AssignmentStatus.Rejected)
            .OrderByDescending(x => x.AssignedAt)
            .Select(x => new
            {
                x.DoctorId,
                DoctorName = x.Doctor.FullName,
                x.Doctor.Specialization,
                x.Doctor.Department.HospitalId,
                x.AssignedAt,
                Status = x.AssignmentStatus
            })
            .FirstOrDefaultAsync(ct);

        // A case has one active primary doctor system-wide. Do not disclose
        // another hospital's doctor's identity to this hospital's staff.
        var result = assignment is null
            ? null
            : new DoctorAssignmentResultDto
            {
                IsAssignedElsewhere = assignment.HospitalId != hospitalId,
                DoctorId = assignment.HospitalId == hospitalId ? assignment.DoctorId : 0,
                DoctorName = assignment.HospitalId == hospitalId ? assignment.DoctorName : "",
                Specialization = assignment.HospitalId == hospitalId ? assignment.Specialization : null,
                AssignedAt = assignment.AssignedAt,
                Status = assignment.Status
            };
        // Keep a JSON null response when no doctor is assigned so MVC can distinguish
        // "no assignment" from a real assignment.
        return new JsonResult(result);
    }

    [HttpGet("requests/{requestId:long}/doctor-report")]
    public async Task<ActionResult<HospitalDoctorReportDto>> GetDoctorReport(int hospitalId, long requestId, CancellationToken ct)
    {
        await EnsureHospitalAccessAsync(hospitalId, ct);

        var accepted = await _db.EmergencyHospitalAssignments.AnyAsync(x =>
            x.EmergencyRequestId == requestId &&
            x.HospitalId == hospitalId &&
            x.AssignmentStatus == AssignmentStatus.Accepted, ct);
        if (!accepted) return NotFound("No accepted case was found for this hospital.");

        var doctorAssignment = await _db.CaseDoctorAssignments
            .AsNoTracking()
            .Where(x => x.EmergencyRequestId == requestId &&
                        x.Doctor.Department.HospitalId == hospitalId &&
                        x.AssignmentStatus != AssignmentStatus.Cancelled &&
                        x.AssignmentStatus != AssignmentStatus.Rejected)
            .OrderByDescending(x => x.AssignedAt)
            .Select(x => new
            {
                x.DoctorId,
                DoctorName = x.Doctor.FullName,
                x.Doctor.Specialization,
                x.AssignedAt,
                x.AssignmentStatus
            })
            .FirstOrDefaultAsync(ct);

        if (doctorAssignment is null) return NotFound("No doctor is assigned to this case.");

        var assessments = await _db.HospitalCaseAssessments
            .AsNoTracking()
            .Where(x => x.EmergencyRequestId == requestId && x.HospitalId == hospitalId &&
                        x.AssessedByDoctorId == doctorAssignment.DoctorId)
            .OrderByDescending(x => x.AssessedAt)
            .Select(x => new HospitalDoctorAssessmentDto
            {
                Priority = x.AssessedPriority,
                Notes = x.AssessmentNotes,
                AssessedAt = x.AssessedAt
            })
            .ToListAsync(ct);

        var notes = await _db.DoctorNotes
            .AsNoTracking()
            .Where(x => x.EmergencyRequestId == requestId && x.DoctorId == doctorAssignment.DoctorId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new HospitalDoctorNoteDto { Text = x.NoteText, CreatedAt = x.CreatedAt })
            .ToListAsync(ct);

        var treatments = await _db.PatientTreatmentHistories
            .AsNoTracking()
            .Where(x => x.EmergencyRequestId == requestId && x.DoctorId == doctorAssignment.DoctorId)
            .OrderByDescending(x => x.RecordedAt)
            .Select(x => new HospitalDoctorTreatmentDto { Details = x.TreatmentDetails, RecordedAt = x.RecordedAt })
            .ToListAsync(ct);

        return Ok(new HospitalDoctorReportDto
        {
            DoctorName = doctorAssignment.DoctorName,
            Specialization = doctorAssignment.Specialization,
            AssignmentStatus = doctorAssignment.AssignmentStatus,
            AssignedAt = doctorAssignment.AssignedAt,
            Assessments = assessments,
            Notes = notes,
            Treatments = treatments
        });
    }

    [HttpPost("requests/{requestId:long}/doctor-assignments")]
    public async Task<IActionResult> AssignDoctor(
        int hospitalId,
        long requestId,
        [FromBody] AssignDoctorRequest body,
        CancellationToken ct)
    {
        await EnsureHospitalAccessAsync(hospitalId, ct);

        var doctor = await _db.Doctors
            .Include(x => x.Department)
            .FirstOrDefaultAsync(x => x.DoctorId == body.DoctorId &&
                                      x.IsActive &&
                                      x.Department.HospitalId == hospitalId &&
                                      x.Department.IsActive, ct);
        if (doctor is null)
            return BadRequest("Select an active doctor from this hospital.");

        var request = await _db.EmergencyRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.EmergencyRequestId == requestId, ct);
        if (request is null) return NotFound("Emergency request not found.");
        if (request.CurrentStatus is RequestStatus.Completed or RequestStatus.Cancelled or RequestStatus.Invalid)
            return Conflict("A doctor cannot be assigned to a closed or invalid emergency request.");

        var acceptedHospitalAssignment = await _db.EmergencyHospitalAssignments.AnyAsync(x =>
            x.EmergencyRequestId == requestId &&
            x.HospitalId == hospitalId &&
            x.AssignmentStatus == AssignmentStatus.Accepted, ct);
        if (!acceptedHospitalAssignment)
            return Conflict("Your hospital must accept the emergency request before assigning a doctor.");

        var existingAssignment = await _db.CaseDoctorAssignments.FirstOrDefaultAsync(x =>
            x.EmergencyRequestId == requestId &&
            x.AssignmentStatus != AssignmentStatus.Cancelled &&
            x.AssignmentStatus != AssignmentStatus.Rejected, ct);

        if (existingAssignment is not null)
        {
            if (existingAssignment.DoctorId == doctor.DoctorId)
                return Conflict("This doctor is already assigned to the case.");

            return Conflict("This case already has an active doctor assignment.");
        }

        _db.CaseDoctorAssignments.Add(new CaseDoctorAssignment
        {
            EmergencyRequestId = requestId,
            DoctorId = doctor.DoctorId,
            AssignedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            AssignedAt = DateTime.UtcNow,
            AssignmentStatus = AssignmentStatus.Accepted
        });

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task EnsureHospitalAccessAsync(int hospitalId, CancellationToken ct)
    {
        var hospitalExists = await _db.Hospitals.AnyAsync(x => x.HospitalId == hospitalId && x.IsActive, ct);
        if (!hospitalExists) throw new KeyNotFoundException("Hospital not found or inactive.");

        if (User.IsInRole(Roles.Admin)) return;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var belongsToHospital = await _db.HospitalStaffs.AnyAsync(x =>
            x.UserId == userId && x.HospitalId == hospitalId && x.IsActive, ct);

        if (!belongsToHospital) throw new UnauthorizedAccessException("You can only assign doctors for your own hospital.");
    }
}

public sealed class AssignDoctorRequest
{
    [Range(1, int.MaxValue)]
    public int DoctorId { get; set; }
}

public sealed class DoctorAssignmentResultDto
{
    public bool IsAssignedElsewhere { get; set; }
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = "";
    public string? Specialization { get; set; }
    public DateTime AssignedAt { get; set; }
    public AssignmentStatus Status { get; set; }
}

public sealed class HospitalDoctorReportDto
{
    public string DoctorName { get; set; } = "";
    public string? Specialization { get; set; }
    public AssignmentStatus AssignmentStatus { get; set; }
    public DateTime AssignedAt { get; set; }
    public List<HospitalDoctorAssessmentDto> Assessments { get; set; } = new();
    public List<HospitalDoctorNoteDto> Notes { get; set; } = new();
    public List<HospitalDoctorTreatmentDto> Treatments { get; set; } = new();
}
public sealed class HospitalDoctorAssessmentDto
{
    public Priority? Priority { get; set; }
    public string? Notes { get; set; }
    public DateTime AssessedAt { get; set; }
}
public sealed class HospitalDoctorNoteDto
{
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
public sealed class HospitalDoctorTreatmentDto
{
    public string Details { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}
