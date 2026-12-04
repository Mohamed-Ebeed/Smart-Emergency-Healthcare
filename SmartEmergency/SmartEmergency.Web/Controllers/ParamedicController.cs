using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Application.Patients.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Domain.Rules;
using SmartEmergency.Web.Mapping;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Paramedic;

namespace SmartEmergency.Web.Controllers;

/// <summary>
/// Paramedic dashboard and assignment pages. The API only returns the
/// assignments of the signed-in paramedic, and it re-checks the assignment
/// ownership for every status change and location update.
/// </summary>
[Authorize(Roles = Roles.Paramedic)]
public class ParamedicController : Controller
{
    private const string RequestsPath = "api/emergency-requests";
    private const string PatientsPath = "api/patients";

    private readonly ApiClient _api;
    private readonly ILogger<ParamedicController> _logger;

    public ParamedicController(ApiClient api, ILogger<ParamedicController> logger)
    {
        _api = api;
        _logger = logger;
    }

    // ================= Dashboard =================

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var assignmentsResult = await _api.TryGetAsync<List<AmbulanceAssignmentDto>>(
            $"{RequestsPath}/ambulance-assignments/mine",
            ct);

        if (!assignmentsResult.Success || assignmentsResult.Data is null)
        {
            return View(new ParamedicDashboardViewModel
            {
                ErrorMessage = assignmentsResult.Error
                    ?? "Your assignments could not be loaded."
            });
        }

        var items = new List<ParamedicAssignmentViewModel>(
            assignmentsResult.Data.Count);

        foreach (var assignment in assignmentsResult.Data)
        {
            var requestResult = await _api.TryGetAsync<EmergencyRequestDto>(
                $"{RequestsPath}/{assignment.EmergencyRequestId}",
                ct);

            var item = ParamedicMapping.ToAssignment(assignment, requestResult.Data);
            if (!requestResult.Success)
                item.LoadWarning = "Request details could not be loaded.";

            items.Add(item);
        }

        return View(new ParamedicDashboardViewModel { Assignments = items });
    }

    // ================= Assignment details =================

    [HttpGet]
    public async Task<IActionResult> AssignmentDetails(long assignmentId, CancellationToken ct)
    {
        var assignmentResult = await _api.TryGetAsync<AmbulanceAssignmentDto>(
            $"{RequestsPath}/ambulance-assignments/{assignmentId}",
            ct);

        var assignment = assignmentResult.Data;
        if (!assignmentResult.Success || assignment is null)
        {
            TempData["Error"] = assignmentResult.Error
                ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        var requestResult = await _api.TryGetAsync<EmergencyRequestDto>(
            $"{RequestsPath}/{assignment.EmergencyRequestId}",
            ct);

        var request = requestResult.Data;
        if (!requestResult.Success || request is null)
        {
            TempData["Error"] = requestResult.Error
                ?? "The emergency request was not found.";
            return RedirectToAction(nameof(Index));
        }

        var warnings = new List<string>();

        var history = await _api.TryGetAsync<List<CaseStatusHistoryDto>>(
            $"{RequestsPath}/{request.EmergencyRequestId}/status-history",
            ct);
        if (!history.Success)
            warnings.Add("Status history is unavailable right now.");

        var hospitals = await _api.TryGetAsync<List<HospitalAssignmentDto>>(
            $"{RequestsPath}/{request.EmergencyRequestId}/hospital-assignments",
            ct);
        if (!hospitals.Success)
            warnings.Add("Hospital assignment information is unavailable right now.");

        var ambulances = await _api.TryGetAsync<List<AmbulanceAssignmentDto>>(
            $"{RequestsPath}/{request.EmergencyRequestId}/ambulance-assignments",
            ct);
        if (!ambulances.Success)
            warnings.Add("Ambulance assignment information is unavailable right now.");

        var profile = await _api.TryGetAsync<MedicalProfileDto>(
            $"{PatientsPath}/{request.PatientId}/medical-profile",
            ct);

        var active = ParamedicMapping.IsActive(assignment);
        var allowedStatuses = ParamedicMapping.AllowedNextStatuses(request.CurrentStatus);

        var model = new ParamedicAssignmentDetailsViewModel
        {
            Assignment = ParamedicMapping.ToAssignment(assignment, request),
            Request = request.ToDetailsViewModel(
                history.Data,
                hospitals.Data,
                ambulances.Data,
                warnings.Count == 0 ? null : string.Join(" ", warnings)),
            MedicalSummary = ParamedicMapping.ToMedicalSummary(profile.Data, 0, 0, 0),
            UpdateStatus = new UpdateEmergencyStatusViewModel
            {
                AssignmentId = assignment.AmbulanceAssignmentId,
                EmergencyRequestId = request.EmergencyRequestId,
                CurrentStatus = request.CurrentStatus,
                AllowedStatuses = ParamedicMapping.BuildStatusOptions(request.CurrentStatus)
            },
            CanUpdateStatus = active && allowedStatuses.Count > 0,
            CanTrackLocation = active &&
                !RequestStatusTransitions.IsFinalStatus(request.CurrentStatus),
            LocationUpdateIntervalSeconds = ParamedicMapping.LocationUpdateIntervalSeconds
        };

        return View(model);
    }

    // ================= Update emergency status =================

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        UpdateEmergencyStatusViewModel model,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please choose a valid next status.";
            return RedirectToAction(
                nameof(AssignmentDetails),
                new { assignmentId = model.AssignmentId });
        }

        var assignmentResult = await _api.TryGetAsync<AmbulanceAssignmentDto>(
            $"{RequestsPath}/ambulance-assignments/{model.AssignmentId}",
            ct);

        var assignment = assignmentResult.Data;
        if (!assignmentResult.Success || assignment is null)
        {
            TempData["Error"] = assignmentResult.Error
                ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        if (!ParamedicMapping.IsActive(assignment))
        {
            TempData["Error"] = "This assignment is no longer active.";
            return RedirectToAction(
                nameof(AssignmentDetails),
                new { assignmentId = model.AssignmentId });
        }

        var requestResult = await _api.TryGetAsync<EmergencyRequestDto>(
            $"{RequestsPath}/{assignment.EmergencyRequestId}",
            ct);

        var request = requestResult.Data;
        if (!requestResult.Success || request is null)
        {
            TempData["Error"] = requestResult.Error
                ?? "The emergency request was not found.";
            return RedirectToAction(
                nameof(AssignmentDetails),
                new { assignmentId = model.AssignmentId });
        }

        // Never trust the posted status: recompute what is allowed right now.
        var allowed = ParamedicMapping.AllowedNextStatuses(request.CurrentStatus);
        if (model.NewStatus is null || !allowed.Contains(model.NewStatus.Value))
        {
            TempData["Error"] =
                "This status change is not allowed for the current request status.";
            return RedirectToAction(
                nameof(AssignmentDetails),
                new { assignmentId = model.AssignmentId });
        }

        var result = await _api.TryPostAsync<ChangeEmergencyStatusApiRequest, EmergencyRequestDto>(
            $"{RequestsPath}/{request.EmergencyRequestId}/status",
            new ChangeEmergencyStatusApiRequest { NewStatus = model.NewStatus.Value },
            ct);

        if (result.Success)
            TempData["Success"] = "The emergency request status was updated.";
        else
            TempData["Error"] = result.Error
                ?? "The emergency request status could not be updated.";

        // Completing the request releases the ambulance and ends the active
        // assignment; the assignment details page is no longer accessible to
        // the paramedic, so go back to the dashboard instead.
        if (result.Success && model.NewStatus == RequestStatus.Completed)
            return RedirectToAction(nameof(Index));

        return RedirectToAction(
            nameof(AssignmentDetails),
            new { assignmentId = model.AssignmentId });
    }

    // ================= Ambulance location =================

    /// <summary>
    /// Called periodically by the assignment page. The ambulance id is always
    /// taken from the assignment on the server; the browser never chooses it.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateLocation(
        [FromBody] UpdateAmbulanceLocationViewModel model,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Json(new
            {
                success = false,
                message = "The location values are not valid."
            });
        }

        var assignmentResult = await _api.TryGetAsync<AmbulanceAssignmentDto>(
            $"{RequestsPath}/ambulance-assignments/{model.AssignmentId}",
            ct);

        var assignment = assignmentResult.Data;
        if (!assignmentResult.Success || assignment is null)
        {
            return Json(new
            {
                success = false,
                message = assignmentResult.Error ?? "The assignment was not found."
            });
        }

        if (!ParamedicMapping.IsActive(assignment))
        {
            return Json(new
            {
                success = false,
                message = "Location tracking is only allowed for an active assignment."
            });
        }

        var result = await _api.TryPutNoContentAsync(
            $"api/ambulances/{assignment.AmbulanceId}/location",
            new UpdateAmbulanceLocationDto
            {
                Latitude = model.Latitude,
                Longitude = model.Longitude
            },
            ct);

        if (!result.Success)
        {
            _logger.LogWarning(
                "Ambulance {AmbulanceId} location update failed for assignment {AssignmentId}: {Error}",
                assignment.AmbulanceId,
                assignment.AmbulanceAssignmentId,
                result.Error);
        }

        return Json(new
        {
            success = result.Success,
            message = result.Success
                ? "Location updated."
                : result.Error ?? "The location could not be updated."
        });
    }

    // ================= Medical information (read-only) =================

    [HttpGet]
    public async Task<IActionResult> MedicalInformation(long assignmentId, CancellationToken ct)
    {
        var assignmentResult = await _api.TryGetAsync<AmbulanceAssignmentDto>(
            $"{RequestsPath}/ambulance-assignments/{assignmentId}",
            ct);

        var assignment = assignmentResult.Data;
        if (!assignmentResult.Success || assignment is null)
        {
            TempData["Error"] = assignmentResult.Error
                ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        var requestResult = await _api.TryGetAsync<EmergencyRequestDto>(
            $"{RequestsPath}/{assignment.EmergencyRequestId}",
            ct);

        var request = requestResult.Data;
        if (!requestResult.Success || request is null)
        {
            TempData["Error"] = requestResult.Error
                ?? "The emergency request was not found.";
            return RedirectToAction(nameof(Index));
        }

        var model = new ParamedicMedicalInformationViewModel
        {
            AssignmentId = assignment.AmbulanceAssignmentId,
            EmergencyRequestId = request.EmergencyRequestId,
            PatientId = request.PatientId,
            // The API exposes emergency contacts to Admin only.
            CanViewEmergencyContacts = false
        };

        var warnings = new List<string>();
        var basePath = $"{PatientsPath}/{request.PatientId}";

        var profile = await _api.TryGetAsync<MedicalProfileDto>(
            $"{basePath}/medical-profile",
            ct);
        if (profile.Success && profile.Data is not null)
        {
            model.HasProfile = true;
            model.Profile = ParamedicMapping.ToProfile(profile.Data);
        }
        else if (profile.StatusCode != 404)
        {
            warnings.Add("The medical profile could not be loaded.");
        }

        var diseases = await _api.TryGetAsync<List<PatientChronicDiseaseDto>>(
            $"{basePath}/chronic-diseases",
            ct);
        if (diseases.Success && diseases.Data is not null)
            model.ChronicDiseases = diseases.Data.Select(ParamedicMapping.ToCondition).ToList();
        else
            warnings.Add("Chronic diseases could not be loaded.");

        var allergies = await _api.TryGetAsync<List<PatientAllergyDto>>(
            $"{basePath}/allergies",
            ct);
        if (allergies.Success && allergies.Data is not null)
            model.Allergies = allergies.Data.Select(ParamedicMapping.ToAllergy).ToList();
        else
            warnings.Add("Allergies could not be loaded.");

        var medications = await _api.TryGetAsync<List<PatientMedicationDto>>(
            $"{basePath}/medications",
            ct);
        if (medications.Success && medications.Data is not null)
            model.Medications = medications.Data.Select(ParamedicMapping.ToMedication).ToList();
        else
            warnings.Add("Medications could not be loaded.");

        if (warnings.Count > 0)
            model.ErrorMessage = string.Join(" ", warnings.Distinct());

        return View(model);
    }
}
