using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Web.Mapping;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.EmergencyRequest;

namespace SmartEmergency.Web.Controllers;

/// <summary>
/// Patient emergency request pages. Every call goes through the shared
/// <see cref="ApiClient"/> and the API enforces ownership and business rules.
/// </summary>
[Authorize(Roles = Roles.Patient)]
public class EmergencyRequestController : Controller
{
    private const string RequestsPath = "api/emergency-requests";

    private readonly ApiClient _api;

    public EmergencyRequestController(ApiClient api) => _api = api;

    // ================= Create =================

    [HttpGet]
    public IActionResult Create() =>
        View(EmergencyRequestMapping.BuildCreateViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        CreateEmergencyRequestViewModel model,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.EmergencyTypes = EmergencyRequestMapping.BuildEmergencyTypeOptions();
            return View(model);
        }

        var result = await _api.TryPostAsync<CreateEmergencyRequestDto, EmergencyRequestDto>(
            RequestsPath,
            model.ToCreateDto(),
            ct);

        if (!result.Success || result.Data is null)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The emergency request could not be sent. Please try again.");
            model.EmergencyTypes = EmergencyRequestMapping.BuildEmergencyTypeOptions();
            return View(model);
        }

        TempData["Success"] = "Your emergency request was sent. Keep this page for updates.";
        return RedirectToAction(nameof(Details), new { id = result.Data.EmergencyRequestId });
    }

    // ================= My requests =================

    [HttpGet]
    public async Task<IActionResult> MyRequests(CancellationToken ct)
    {
        var result = await _api.TryGetAsync<List<EmergencyRequestDto>>(
            $"{RequestsPath}/mine",
            ct);

        if (!result.Success || result.Data is null)
        {
            return View(new EmergencyRequestListViewModel
            {
                ErrorMessage = result.Error
                    ?? "Your emergency requests could not be loaded."
            });
        }

        return View(result.Data.ToListViewModel());
    }

    // ================= Details =================

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        var requestResult = await _api.TryGetAsync<EmergencyRequestDto>(
            $"{RequestsPath}/{id}",
            ct);

        var request = requestResult.Data;
        if (!requestResult.Success || request is null)
        {
            TempData["Error"] = requestResult.Error
                ?? "The emergency request was not found.";
            return RedirectToAction(nameof(MyRequests));
        }

        var warnings = new List<string>();

        var history = await _api.TryGetAsync<List<CaseStatusHistoryDto>>(
            $"{RequestsPath}/{id}/status-history",
            ct);
        if (!history.Success)
            warnings.Add("Status history is unavailable right now.");

        var hospitals = await _api.TryGetAsync<List<HospitalAssignmentDto>>(
            $"{RequestsPath}/{id}/hospital-assignments",
            ct);
        if (!hospitals.Success)
            warnings.Add("Hospital assignment information is unavailable right now.");

        var ambulances = await _api.TryGetAsync<List<AmbulanceAssignmentDto>>(
            $"{RequestsPath}/{id}/ambulance-assignments",
            ct);
        if (!ambulances.Success)
            warnings.Add("Ambulance assignment information is unavailable right now.");

        var model = request.ToDetailsViewModel(
            history.Data,
            hospitals.Data,
            ambulances.Data,
            warnings.Count == 0 ? null : string.Join(" ", warnings));

        return View(model);
    }

    // ================= Cancel =================

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(long id, CancellationToken ct)
    {
        var result = await _api.TryPostNoContentAsync(
            $"{RequestsPath}/{id}/cancel",
            new { },
            ct);

        if (result.Success)
            TempData["Success"] = "The emergency request was cancelled.";
        else
            TempData["Error"] = result.Error
                ?? "The emergency request could not be cancelled.";

        return RedirectToAction(nameof(Details), new { id });
    }
}
