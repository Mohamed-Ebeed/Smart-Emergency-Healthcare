using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Domain.Common;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Doctor;

namespace SmartEmergency.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public sealed class DoctorController : Controller
{
    private readonly ApiClient _api;

    public DoctorController(ApiClient api) => _api = api;

    private string? AccessToken => HttpContext.Session.GetString("AccessToken");

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            return RedirectToAction("Login", "Account");

        try
        {
            var model = await _api.GetAsync<DoctorDashboardViewModel>("api/doctor/dashboard", AccessToken, ct);
            return View(model ?? new DoctorDashboardViewModel());
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = "Could not load your doctor dashboard. Check your account's doctor profile and try again.";
            return View(new DoctorDashboardViewModel());
        }
    }

    [HttpGet]
    public async Task<IActionResult> Updates(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            return Unauthorized();

        try
        {
            var model = await _api.GetAsync<DoctorDashboardViewModel>("api/doctor/dashboard", AccessToken, ct);
            if (model is null) return NoContent();

            return Json(new
            {
                assignedCases = model.AssignedCases,
                pendingAssessment = model.PendingAssessment,
                completedAssessments = model.CompletedAssessments,
                criticalCases = model.CriticalCases,
                cases = model.Cases.Select(x => new
                {
                    x.EmergencyRequestId,
                    x.PatientName,
                    x.EmergencyType,
                    x.Description,
                    priority = x.Priority?.ToString() ?? "Unassigned",
                    status = x.Status.ToString(),
                    assessmentCompleted = x.AssessmentCompleted,
                    isDepartmentCase = x.IsDepartmentCase
                })
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            return RedirectToAction("Login", "Account");

        try
        {
            var model = await _api.GetAsync<DoctorCaseDetailsViewModel>($"api/doctor/cases/{id}", AccessToken, ct);
            return model is null ? NotFound() : View(model);
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = "The case could not be loaded. It may not be assigned to your doctor account.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAssessment(SaveDoctorAssessmentViewModel model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            return RedirectToAction("Login", "Account");

        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(model.AssessmentNotes))
        {
            TempData["Error"] = "Initial assessment is required.";
            return RedirectToAction(nameof(Details), new { id = model.RequestId });
        }

        try
        {
            await _api.PostNoContentAsync("api/doctor/cases/" + model.RequestId + "/assessment", new
            {
                model.AssessedPriority,
                model.AssessmentNotes,
                model.DoctorNote,
                model.TreatmentDetails
            }, AccessToken, ct);
            TempData["Success"] = "Your assessment and clinical entries were saved.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = "The assessment could not be saved. Confirm that the case is assigned to you and accepted by your hospital.";
        }

        return RedirectToAction(nameof(Details), new { id = model.RequestId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(long id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            return RedirectToAction("Login", "Account");

        try
        {
            await _api.PostNoContentAsync("api/doctor/cases/" + id + "/complete", new { }, AccessToken, ct);
            TempData["Success"] = "Your part of this case has been marked complete. Hospital admission and emergency closure remain separate.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = "Complete an initial assessment before marking your work as complete.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
