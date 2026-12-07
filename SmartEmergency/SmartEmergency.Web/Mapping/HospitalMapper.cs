using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Web.ViewModels.Hospital;

namespace SmartEmergency.Web.Mapping;

/// <summary>Manual mapping between the existing API DTOs and the Hospital ViewModels.</summary>
public static class HospitalMapper
{
    // ===== API DTO -> ViewModel =====

    public static HospitalAssignmentViewModel ToViewModel(HospitalAssignmentDto dto) => new()
    {
        AssignmentId = dto.EmergencyHospitalAssignmentId,
        RequestId = dto.EmergencyRequestId,
        HospitalId = dto.HospitalId,
        HospitalName = dto.HospitalName,
        Status = dto.AssignmentStatus,
        AssignedAt = dto.AssignedAt,
        RespondedAt = dto.RespondedAt,
        ResponseNotes = dto.ResponseNotes
    };

    public static AmbulanceAssignmentViewModel ToViewModel(AmbulanceAssignmentDto dto) => new()
    {
        AssignmentId = dto.AmbulanceAssignmentId,
        AmbulanceId = dto.AmbulanceId,
        VehicleNumber = dto.VehicleNumber,
        ParamedicId = dto.ParamedicId,
        ParamedicName = dto.ParamedicName,
        Status = dto.AssignmentStatus,
        AssignedAt = dto.AssignedAt,
        CompletedAt = dto.CompletedAt
    };

    public static AmbulanceViewModel ToViewModel(AmbulanceDto dto) => new()
    {
        AmbulanceId = dto.AmbulanceId,
        VehicleNumber = dto.VehicleNumber,
        Status = dto.AmbulanceStatus
    };

    public static HospitalDashboardViewModel ToDashboard(
        IEnumerable<HospitalDto> hospitals,
        int? selectedHospitalId,
        IEnumerable<AmbulanceDto>? ambulances) => new()
    {
        Hospitals = hospitals.Select(h => new HospitalOptionViewModel { HospitalId = h.HospitalId, Name = h.Name }).ToList(),
        SelectedHospitalId = selectedHospitalId,
        Ambulances = ambulances?.Select(ToViewModel).ToList() ?? new List<AmbulanceViewModel>(),
        IncomingListAvailable = false
    };

    public static HospitalAssignmentDetailsViewModel ToDetails(
        EmergencyRequestDto request,
        IEnumerable<HospitalAssignmentDto> assignments,
        IEnumerable<AmbulanceAssignmentDto> ambulanceAssignments) => new()
    {
        RequestId = request.EmergencyRequestId,
        EmergencyType = request.EmergencyTypeName,
        Description = request.Description,
        AddressText = request.AddressText,
        Latitude = request.Latitude,
        Longitude = request.Longitude,
        Priority = request.Priority?.ToString(),
        RequestStatus = request.CurrentStatus.ToString(),
        CreatedAt = request.CreatedAt,
        Assignments = assignments.Select(ToViewModel).OrderByDescending(a => a.AssignedAt).ToList(),
        AmbulanceAssignments = ambulanceAssignments.Select(ToViewModel).OrderByDescending(a => a.AssignedAt).ToList()
    };

    public static AssignAmbulanceViewModel ToAssignAmbulance(
        long requestId,
        HospitalAssignmentDto acceptedAssignment,
        IEnumerable<AmbulanceDto> availableAmbulances,
        IEnumerable<ParamedicProfileDto> availableParamedics) => new()
    {
        RequestId = requestId,
        HospitalId = acceptedAssignment.HospitalId,
        HospitalName = acceptedAssignment.HospitalName,
        AvailableAmbulances = availableAmbulances
            .Select(a => new AmbulanceOptionViewModel { AmbulanceId = a.AmbulanceId, VehicleNumber = a.VehicleNumber })
            .ToList(),
        AvailableParamedics = availableParamedics
            .Select(p => new ParamedicOptionViewModel
            {
                ParamedicId = p.ParamedicId,
                FullName = p.FullName,
                PhoneNumber = p.PhoneNumber
            })
            .ToList()
    };

    // ===== ViewModel -> API request DTO =====

    public static HospitalResponseDto ToDto(RespondToAssignmentViewModel vm) => new()
    {
        Accept = vm.Accept,
        Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim()
    };

    public static AssignAmbulanceDto ToDto(AssignAmbulanceViewModel vm) => new()
    {
        AmbulanceId = vm.AmbulanceId,
        ParamedicId = vm.ParamedicId
    };
}
