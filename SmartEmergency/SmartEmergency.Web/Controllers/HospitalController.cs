using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Web.Helpers;
using SmartEmergency.Web.Mapping;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Hospital;

namespace SmartEmergency.Web.Controllers;

public sealed class DoctorAssignmentResultViewModel
{
    public bool IsAssignedElsewhere { get; set; }
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = "";
    public string? Specialization { get; set; }
    public DateTime AssignedAt { get; set; }
    public AssignmentStatus Status { get; set; }
}

/// <summary>
/// Hospital staff pages. Workflow (must not be bypassed):
/// Operator sends request to hospital -> staff ACCEPTS / REJECTS -> only after acceptance staff assigns
/// an ambulance + paramedic. Only verified API endpoints are used.
///
/// The incoming assignments list and available paramedics are scoped to the authenticated hospital.
/// </summary>
[Authorize(Roles = Roles.HospitalStaff + "," + Roles.Admin)]
public class HospitalController : Controller
{
    private const string RequestsBase = "api/emergency-requests";

    private readonly ApiClient _api;

    public HospitalController(ApiClient api) => _api = api;

    private string? GetAccessToken() =>
        HttpContext.Session.GetString("AccessToken");

    private Task<T?> GetAsync<T>(string endpoint, CancellationToken ct)
        where T : class =>
        _api.GetAsync<T>(endpoint, GetAccessToken(), ct);

    private Task<TResponse?> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest data, CancellationToken ct)
        where TResponse : class =>
        _api.PostAsync<TRequest, TResponse>(endpoint, data, GetAccessToken(), ct);

    // ============ Dashboard ============

    [HttpGet]
    public async Task<IActionResult> Index(int? hospitalId, CancellationToken ct)
    {
        HospitalDashboardViewModel vm;
        try
        {
            var hospitals = await GetAsync<List<HospitalDto>>("api/hospitals?activeOnly=true", ct) ?? new();
            vm = HospitalMapper.ToDashboard(hospitals, hospitalId, null);
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            return View(new HospitalDashboardViewModel { LoadError = ApiErrorMessages.From(ex) });
        }

        if (hospitalId is > 0)
        {
            try
            {
                var ambulances = await GetAsync<List<AmbulanceDto>>($"api/ambulances?hospitalId={hospitalId}", ct) ?? new();
                vm.Ambulances = ambulances.Select(HospitalMapper.ToViewModel).ToList();
            }
            catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
            {
                vm.AmbulancesError = ApiErrorMessages.From(ex);
            }
        }

        return View(vm);
    }

    // ============ Incoming assignments (all for this hospital or filtered by request) ============

    [HttpGet]
    public async Task<IActionResult> Assignments(long? requestId, CancellationToken ct)
    {
        var page = new HospitalAssignmentsPageViewModel { RequestId = requestId };
        page.Searched = true;
        try
        {
            List<HospitalAssignmentDto> items;

            if (requestId is > 0)
            {
                items = await GetAsync<List<HospitalAssignmentDto>>(
                    $"{RequestsBase}/{requestId}/hospital-assignments", ct) ?? new();
            }
            else if (User.IsInRole(Roles.HospitalStaff))
            {
                items = await GetAsync<List<HospitalAssignmentDto>>(
                    $"{RequestsBase}/hospital-assignments/mine", ct) ?? new();
            }
            else
            {
                page.LoadError = "Enter an emergency request number to search as an administrator.";
                return View(page);
            }

            page.Items = items
                .Select(HospitalMapper.ToViewModel)
                .OrderByDescending(a => a.AssignedAt)
                .ToList();
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            page.LoadError = ApiErrorMessages.From(ex);
        }

        return View(page);
    }

    // ============ Details + accept / reject ============

    [HttpGet]
    public async Task<IActionResult> AssignmentDetails(long requestId, CancellationToken ct)
    {
        try
        {
            var request = await GetAsync<EmergencyRequestDto>($"{RequestsBase}/{requestId}", ct);
            if (request is null)
                return View(new HospitalAssignmentDetailsViewModel { RequestId = requestId, LoadError = "The emergency request was not found." });

            var assignments = await GetAsync<List<HospitalAssignmentDto>>(
                $"{RequestsBase}/{requestId}/hospital-assignments", ct) ?? new();
            var ambulanceAssignments = await GetAsync<List<AmbulanceAssignmentDto>>(
                $"{RequestsBase}/{requestId}/ambulance-assignments", ct) ?? new();

            var model = HospitalMapper.ToDetails(request, assignments, ambulanceAssignments);
            var accepted = assignments.FirstOrDefault(x => x.AssignmentStatus == AssignmentStatus.Accepted);
            if (accepted is not null)
            {
                var doctors = await GetAsync<List<DoctorProfileDto>>(
                    $"api/hospitals/{accepted.HospitalId}/doctors", ct) ?? new();
                model.Doctors = doctors.Select(x => new DoctorOptionViewModel
                {
                    DoctorId = x.DoctorId,
                    FullName = x.FullName,
                    Specialization = x.Specialization
                }).ToList();

                var currentDoctor = await GetAsync<DoctorAssignmentResultViewModel>(
                    $"api/hospitals/{accepted.HospitalId}/requests/{requestId}/doctor-assignments", ct);
                if (currentDoctor is not null)
                {
                    model.HasDoctorAssigned = true;
                    model.DoctorAssignedElsewhere = currentDoctor.IsAssignedElsewhere;

                    if (!currentDoctor.IsAssignedElsewhere)
                    {
                        model.CurrentDoctorName = currentDoctor.DoctorName;
                        model.CurrentDoctorSpecialization = currentDoctor.Specialization;
                        model.DoctorAssignedAt = currentDoctor.AssignedAt;

                        model.DoctorReport = await GetAsync<HospitalDoctorReportViewModel>(
                            $"api/hospitals/{accepted.HospitalId}/requests/{requestId}/doctor-report", ct);
                    }
                }
            }

            return View(model);
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            return View(new HospitalAssignmentDetailsViewModel { RequestId = requestId, LoadError = ApiErrorMessages.From(ex) });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Respond(RespondToAssignmentViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please choose Accept or Reject.";
            return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
        }

        if (model.Accept == false && string.IsNullOrWhiteSpace(model.Notes))
        {
            TempData["Error"] = "Please write the rejection reason.";
            return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
        }

        try
        {
            await PostAsync<HospitalResponseDto, HospitalAssignmentDto>(
                $"{RequestsBase}/hospital-assignments/{model.AssignmentId}/respond",
                HospitalMapper.ToDto(model), ct);

            TempData["Success"] = model.Accept == true
                ? "Assignment accepted. You can now assign an ambulance and a paramedic."
                : "Assignment rejected.";
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
        }

        return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignDoctor(AssignDoctorViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose a doctor from the list.";
            return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
        }

        try
        {
            await _api.PostNoContentAsync(
                $"api/hospitals/{model.HospitalId}/requests/{model.RequestId}/doctor-assignments",
                new { model.DoctorId }, GetAccessToken(), ct);
            TempData["Success"] = "Doctor assigned successfully. The case is now available in the doctor's dashboard.";
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
        }

        return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
    }

    // ============ Assign ambulance + paramedic (only after acceptance) ============

    [HttpGet]
    public async Task<IActionResult> AssignAmbulance(long requestId, CancellationToken ct)
    {
        try
        {
            var vm = await BuildAssignAmbulanceAsync(requestId, ct);
            if (vm is null)
            {
                TempData["Error"] = "The hospital must accept this request before an ambulance can be assigned.";
                return RedirectToAction(nameof(AssignmentDetails), new { requestId });
            }

            return View(vm);
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
            return RedirectToAction(nameof(AssignmentDetails), new { requestId });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignAmbulance(AssignAmbulanceViewModel model, CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid)
            {
                await PostAsync<AssignAmbulanceDto, AmbulanceAssignmentDto>(
                    $"{RequestsBase}/{model.RequestId}/ambulance-assignments",
                    HospitalMapper.ToDto(model), ct);

                TempData["Success"] = "Ambulance and paramedic assigned.";
                return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
            }
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            ModelState.AddModelError(string.Empty, ApiErrorMessages.From(ex));
        }

        // Re-display the form with fresh lists.
        try
        {
            var vm = await BuildAssignAmbulanceAsync(model.RequestId, ct);
            if (vm is null)
            {
                TempData["Error"] = "The hospital must accept this request before an ambulance can be assigned.";
                return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
            }

            vm.AmbulanceId = model.AmbulanceId;
            vm.ParamedicId = model.ParamedicId;
            return View(vm);
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
            return RedirectToAction(nameof(AssignmentDetails), new { requestId = model.RequestId });
        }
    }

    /// <summary>Returns null when no accepted hospital assignment exists yet (workflow is not bypassed).</summary>
    private async Task<AssignAmbulanceViewModel?> BuildAssignAmbulanceAsync(long requestId, CancellationToken ct)
    {
        var assignments = await GetAsync<List<HospitalAssignmentDto>>(
            $"{RequestsBase}/{requestId}/hospital-assignments", ct) ?? new();

        var accepted = assignments.FirstOrDefault(a => a.AssignmentStatus == AssignmentStatus.Accepted);
        if (accepted is null)
            return null;

        var ambulances = await GetAsync<List<AmbulanceDto>>(
            $"api/ambulances?hospitalId={accepted.HospitalId}&availableOnly=true", ct) ?? new();
        var paramedics = await GetAsync<List<ParamedicProfileDto>>(
            $"api/hospitals/{accepted.HospitalId}/paramedics?availableOnly=true", ct) ?? new();

        return HospitalMapper.ToAssignAmbulance(requestId, accepted, ambulances, paramedics);
    }
}
