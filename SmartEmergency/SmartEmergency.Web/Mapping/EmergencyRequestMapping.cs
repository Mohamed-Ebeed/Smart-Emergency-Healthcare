using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Rendering;
using SmartEmergency.Application.Common.Seed;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Web.ViewModels.EmergencyRequest;

namespace SmartEmergency.Web.Mapping;

/// <summary>
/// Manual mapping between the API DTOs and the Emergency Request view models.
/// Keeping it here keeps the controllers small and the mapping reusable.
/// </summary>
public static class EmergencyRequestMapping
{
    public static CreateEmergencyRequestViewModel BuildCreateViewModel() => new()
    {
        EmergencyTypes = BuildEmergencyTypeOptions()
    };

    /// <summary>
    /// The API has no endpoint that returns the emergency types list, so the
    /// seeded reference data is used for the dropdown. This is reported as an
    /// API gap (see the pull request notes).
    /// </summary>
    public static List<SelectListItem> BuildEmergencyTypeOptions() =>
        ReferenceDataSeed.EmergencyTypes
            .OrderBy(t => t.Name)
            .Select(t => new SelectListItem(
                t.Name,
                t.EmergencyTypeId.ToString(CultureInfo.InvariantCulture)))
            .ToList();

    public static CreateEmergencyRequestDto ToCreateDto(
        this CreateEmergencyRequestViewModel model) => new()
    {
        // The API gets the patient from the JWT; this value is ignored.
        PatientId = 0,
        EmergencyTypeId = model.EmergencyTypeId,
        Description = Clean(model.Description),
        Latitude = model.LatitudeValue,
        Longitude = model.LongitudeValue,
        AddressText = Clean(model.AddressText)
    };

    public static EmergencyRequestListViewModel ToListViewModel(
        this IEnumerable<EmergencyRequestDto> requests) => new()
    {
        Requests = requests.Select(ToListItem).ToList()
    };

    public static EmergencyRequestListItemViewModel ToListItem(
        this EmergencyRequestDto request) => new()
    {
        EmergencyRequestId = request.EmergencyRequestId,
        EmergencyTypeName = request.EmergencyTypeName ?? "Emergency",
        Priority = request.Priority,
        PriorityText = PriorityText(request.Priority),
        PriorityBadgeClass = PriorityBadgeClass(request.Priority),
        CurrentStatus = request.CurrentStatus,
        StatusText = StatusText(request.CurrentStatus),
        StatusBadgeClass = StatusBadgeClass(request.CurrentStatus),
        CreatedAt = request.CreatedAt,
        AddressText = request.AddressText,
        CanCancel = CanPatientCancel(request.CurrentStatus)
    };

    public static EmergencyRequestDetailsViewModel ToDetailsViewModel(
        this EmergencyRequestDto request,
        IEnumerable<CaseStatusHistoryDto>? statusHistory = null,
        IEnumerable<HospitalAssignmentDto>? hospitalAssignments = null,
        IEnumerable<AmbulanceAssignmentDto>? ambulanceAssignments = null,
        string? loadWarning = null) => new()
    {
        EmergencyRequestId = request.EmergencyRequestId,
        PatientId = request.PatientId,
        EmergencyTypeName = request.EmergencyTypeName ?? "Emergency",
        Description = request.Description,
        AddressText = request.AddressText,
        Latitude = request.Latitude,
        Longitude = request.Longitude,
        MapUrl = BuildMapUrl(request.Latitude, request.Longitude),
        Priority = request.Priority,
        PriorityText = PriorityText(request.Priority),
        PriorityBadgeClass = PriorityBadgeClass(request.Priority),
        CurrentStatus = request.CurrentStatus,
        StatusText = StatusText(request.CurrentStatus),
        StatusBadgeClass = StatusBadgeClass(request.CurrentStatus),
        CreatedAt = request.CreatedAt,
        PickedUpAt = request.PickedUpAt,
        ArrivedAtHospitalAt = request.ArrivedAtHospitalAt,
        ClosedAt = request.ClosedAt,
        CanCancel = CanPatientCancel(request.CurrentStatus),
        StatusHistory = (statusHistory ?? Array.Empty<CaseStatusHistoryDto>())
            .Select(ToStatusHistory)
            .ToList(),
        HospitalAssignments = (hospitalAssignments ?? Array.Empty<HospitalAssignmentDto>())
            .Select(ToHospitalAssignment)
            .ToList(),
        AmbulanceAssignments = (ambulanceAssignments ?? Array.Empty<AmbulanceAssignmentDto>())
            .Select(ToAmbulanceAssignment)
            .ToList(),
        LoadWarning = loadWarning
    };

    public static EmergencyRequestStatusHistoryViewModel ToStatusHistory(
        CaseStatusHistoryDto history) => new()
    {
        Status = history.Status,
        StatusText = StatusText(history.Status),
        StatusBadgeClass = StatusBadgeClass(history.Status),
        ChangedByUserId = history.ChangedByUserId,
        Notes = history.Notes,
        ChangedAt = history.ChangedAt
    };

    public static EmergencyHospitalAssignmentViewModel ToHospitalAssignment(
        HospitalAssignmentDto assignment) => new()
    {
        AssignmentId = assignment.EmergencyHospitalAssignmentId,
        HospitalId = assignment.HospitalId,
        HospitalName = assignment.HospitalName,
        AssignmentStatus = assignment.AssignmentStatus,
        StatusText = AssignmentStatusText(assignment.AssignmentStatus),
        StatusBadgeClass = AssignmentStatusBadgeClass(assignment.AssignmentStatus),
        AssignedAt = assignment.AssignedAt,
        RespondedAt = assignment.RespondedAt,
        ResponseNotes = assignment.ResponseNotes
    };

    public static EmergencyAmbulanceAssignmentViewModel ToAmbulanceAssignment(
        AmbulanceAssignmentDto assignment) => new()
    {
        AssignmentId = assignment.AmbulanceAssignmentId,
        AmbulanceId = assignment.AmbulanceId,
        VehicleNumber = assignment.VehicleNumber,
        ParamedicName = assignment.ParamedicName,
        AssignmentStatus = assignment.AssignmentStatus,
        StatusText = AssignmentStatusText(assignment.AssignmentStatus),
        StatusBadgeClass = AssignmentStatusBadgeClass(assignment.AssignmentStatus),
        AssignedAt = assignment.AssignedAt,
        CompletedAt = assignment.CompletedAt
    };

    /// <summary>
    /// The API/service allows a patient to cancel before an ambulance is
    /// assigned (Submitted, Confirmed or SentToHospital).
    /// </summary>
    public static bool CanPatientCancel(RequestStatus status) =>
        status is RequestStatus.Submitted
            or RequestStatus.Confirmed
            or RequestStatus.SentToHospital;

    public static string StatusText(RequestStatus status) => Humanize(status);

    public static string PriorityText(Priority? priority) =>
        priority is null ? "Not set" : Humanize(priority.Value);

    public static string AssignmentStatusText(AssignmentStatus status) => Humanize(status);

    public static string StatusBadgeClass(RequestStatus status) => status switch
    {
        RequestStatus.Submitted => "bg-secondary",
        RequestStatus.Confirmed => "bg-info text-dark",
        RequestStatus.SentToHospital => "bg-info text-dark",
        RequestStatus.AmbulanceAssigned => "bg-primary",
        RequestStatus.OnTheWay => "bg-primary",
        RequestStatus.Arrived => "bg-warning text-dark",
        RequestStatus.PickedUp => "bg-warning text-dark",
        RequestStatus.GoingToHospital => "bg-warning text-dark",
        RequestStatus.AtHospital => "bg-success",
        RequestStatus.Completed => "bg-success",
        RequestStatus.Cancelled => "bg-danger",
        RequestStatus.Invalid => "bg-dark",
        _ => "bg-secondary"
    };

    public static string PriorityBadgeClass(Priority? priority) => priority switch
    {
        Priority.Critical => "bg-danger",
        Priority.High => "bg-warning text-dark",
        Priority.Medium => "bg-info text-dark",
        Priority.Low => "bg-secondary",
        _ => "bg-light text-dark"
    };

    public static string AssignmentStatusBadgeClass(AssignmentStatus status) => status switch
    {
        AssignmentStatus.Pending => "bg-warning text-dark",
        AssignmentStatus.Accepted => "bg-success",
        AssignmentStatus.Rejected => "bg-danger",
        AssignmentStatus.Cancelled => "bg-secondary",
        _ => "bg-secondary"
    };

    public static string? BuildMapUrl(decimal? latitude, decimal? longitude)
    {
        if (latitude is null || longitude is null)
            return null;

        return string.Format(
            CultureInfo.InvariantCulture,
            "https://www.openstreetmap.org/?mlat={0}&mlon={1}#map=16/{0}/{1}",
            latitude,
            longitude);
    }

    private static string Humanize<TEnum>(TEnum value) where TEnum : struct, Enum =>
        Regex.Replace(value.ToString(), "(\\B[A-Z])", " $1");

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
