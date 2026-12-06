
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Web.Mapping;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.EmergencyRequest;

namespace SmartEmergency.Web.Controllers;

[Authorize(Roles = Roles.Patient)]
public class EmergencyRequestController : Controller
{
    private const string RequestsPath = "api/emergency-requests";
    private const string AccessTokenKey = "AccessToken";

    private readonly ApiClient _api;

    public EmergencyRequestController(ApiClient api)
    {
        _api = api;
    }

    private string? GetAccessToken()
    {
        return HttpContext.Session.GetString(AccessTokenKey);
    }

    // ================= Create =================

    [HttpGet]
    public IActionResult Create()
    {
        return View(EmergencyRequestMapping.BuildCreateViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        CreateEmergencyRequestViewModel model,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.EmergencyTypes =
                EmergencyRequestMapping.BuildEmergencyTypeOptions();

            return View(model);
        }

        var (success, data, error, _) =
            await PostAsync<CreateEmergencyRequestDto, EmergencyRequestDto>(
                RequestsPath,
                model.ToCreateDto(),
                ct);

        if (!success || data is null)
        {
            ModelState.AddModelError(
                string.Empty,
                error ?? "The emergency request could not be sent. Please try again.");

            model.EmergencyTypes =
                EmergencyRequestMapping.BuildEmergencyTypeOptions();

            return View(model);
        }

        TempData["Success"] =
            "Your emergency request was sent. Keep this page for updates.";

        return RedirectToAction(
            nameof(Details),
            new { id = data.EmergencyRequestId });
    }

    // ================= My Requests =================

    [HttpGet]
    public async Task<IActionResult> MyRequests(CancellationToken ct)
    {
        var (success, data, error, _) =
            await GetAsync<List<EmergencyRequestDto>>(
                $"{RequestsPath}/mine", ct);

        if (!success || data is null)
        {
            return View(new EmergencyRequestListViewModel
            {
                ErrorMessage =
                    error ?? "Your emergency requests could not be loaded."
            });
        }

        return View(data.ToListViewModel());
    }

    // ================= Details =================

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        var (requestSuccess, request, requestError, _) =
            await GetAsync<EmergencyRequestDto>(
                $"{RequestsPath}/{id}", ct);

        if (!requestSuccess || request is null)
        {
            TempData["Error"] =
                requestError ?? "The emergency request was not found.";

            return RedirectToAction(nameof(MyRequests));
        }

        var warnings = new List<string>();

        var (historySuccess, history, _, _) =
            await GetAsync<List<CaseStatusHistoryDto>>(
                $"{RequestsPath}/{id}/status-history", ct);

        if (!historySuccess)
            warnings.Add("Status history is unavailable right now.");

        var (hospitalsSuccess, hospitals, _, _) =
            await GetAsync<List<HospitalAssignmentDto>>(
                $"{RequestsPath}/{id}/hospital-assignments", ct);

        if (!hospitalsSuccess)
            warnings.Add("Hospital assignment information is unavailable right now.");

        var (ambulancesSuccess, ambulances, _, _) =
            await GetAsync<List<AmbulanceAssignmentDto>>(
                $"{RequestsPath}/{id}/ambulance-assignments", ct);

        if (!ambulancesSuccess)
            warnings.Add("Ambulance assignment information is unavailable right now.");

        var model = request.ToDetailsViewModel(
            history,
            hospitals,
            ambulances,
            warnings.Count == 0 ? null : string.Join(" ", warnings));

        return View(model);
    }

    // ================= Cancel =================

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(long id, CancellationToken ct)
    {
        var (success, error, _) = await PostNoContentAsync(
            $"{RequestsPath}/{id}/cancel",
            new { },
            ct);

        if (success)
            TempData["Success"] = "The emergency request was cancelled.";
        else
            TempData["Error"] =
                error ?? "The emergency request could not be cancelled.";

        return RedirectToAction(nameof(Details), new { id });
    }

    // ================= API Helpers =================

    private async Task<(
        bool Success,
        T? Data,
        string? Error,
        int? StatusCode)> GetAsync<T>(
            string endpoint,
            CancellationToken ct)
        where T : class
    {
        try
        {
            var data = await _api.GetAsync<T>(
                endpoint,
                GetAccessToken(),
                ct);

            return (true, data, null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, null, Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return (
                false,
                null,
                "The server returned a response that could not be read.",
                null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (
                false,
                null,
                "The request to the server timed out. Please try again.",
                null);
        }
    }

    private async Task<(
        bool Success,
        TResponse? Data,
        string? Error,
        int? StatusCode)> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest body,
            CancellationToken ct)
        where TResponse : class
    {
        try
        {
            var data = await _api.PostAsync<TRequest, TResponse>(
                endpoint,
                body,
                GetAccessToken(),
                ct);

            return (true, data, null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, null, Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return (
                false,
                null,
                "The server returned a response that could not be read.",
                null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (
                false,
                null,
                "The request to the server timed out. Please try again.",
                null);
        }
    }

    private async Task<(
        bool Success,
        string? Error,
        int? StatusCode)> PostNoContentAsync<TRequest>(
            string endpoint,
            TRequest body,
            CancellationToken ct)
    {
        try
        {
            await _api.PostNoContentAsync(
                endpoint,
                body,
                GetAccessToken(),
                ct);

            return (true, null, null);
        }
        catch (HttpRequestException ex)
        {
            return (false, Describe(ex), (int?)ex.StatusCode);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (
                false,
                "The request to the server timed out. Please try again.",
                null);
        }
    }

    private static string Describe(HttpRequestException exception)
    {
        return exception.StatusCode switch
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

            _ =>
                "The server could not complete the request. Please try again."
        };
    }
}
