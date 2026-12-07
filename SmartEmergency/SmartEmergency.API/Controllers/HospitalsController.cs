
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.API.Extensions;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Application.Hospitals.Interfaces;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Enums;
using System.Security.Claims;

namespace SmartEmergency.API.Controllers;

[ApiController]
[Route("api/hospitals")]
[Authorize]
[TypeFilter(typeof(ApiExceptionFilter))]
[Produces("application/json")]
public class HospitalsController : ControllerBase
{
    private const string StaffRoles =
        Roles.Operator + "," +
        Roles.HospitalStaff + "," +
        Roles.Paramedic + "," +
        Roles.Doctor + "," +
        Roles.Admin;

    private const string ManagementRoles =
        Roles.Operator + "," +
        Roles.Admin;

    private readonly IHospitalService _hospitals;
    private readonly IDepartmentService _departments;
    private readonly IHospitalBedService _beds;
    private readonly IStaffProfileService _staff;

    public HospitalsController(
        IHospitalService hospitals,
        IDepartmentService departments,
        IHospitalBedService beds,
        IStaffProfileService staff)
    {
        _hospitals = hospitals;
        _departments = departments;
        _beds = beds;
        _staff = staff;
    }

    // Create Hospital
    [HttpPost]
    [Authorize(Roles = ManagementRoles)]
    [ProducesResponseType(typeof(HospitalDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<HospitalDto>> Create(
        [FromBody] CreateHospitalDto dto,
        CancellationToken ct)
    {
        var hospital = await _hospitals.CreateAsync(dto, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { hospitalId = hospital.HospitalId },
            hospital);
    }

    // Get All Hospitals
    [HttpGet]
    [ProducesResponseType(typeof(List<HospitalDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<HospitalDto>>> GetAll(
        [FromQuery] bool activeOnly = true,
        CancellationToken ct = default)
    {
        return Ok(await _hospitals.GetAllAsync(activeOnly, ct));
    }

    // Get Hospital By ID
    [HttpGet("{hospitalId:int}")]
    [ProducesResponseType(typeof(HospitalDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HospitalDto>> GetById(
        int hospitalId,
        CancellationToken ct)
    {
        return Ok(await GetHospitalOrThrowAsync(hospitalId, ct));
    }

    // Update Hospital
    [HttpPut("{hospitalId:int}")]
    [Authorize(Roles = ManagementRoles)]
    [ProducesResponseType(typeof(HospitalDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HospitalDto>> Update(
        int hospitalId,
        [FromBody] UpdateHospitalDto dto,
        CancellationToken ct)
    {
        var hospital = await _hospitals.UpdateAsync(
            hospitalId,
            dto,
            ct);

        if (hospital is null)
            throw new KeyNotFoundException(
                $"Hospital {hospitalId} was not found.");

        return Ok(hospital);
    }

    // Activate / Deactivate Hospital
    [HttpPatch("{hospitalId:int}/active")]
    [Authorize(Roles = ManagementRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetActive(
        int hospitalId,
        [FromBody] bool isActive,
        CancellationToken ct)
    {
        var updated = await _hospitals.SetActiveAsync(
            hospitalId,
            isActive,
            ct);

        if (!updated)
            throw new KeyNotFoundException(
                $"Hospital {hospitalId} was not found.");

        return NoContent();
    }

    // Get Hospital Departments
    [HttpGet("{hospitalId:int}/departments")]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType(typeof(List<DepartmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<DepartmentDto>>> GetDepartments(
        int hospitalId,
        [FromQuery] bool activeOnly = true,
        CancellationToken ct = default)
    {
        await GetHospitalOrThrowAsync(hospitalId, ct);
        await EnsureCanAccessHospitalAsync(hospitalId, ct);

        return Ok(await _departments.GetByHospitalAsync(
            hospitalId,
            activeOnly,
            ct));
    }

    // Get Hospital Beds
    [HttpGet("{hospitalId:int}/beds")]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType(typeof(List<HospitalBedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<HospitalBedDto>>> GetBeds(
        int hospitalId,
        [FromQuery] int? departmentId = null,
        [FromQuery] bool availableOnly = false,
        CancellationToken ct = default)
    {
        await GetHospitalOrThrowAsync(hospitalId, ct);
        await EnsureCanAccessHospitalAsync(hospitalId, ct);

        var beds = await _beds.GetByHospitalAsync(
            hospitalId,
            departmentId,
            ct);

        if (availableOnly)
        {
            beds = beds
                .Where(b => b.BedStatus == BedStatus.Available)
                .ToList();
        }

        return Ok(beds);
    }

    [HttpGet("{hospitalId:int}/paramedics")]
    [Authorize(Roles = Roles.HospitalStaff + "," + Roles.Admin)]
    [ProducesResponseType(typeof(List<ParamedicProfileDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<ParamedicProfileDto>>> GetParamedics(
        int hospitalId,
        [FromQuery] bool availableOnly = true,
        CancellationToken ct = default)
    {
        await GetHospitalOrThrowAsync(hospitalId, ct);
        await EnsureCanAccessHospitalAsync(hospitalId, ct);

        var paramedics = await _staff.GetParamedicsByHospitalAsync(hospitalId, ct);
        if (availableOnly)
            paramedics = paramedics.Where(p => p.IsActive && p.IsAvailable).ToList();

        return Ok(paramedics);
    }

    private async Task EnsureCanAccessHospitalAsync(
        int hospitalId,
        CancellationToken ct)
    {
        if (User.IsInRole(Roles.Admin) ||
            User.IsInRole(Roles.Operator))
        {
            return;
        }

        if (User.IsInRole(Roles.HospitalStaff))
        {
            var staffMembers =
                await _staff.GetHospitalStaffByHospitalAsync(
                    hospitalId,
                    ct);

            if (staffMembers.Any(s =>
                    s.UserId == GetUserId() && s.IsActive))
            {
                return;
            }
        }

        if (User.IsInRole(Roles.Paramedic))
        {
            var paramedics =
                await _staff.GetParamedicsByHospitalAsync(
                    hospitalId,
                    ct);

            if (paramedics.Any(p =>
                    p.UserId == GetUserId() && p.IsActive))
            {
                return;
            }
        }

        if (User.IsInRole(Roles.Doctor))
        {
            var doctors =
                await _staff.GetDoctorsByHospitalAsync(
                    hospitalId,
                    ct);

            if (doctors.Any(d =>
                    d.UserId == GetUserId() && d.IsActive))
            {
                return;
            }
        }

        throw new UnauthorizedAccessException(
            "You are not allowed to access data of this hospital.");
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? throw new UnauthorizedAccessException(
                   "User ID was not found.");
    }

    private async Task<HospitalDto> GetHospitalOrThrowAsync(
        int hospitalId,
        CancellationToken ct)
    {
        return await _hospitals.GetByIdAsync(hospitalId, ct)
               ?? throw new KeyNotFoundException(
                   $"Hospital {hospitalId} was not found.");
    }
}
