using System.Net;
using System.Text.Json;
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
        var (assignmentsSuccess, assignments, assignmentsError, _) =
            await GetAsync<List<AmbulanceAssignmentDto>>(
                $"{RequestsPath}/ambulance-assignments/mine",
                ct);

        if (!assignmentsSuccess || assignments is null)
        {
            return View(new ParamedicDashboardViewModel
            {
                ErrorMessage = assignmentsError
                    ?? "Your assignments could not be loaded."
            });
        }

        var items = new List<ParamedicAssignmentViewModel>(assignments.Count);

        foreach (var assignment in assignments)
        {
            var (requestSuccess, request, _, _) =
                await GetAsync<EmergencyRequestDto>(
                    $"{RequestsPath}/{assignment.EmergencyRequestId}",
                    ct);

            var item = ParamedicMapping.ToAssignment(assignment, request);
            if (!requestSuccess)
                item.LoadWarning = "Request details could not be loaded.";

            items.Add(item);
        }

        return View(new ParamedicDashboardViewModel { Assignments = items });
    }

    // ================= Assignment details =================

    [HttpGet]
    public async Task<IActionResult> AssignmentDetails(long assignmentId, CancellationToken ct)
    {
        var (assignmentSuccess, assignment, assignmentError, _) =
            await GetAsync<AmbulanceAssignmentDto>(
                $"{RequestsPath}/ambulance-assignments/{assignmentId}",
                ct);

        if (!assignmentSuccess || assignment is null)
        {
            TempData["Error"] = assignmentError ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        var (requestSuccess, request, requestError, _) =
            await GetAsync<EmergencyRequestDto>(
                $"{RequestsPath}/{assignment.EmergencyRequestId}",
                ct);

        if (!requestSuccess || request is null)
        {
            TempData["Error"] = requestError ?? "The emergency request was not found.";
            return RedirectToAction(nameof(Index));
        }

        var warnings = new List<string>();

        var (historySuccess, history, _, _) =
            await GetAsync<List<CaseStatusHistoryDto>>(
                $"{RequestsPath}/{request.EmergencyRequestId}/status-history",
                ct);
        if (!historySuccess)
            warnings.Add("Status history is unavailable right now.");

        var (hospitalsSuccess, hospitals, _, _) =
            await GetAsync<List<HospitalAssignmentDto>>(
                $"{RequestsPath}/{request.EmergencyRequestId}/hospital-assignments",
                ct);
        if (!hospitalsSuccess)
            warnings.Add("Hospital assignment information is unavailable right now.");

        var (ambulancesSuccess, ambulances, _, _) =
            await GetAsync<List<AmbulanceAssignmentDto>>(
                $"{RequestsPath}/{request.EmergencyRequestId}/ambulance-assignments",
                ct);
        if (!ambulancesSuccess)
            warnings.Add("Ambulance assignment information is unavailable right now.");

        var (profileSuccess, profile, _, _) =
            await GetAsync<MedicalProfileDto>(
                $"{PatientsPath}/{request.PatientId}/medical-profile",
                ct);

        var active = ParamedicMapping.IsActive(assignment);
        var allowedStatuses = ParamedicMapping.AllowedNextStatuses(request.CurrentStatus);

        var model = new ParamedicAssignmentDetailsViewModel
        {
            Assignment = ParamedicMapping.ToAssignment(assignment, request),
            Request = request.ToDetailsViewModel(
                history,
                hospitals,
                ambulances,
                warnings.Count == 0 ? null : string.Join(" ", warnings)),
            MedicalSummary = ParamedicMapping.ToMedicalSummary(
                profileSuccess ? profile : null,
                0,
                0,
                0),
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

        var (assignmentSuccess, assignment, assignmentError, _) =
            await GetAsync<AmbulanceAssignmentDto>(
                $"{RequestsPath}/ambulance-assignments/{model.AssignmentId}",
                ct);

        if (!assignmentSuccess || assignment is null)
        {
            TempData["Error"] = assignmentError ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        if (!ParamedicMapping.IsActive(assignment))
        {
            TempData["Error"] = "This assignment is no longer active.";
            return RedirectToAction(
                nameof(AssignmentDetails),
                new { assignmentId = model.AssignmentId });
        }

        var (requestSuccess, request, requestError, _) =
            await GetAsync<EmergencyRequestDto>(
                $"{RequestsPath}/{assignment.EmergencyRequestId}",
                ct);

        if (!requestSuccess || request is null)
        {
            TempData["Error"] = requestError ?? "The emergency request was not found.";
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

        var (changeSuccess, _, changeError, _) =
            await PostAsync<ChangeEmergencyStatusApiRequest, EmergencyRequestDto>(
                $"{RequestsPath}/{request.EmergencyRequestId}/status",
                new ChangeEmergencyStatusApiRequest { NewStatus = model.NewStatus.Value },
                ct);

        if (changeSuccess)
            TempData["Success"] = "The emergency request status was updated.";
        else
            TempData["Error"] = changeError
                ?? "The emergency request status could not be updated.";

        // Completing the request releases the ambulance and ends the active
        // assignment; the assignment details page is no longer accessible to
        // the paramedic, so go back to the dashboard instead.
        if (changeSuccess && model.NewStatus == RequestStatus.Completed)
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

        var (assignmentSuccess, assignment, assignmentError, _) =
            await GetAsync<AmbulanceAssignmentDto>(
                $"{RequestsPath}/ambulance-assignments/{model.AssignmentId}",
                ct);

        if (!assignmentSuccess || assignment is null)
        {
            return Json(new
            {
                success = false,
                message = assignmentError ?? "The assignment was not found."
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

        var (success, error, _) = await PutNoContentAsync(
            $"api/ambulances/{assignment.AmbulanceId}/location",
            new UpdateAmbulanceLocationDto
            {
                Latitude = model.Latitude,
                Longitude = model.Longitude
            },
            ct);

        if (!success)
        {
            _logger.LogWarning(
                "Ambulance {AmbulanceId} location update failed for assignment {AssignmentId}: {Error}",
                assignment.AmbulanceId,
                assignment.AmbulanceAssignmentId,
                error);
        }

        return Json(new
        {
            success,
            message = success
                ? "Location updated."
                : error ?? "The location could not be updated."
        });
    }

    // ================= Medical information (read-only) =================

    [HttpGet]
    public async Task<IActionResult> MedicalInformation(long assignmentId, CancellationToken ct)
    {
        var (assignmentSuccess, assignment, assignmentError, _) =
            await GetAsync<AmbulanceAssignmentDto>(
                $"{RequestsPath}/ambulance-assignments/{assignmentId}",
                ct);

        if (!assignmentSuccess || assignment is null)
        {
            TempData["Error"] = assignmentError ?? "The assignment was not found.";
            return RedirectToAction(nameof(Index));
        }

        var (requestSuccess, request, requestError, _) =
            await GetAsync<EmergencyRequestDto>(
                $"{RequestsPath}/{assignment.EmergencyRequestId}",
                ct);

        if (!requestSuccess || request is null)
        {
            TempData["Error"] = requestError ?? "The emergency request was not found.";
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

        var (profileSuccess, profile, _, profileStatusCode) =
            await GetAsync<MedicalProfileDto>(
                $"{basePath}/medical-profile",
                ct);
        if (profileSuccess && profile is not null)
        {
            model.HasProfile = true;
            model.Profile = ParamedicMapping.ToProfile(profile);
        }
        else if (profileStatusCode != 404)
        {
            warnings.Add("The medical profile could not be loaded.");
        }

        var (diseasesSuccess, diseases, _, _) =
            await GetAsync<List<PatientChronicDiseaseDto>>(
                $"{basePath}/chronic-diseases",
                ct);
        if (diseasesSuccess && diseases is not null)
            model.ChronicDiseases = diseases.Select(ParamedicMapping.ToCondition).ToList();
        else
            warnings.Add("Chronic diseases could not be loaded.");

        var (allergiesSuccess, allergies, _, _) =
            await GetAsync<List<PatientAllergyDto>>(
                $"{basePath}/allergies",
                ct);
        if (allergiesSuccess && allergies is not null)
            model.Allergies = allergies.Select(ParamedicMapping.ToAllergy).ToList();
        else
            warnings.Add("Allergies could not be loaded.");

        var (medicationsSuccess, medications, _, _) =
            await GetAsync<List<PatientMedicationDto>>(
                $"{basePath}/medications",
                ct);
        if (medicationsSuccess && medications is not null)
            model.Medications = medications.Select(ParamedicMapping.ToMedication).ToList();
        else
            warnings.Add("Medications could not be loaded.");

        if (warnings.Count > 0)
            model.ErrorMessage = string.Join(" ", warnings.Distinct());

        return View(model);
    }

    // ================= API helpers =================

    private async Task<(bool Success, T? Data, string? Error, int? StatusCode)> GetAsync<T>(
        string endpoint,
        CancellationToken ct) where T : class
    {
        try
        {
            return (true, await _api.GetAsync<T>(endpoint, ct), null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, null, Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return (false, null, "The server returned a response that could not be read.", null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, null, "The request to the server timed out. Please try again.", null);
        }
    }

    private async Task<(bool Success, TResponse? Data, string? Error, int? StatusCode)> PostAsync<TRequest, TResponse>(
        string endpoint,
        TRequest body,
        CancellationToken ct) where TResponse : class
    {
        try
        {
            return (true, await _api.PostAsync<TRequest, TResponse>(endpoint, body, ct), null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, null, Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return (false, null, "The server returned a response that could not be read.", null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, null, "The request to the server timed out. Please try again.", null);
        }
    }

    private async Task<(bool Success, string? Error, int? StatusCode)> PutNoContentAsync<TRequest>(
        string endpoint,
        TRequest body,
        CancellationToken ct)
    {
        try
        {
            await _api.PutAsync<TRequest, object>(endpoint, body, ct);
            return (true, null, null);
        }
        catch (JsonException)
        {
            // ApiClient always reads a JSON body; a 204 response has no body.
            return (true, null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, Describe(ex), (int?)ex.StatusCode);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "The request to the server timed out. Please try again.", null);
        }
    }

    private static string Describe(HttpRequestException exception) =>
        exception.StatusCode switch
        {
            HttpStatusCode.BadRequest =>
                "The request was rejected. Please check the entered data and try again.",
            HttpStatusCode.Unauthorized =>
                "Your session is not authenticated. Please sign in again.",
            HttpStatusCode.Forbidden =>
                "You are not allowed to perform this operation.",
            HttpStatusCode.NotFound =>
                "The requested item was not found.",
            HttpStatusCode.Conflict =>
                "This operation conflicts with the current state. Refresh the page and try again.",
            HttpStatusCode.InternalServerError =>
                "A server error occurred. Please try again later.",
            _ => "The server could not complete the request. Please try again."
        };
}
