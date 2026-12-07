using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.Patients.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Web.Helpers;
using SmartEmergency.Web.Mapping;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Patient;

namespace SmartEmergency.Web.Controllers;

/// <summary>
/// Patient profile + medical information pages. All data goes through the existing ApiClient.
/// Patients may maintain self-reported medical information. The API still scopes every
/// update to the authenticated patient's own record; clinicians can verify clinical details.
/// </summary>
[Authorize(Roles = Roles.Patient)]
public class PatientController : Controller
{
    private readonly ApiClient _api;

    public PatientController(ApiClient api) => _api = api;

    private string? GetAccessToken() =>
        HttpContext.Session.GetString("AccessToken");

    private Task<T?> GetAsync<T>(string endpoint, CancellationToken ct)
        where T : class =>
        _api.GetAsync<T>(endpoint, GetAccessToken(), ct);

    private Task<TResponse?> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest data, CancellationToken ct)
        where TResponse : class =>
        _api.PostAsync<TRequest, TResponse>(endpoint, data, GetAccessToken(), ct);

    private Task<TResponse?> PutAsync<TRequest, TResponse>(
        string endpoint, TRequest data, CancellationToken ct)
        where TResponse : class =>
        _api.PutAsync<TRequest, TResponse>(endpoint, data, GetAccessToken(), ct);

    private Task DeleteAsync(string endpoint, CancellationToken ct) =>
        _api.DeleteAsync(endpoint, GetAccessToken(), ct);

    // ============ Pages ============

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try
        {
            return View(await LoadMedicalInformationAsync(ct));
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            return View(new PatientMedicalInformationViewModel { LoadError = ApiErrorMessages.From(ex) });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        try
        {
            var me = await GetAsync<PatientDto>("api/patients/me", ct);
            if (me is null)
                return View(new PatientProfileViewModel { LoadError = "No patient record was found for this account." });

            return View(PatientMapper.ToViewModel(me));
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            return View(new PatientProfileViewModel { LoadError = ApiErrorMessages.From(ex) });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(PatientProfileViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            await PutAsync<UpdatePatientDto, PatientDto>("api/patients/me", PatientMapper.ToUpdateDto(model), ct);
            TempData["Success"] = "Your profile was updated.";
            return RedirectToAction(nameof(Profile));
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            ModelState.AddModelError(string.Empty, ApiErrorMessages.From(ex));
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> MedicalInformation(CancellationToken ct)
    {
        try
        {
            return View(await LoadMedicalInformationAsync(ct));
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            return View(new PatientMedicalInformationViewModel { LoadError = ApiErrorMessages.From(ex) });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMedicalProfile(MedicalProfileViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .Where(m => !string.IsNullOrWhiteSpace(m)));
            return RedirectToAction(nameof(MedicalInformation));
        }

        try
        {
            var patient = await GetAsync<PatientDto>("api/patients/me", ct)
                ?? throw new HttpRequestException("No patient record is linked to this account.", null, HttpStatusCode.NotFound);

            await PutAsync<UpdateMedicalProfileDto, MedicalProfileDto>(
                $"api/patients/{patient.PatientId}/medical-profile",
                PatientMapper.ToUpdateDto(model), ct);

            TempData["Success"] = "Your self-reported medical profile was saved. Clinical details should be verified by a healthcare professional.";
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
        }

        return RedirectToAction(nameof(MedicalInformation));
    }

    // ============ Chronic diseases ============

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddChronicDisease(ChronicDiseaseViewModel model) =>
        RunAsync((basePath, ct) => PostAsync<AddPatientChronicDiseaseDto, PatientChronicDiseaseDto>(
            $"{basePath}/chronic-diseases", PatientMapper.ToAddDto(model), ct),
            "Chronic disease added.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateChronicDisease(int id, ChronicDiseaseViewModel model) =>
        RunAsync((basePath, ct) => PutAsync<UpdatePatientChronicDiseaseDto, PatientChronicDiseaseDto>(
            $"{basePath}/chronic-diseases/{id}", PatientMapper.ToUpdateDto(model), ct),
            "Chronic disease updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RemoveChronicDisease(int id) =>
        RunAsync((basePath, ct) => DeleteAsync($"{basePath}/chronic-diseases/{id}", ct),
            "Chronic disease removed.");

    // ============ Allergies ============

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddAllergy(AllergyViewModel model) =>
        RunAsync((basePath, ct) => PostAsync<AddPatientAllergyDto, PatientAllergyDto>(
            $"{basePath}/allergies", PatientMapper.ToAddDto(model), ct),
            "Allergy added.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateAllergy(int id, AllergyViewModel model) =>
        RunAsync((basePath, ct) => PutAsync<UpdatePatientAllergyDto, PatientAllergyDto>(
            $"{basePath}/allergies/{id}", PatientMapper.ToUpdateDto(model), ct),
            "Allergy updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RemoveAllergy(int id) =>
        RunAsync((basePath, ct) => DeleteAsync($"{basePath}/allergies/{id}", ct),
            "Allergy removed.");

    // ============ Medications ============

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddMedication(MedicationViewModel model) =>
        RunAsync((basePath, ct) => PostAsync<AddPatientMedicationDto, PatientMedicationDto>(
            $"{basePath}/medications", PatientMapper.ToAddDto(model), ct),
            "Medication added.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateMedication(int id, MedicationViewModel model) =>
        RunAsync((basePath, ct) => PutAsync<UpdatePatientMedicationDto, PatientMedicationDto>(
            $"{basePath}/medications/{id}", PatientMapper.ToUpdateDto(model), ct),
            "Medication updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RemoveMedication(int id) =>
        RunAsync((basePath, ct) => DeleteAsync($"{basePath}/medications/{id}", ct),
            "Medication removed.");

    // ============ Emergency contacts ============

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddEmergencyContact(EmergencyContactViewModel model) =>
        RunAsync((basePath, ct) => PostAsync<SaveEmergencyContactDto, EmergencyContactDto>(
            $"{basePath}/emergency-contacts", PatientMapper.ToSaveDto(model), ct),
            "Emergency contact added.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateEmergencyContact(int id, EmergencyContactViewModel model) =>
        RunAsync((basePath, ct) => PutAsync<SaveEmergencyContactDto, EmergencyContactDto>(
            $"{basePath}/emergency-contacts/{id}", PatientMapper.ToSaveDto(model), ct),
            "Emergency contact updated.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RemoveEmergencyContact(int id) =>
        RunAsync((basePath, ct) => DeleteAsync($"{basePath}/emergency-contacts/{id}", ct),
            "Emergency contact removed.");

    // The dedicated PUT .../{id}/primary endpoint answers 204 NoContent, and the existing ApiClient.PutAsync
    // always tries to parse a JSON body. So we use the normal update endpoint with IsPrimary = true instead
    // (the API service clears the flag on the other contacts).
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SetPrimaryEmergencyContact(int id) =>
        RunAsync(async (basePath, ct) =>
        {
            var contacts = await GetAsync<List<EmergencyContactDto>>($"{basePath}/emergency-contacts", ct)
                           ?? new List<EmergencyContactDto>();
            var contact = contacts.FirstOrDefault(c => c.EmergencyContactId == id)
                          ?? throw new HttpRequestException("Contact not found.", null, HttpStatusCode.NotFound);

            var dto = PatientMapper.ToSaveDto(contact);
            dto.IsPrimary = true;
            await PutAsync<SaveEmergencyContactDto, EmergencyContactDto>(
                $"{basePath}/emergency-contacts/{id}", dto, ct);
        }, "Primary emergency contact updated.");

    // ============ Helpers ============

    /// <summary>Runs a self-service write against api/patients/{myId}/..., then redirects back to the page.</summary>
    private async Task<IActionResult> RunAsync(Func<string, CancellationToken, Task> operation, string successMessage)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .Where(m => !string.IsNullOrWhiteSpace(m)));
            return RedirectToAction(nameof(MedicalInformation));
        }

        var ct = HttpContext.RequestAborted;
        try
        {
            var me = await GetAsync<PatientDto>("api/patients/me", ct)
                     ?? throw new HttpRequestException("No patient record.", null, HttpStatusCode.NotFound);

            await operation($"api/patients/{me.PatientId}", ct);
            TempData["Success"] = successMessage;
        }
        catch (Exception ex) when (ApiErrorMessages.IsApiFailure(ex))
        {
            TempData["Error"] = ApiErrorMessages.From(ex);
        }

        return RedirectToAction(nameof(MedicalInformation));
    }

    private async Task<PatientMedicalInformationViewModel> LoadMedicalInformationAsync(CancellationToken ct)
    {
        var me = await GetAsync<PatientDto>("api/patients/me", ct)
                 ?? throw new HttpRequestException("No patient record.", null, HttpStatusCode.NotFound);

        var basePath = $"api/patients/{me.PatientId}";

        // A patient without a medical profile yet is a normal state (API answers 404), not an error.
        MedicalProfileDto? profile = null;
        try
        {
            profile = await GetAsync<MedicalProfileDto>($"{basePath}/medical-profile", ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
        }

        var chronic = await GetAsync<List<PatientChronicDiseaseDto>>($"{basePath}/chronic-diseases", ct) ?? new();
        var allergies = await GetAsync<List<PatientAllergyDto>>($"{basePath}/allergies", ct) ?? new();
        var medications = await GetAsync<List<PatientMedicationDto>>($"{basePath}/medications", ct) ?? new();
        var contacts = await GetAsync<List<EmergencyContactDto>>($"{basePath}/emergency-contacts", ct) ?? new();

        return PatientMapper.ToMedicalInformation(me, profile, chronic, allergies, medications, contacts);
    }
}
