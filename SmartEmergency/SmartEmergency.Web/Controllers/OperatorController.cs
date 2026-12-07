using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.Common.Models;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Operator;

namespace SmartEmergency.Web.Controllers;

[Authorize(Roles = Roles.Operator + "," + Roles.Admin)]
public class OperatorController : Controller
{
    private readonly ApiClient _apiClient;
    private readonly IConfiguration _configuration;

    public OperatorController(
        ApiClient apiClient,
        IConfiguration configuration)
    {
        _apiClient = apiClient;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Requests(
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        try
        {
            var result = await _apiClient.GetAsync<PagedResult<EmergencyRequestDto>>(
                $"api/emergency-requests?PageNumber={pageNumber}&PageSize={pageSize}",
                token,
                ct);

            return View(result ?? new PagedResult<EmergencyRequestDto>
            {
                PageNumber = pageNumber,
                PageSize = pageSize
            });
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "Could not load emergency requests from the API.";
            return View(new PagedResult<EmergencyRequestDto>
            {
                PageNumber = pageNumber,
                PageSize = pageSize
            });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        try
        {
            var request = await _apiClient.GetAsync<EmergencyRequestDto>(
                $"api/emergency-requests/{id}", token, ct);

            if (request is null)
                return NotFound();

            var ambulanceAssignments = await _apiClient.GetAsync<List<AmbulanceAssignmentDto>>(
                $"api/emergency-requests/{id}/ambulance-assignments", token, ct);
            var hospitalAssignments = await _apiClient.GetAsync<List<HospitalAssignmentDto>>(
                $"api/emergency-requests/{id}/hospital-assignments", token, ct);

            ViewBag.AmbulanceAssignments = ambulanceAssignments ?? new List<AmbulanceAssignmentDto>();
            ViewBag.HospitalAssignments = hospitalAssignments ?? new List<HospitalAssignmentDto>();

            var aiResultJson = TempData["AiTriageResult"] as string;
            if (!string.IsNullOrWhiteSpace(aiResultJson))
            {
                try
                {
                    ViewBag.AiTriageResult = JsonSerializer.Deserialize<AiTriageViewModel>(aiResultJson);
                }
                catch (JsonException)
                {
                    ViewBag.AiTriageMessage = "The saved AI result could not be displayed. You can run the analysis again.";
                }
            }

            return View(request);
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "Could not load this emergency request.";
            return RedirectToAction(nameof(Requests));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnalyzeWithAi(long requestId, CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        try
        {
            var result = await _apiClient.PostAsync<object, AiTriageViewModel>(
                $"api/emergency-requests/{requestId}/ai-triage",
                new { },
                token,
                ct);

            if (result is null)
                TempData["ErrorMessage"] = "The AI service returned an empty response.";
            else
                TempData["AiTriageResult"] = JsonSerializer.Serialize(result);
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "AI analysis could not be completed. Continue with normal operator review.";
        }

        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveAiSuggestions(
        long requestId,
        long aiTriageResultId,
        CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        if (aiTriageResultId <= 0)
        {
            TempData["ErrorMessage"] = "Select a valid AI analysis before approving suggestions.";
            return RedirectToAction(nameof(Details), new { id = requestId });
        }

        try
        {
            await _apiClient.PostNoContentAsync(
                $"api/emergency-requests/{requestId}/ai-triage/{aiTriageResultId}/approve",
                new { }, token, ct);

            TempData["SuccessMessage"] = "AI suggestions were reviewed and applied to the emergency request.";
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "The AI suggestions could not be applied. The request may have progressed or the suggestions may no longer be valid.";
        }

        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendToNextHospital(long requestId, CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        try
        {
            await _apiClient.PostNoContentAsync(
                $"api/emergency-requests/{requestId}/hospital-assignments/next",
                new { }, token, ct);

            TempData["SuccessMessage"] = "The request was sent to the next suitable hospital.";
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "The next hospital could not be assigned. Check the request status and hospital availability.";
        }

        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelHospitalAssignment(long assignmentId, long requestId, CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        try
        {
            await _apiClient.PostNoContentAsync(
                $"api/emergency-requests/hospital-assignments/{assignmentId}/cancel",
                new { }, token, ct);
            TempData["SuccessMessage"] = "Hospital assignment cancelled. The operator can now contact another hospital.";
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "The hospital assignment could not be cancelled. It may have an active ambulance assignment.";
        }

        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStatus(
        long requestId,
        string newStatus,
        CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        if (!Enum.TryParse<RequestStatus>(newStatus, true, out var parsedStatus) ||
            !Enum.IsDefined(parsedStatus))
        {
            TempData["ErrorMessage"] = "Select a valid status.";
            return RedirectToAction(nameof(Details), new { id = requestId });
        }

        try
        {
            await _apiClient.PostNoContentAsync(
                $"api/emergency-requests/{requestId}/status",
                new { NewStatus = parsedStatus }, token, ct);

            TempData["SuccessMessage"] = "Emergency request status updated.";
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "The status could not be changed. The API may have rejected this transition.";
        }

        return RedirectToAction(nameof(Details), new { id = requestId });
    }

    [HttpGet]
    public async Task<IActionResult> Tracking(CancellationToken ct)
    {
        var token = HttpContext.Session.GetString("AccessToken");
        if (string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Login", "Account");

        var trackingItems = new List<object>();

        try
        {
            var hospitals = await _apiClient.GetAsync<List<HospitalDto>>(
                "api/hospitals?activeOnly=true", token, ct) ?? new();

            foreach (var hospital in hospitals)
            {
                try
                {
                    var ambulances = await _apiClient.GetAsync<List<AmbulanceDto>>(
                        $"api/ambulances?hospitalId={hospital.HospitalId}", token, ct) ?? new();

                    trackingItems.AddRange(ambulances.Select(ambulance => new
                    {
                        ambulanceId = ambulance.AmbulanceId,
                        hospitalId = ambulance.HospitalId,
                        hospitalName = hospital.Name,
                        vehicleNumber = ambulance.VehicleNumber,
                        status = ambulance.AmbulanceStatus.ToString(),
                        latitude = ambulance.LastKnownLatitude,
                        longitude = ambulance.LastKnownLongitude
                    }));
                }
                catch (HttpRequestException)
                {
                    // Keep other hospitals visible if one hospital's ambulance feed fails.
                }
            }
        }
        catch (HttpRequestException)
        {
            TempData["ErrorMessage"] = "Could not load the current ambulance locations. Live updates will reconnect when the API is available.";
        }

        var apiBaseUrl = _configuration["ApiSettings:BaseUrl"];
        if (string.IsNullOrWhiteSpace(apiBaseUrl) ||
            !Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var apiUri))
        {
            TempData["ErrorMessage"] = "The API base URL is not configured correctly.";
            return View();
        }

        ViewBag.TrackingData = JsonSerializer.Serialize(trackingItems);
        ViewBag.HubUrl = new Uri(apiUri, "hubs/emergency").ToString();
        ViewBag.AccessToken = token;

        return View();
    }
}
