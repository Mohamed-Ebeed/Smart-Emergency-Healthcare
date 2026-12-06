using Microsoft.AspNetCore.Mvc.Rendering;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.Patients.DTOs;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Web.ViewModels.Paramedic;

namespace SmartEmergency.Web.Mapping;

/// <summary>
/// Manual mapping between the API DTOs and the Paramedic view models.
/// The emergency status vocabulary is reused from <see cref="EmergencyRequestMapping"/>
/// so both areas show the same labels and badge colours.
/// </summary>
public static class ParamedicMapping
{
    /// <summary>
    /// Default interval for ambulance GPS updates while an assignment is active.
    /// Kept in one place so it can be changed after agreement with the API owner.
    /// </summary>
    public const int LocationUpdateIntervalSeconds = 15;

    public static ParamedicAssignmentViewModel ToAssignment(
        AmbulanceAssignmentDto assignment,
        EmergencyRequestDto? request) => new()
    {
        AssignmentId = assignment.AmbulanceAssignmentId,
        EmergencyRequestId = assignment.EmergencyRequestId,
        AmbulanceId = assignment.AmbulanceId,
        VehicleNumber = assignment.VehicleNumber,
        ParamedicName = assignment.ParamedicName,

        AssignmentStatus = assignment.AssignmentStatus,
        AssignmentStatusText =
            EmergencyRequestMapping.AssignmentStatusText(assignment.AssignmentStatus),
        AssignmentStatusBadgeClass =
            EmergencyRequestMapping.AssignmentStatusBadgeClass(assignment.AssignmentStatus),

        RequestStatus = request?.CurrentStatus,
        RequestStatusText = request is null
            ? "Unknown"
            : EmergencyRequestMapping.StatusText(request.CurrentStatus),
        RequestStatusBadgeClass = request is null
            ? "bg-secondary"
            : EmergencyRequestMapping.StatusBadgeClass(request.CurrentStatus),

        EmergencyTypeName = request?.EmergencyTypeName ?? "Emergency",
        Priority = request?.Priority,
        PriorityText = EmergencyRequestMapping.PriorityText(request?.Priority),
        PriorityBadgeClass = EmergencyRequestMapping.PriorityBadgeClass(request?.Priority),

        AddressText = request?.AddressText,
        RequestCreatedAt = request?.CreatedAt,
        AssignedAt = assignment.AssignedAt
    };

    public static bool IsActive(AmbulanceAssignmentDto assignment) =>
        assignment.CompletedAt is null &&
        assignment.AssignmentStatus == AssignmentStatus.Accepted;

    /// <summary>
    /// The exact status changes a paramedic is allowed to make, matching
    /// EmergencyRequestService.ChangeStatusAsync.
    /// </summary>
    public static IReadOnlyList<RequestStatus> AllowedNextStatuses(RequestStatus current) =>
        current switch
        {
            RequestStatus.AmbulanceAssigned => new[] { RequestStatus.OnTheWay },
            RequestStatus.OnTheWay => new[] { RequestStatus.Arrived },
            RequestStatus.Arrived => new[] { RequestStatus.PickedUp },
            RequestStatus.PickedUp => new[] { RequestStatus.GoingToHospital },
            RequestStatus.GoingToHospital => new[] { RequestStatus.AtHospital },
            RequestStatus.AtHospital => new[] { RequestStatus.Completed },
            _ => Array.Empty<RequestStatus>()
        };

    public static List<SelectListItem> BuildStatusOptions(
        RequestStatus current,
        RequestStatus? selected = null) =>
        AllowedNextStatuses(current)
            .Select(status => new SelectListItem(
                EmergencyRequestMapping.StatusText(status),
                status.ToString(),
                status == selected))
            .ToList();

    public static MedicalProfileViewModel ToProfile(MedicalProfileDto dto) => new()
    {
        BloodType = dto.BloodType,
        PrimaryConditions = dto.PrimaryConditions,
        CurrentNotes = dto.CurrentNotes,
        LastUpdatedAt = dto.LastUpdatedAt
    };

    public static MedicalConditionViewModel ToCondition(PatientChronicDiseaseDto dto) => new()
    {
        Name = dto.Name,
        Description = dto.Description,
        DiagnosedAt = dto.DiagnosedAt,
        Notes = dto.Notes
    };

    public static MedicalAllergyViewModel ToAllergy(PatientAllergyDto dto) => new()
    {
        Name = dto.Name,
        Description = dto.Description,
        Severity = dto.Severity,
        Reaction = dto.Reaction
    };

    public static MedicalMedicationViewModel ToMedication(PatientMedicationDto dto) => new()
    {
        Name = dto.Name,
        Description = dto.Description,
        Dosage = dto.Dosage,
        Frequency = dto.Frequency,
        StartDate = dto.StartDate,
        EndDate = dto.EndDate
    };

    public static ParamedicMedicalSummaryViewModel ToMedicalSummary(
        MedicalProfileDto? profile,
        int chronicDiseases,
        int allergies,
        int medications) => new()
    {
        HasProfile = profile is not null,
        BloodType = profile?.BloodType,
        PrimaryConditions = profile?.PrimaryConditions,
        ChronicDiseasesCount = chronicDiseases,
        AllergiesCount = allergies,
        MedicationsCount = medications
    };
}
