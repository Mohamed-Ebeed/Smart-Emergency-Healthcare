using SmartEmergency.Application.Patients.DTOs;
using SmartEmergency.Web.ViewModels.Patient;

namespace SmartEmergency.Web.Mapping;

/// <summary>Manual mapping between the existing API DTOs and the Patient ViewModels.</summary>
public static class PatientMapper
{
    // ===== API DTO -> ViewModel =====

    public static PatientProfileViewModel ToViewModel(PatientDto dto) => new()
    {
        PatientId = dto.PatientId,
        DateOfBirth = dto.DateOfBirth,
        Gender = dto.Gender,
        Address = dto.Address,
        CreatedAt = dto.CreatedAt
    };

    public static MedicalProfileViewModel ToViewModel(MedicalProfileDto dto) => new()
    {
        BloodType = dto.BloodType,
        PrimaryConditions = dto.PrimaryConditions,
        CurrentNotes = dto.CurrentNotes,
        LastUpdatedAt = dto.LastUpdatedAt
    };

    public static UpdateMedicalProfileDto ToUpdateDto(MedicalProfileViewModel vm) => new()
    {
        BloodType = string.IsNullOrWhiteSpace(vm.BloodType) ? null : vm.BloodType.Trim().ToUpperInvariant(),
        PrimaryConditions = vm.PrimaryConditions?.Trim(),
        CurrentNotes = vm.CurrentNotes?.Trim()
    };

    public static ChronicDiseaseViewModel ToViewModel(PatientChronicDiseaseDto dto) => new()
    {
        Id = dto.ChronicDiseaseId,
        Name = dto.Name,
        Description = dto.Description,
        DiagnosedAt = dto.DiagnosedAt,
        Notes = dto.Notes
    };

    public static AllergyViewModel ToViewModel(PatientAllergyDto dto) => new()
    {
        Id = dto.AllergyId,
        Name = dto.Name,
        Description = dto.Description,
        Severity = dto.Severity,
        Reaction = dto.Reaction
    };

    public static MedicationViewModel ToViewModel(PatientMedicationDto dto) => new()
    {
        Id = dto.MedicationId,
        Name = dto.Name,
        Description = dto.Description,
        Dosage = dto.Dosage,
        Frequency = dto.Frequency,
        StartDate = dto.StartDate,
        EndDate = dto.EndDate
    };

    public static EmergencyContactViewModel ToViewModel(EmergencyContactDto dto) => new()
    {
        Id = dto.EmergencyContactId,
        FullName = dto.FullName,
        Relationship = dto.Relationship,
        PhoneNumber = dto.PhoneNumber,
        IsPrimary = dto.IsPrimary
    };

    public static PatientMedicalInformationViewModel ToMedicalInformation(
        PatientDto patient,
        MedicalProfileDto? profile,
        IEnumerable<PatientChronicDiseaseDto> chronicDiseases,
        IEnumerable<PatientAllergyDto> allergies,
        IEnumerable<PatientMedicationDto> medications,
        IEnumerable<EmergencyContactDto> contacts) => new()
    {
        Patient = ToViewModel(patient),
        MedicalProfile = profile is null ? null : ToViewModel(profile),
        ChronicDiseases = chronicDiseases.Select(ToViewModel).ToList(),
        Allergies = allergies.Select(ToViewModel).ToList(),
        Medications = medications.Select(ToViewModel).ToList(),
        EmergencyContacts = contacts.OrderByDescending(c => c.IsPrimary).Select(ToViewModel).ToList()
    };

    // ===== ViewModel -> API request DTO =====

    public static UpdatePatientDto ToUpdateDto(PatientProfileViewModel vm) => new()
    {
        DateOfBirth = vm.DateOfBirth,
        Gender = vm.Gender,
        Address = vm.Address
    };

    public static AddPatientChronicDiseaseDto ToAddDto(ChronicDiseaseViewModel vm) => new()
    {
        Name = vm.Name.Trim(),
        Description = vm.Description,
        DiagnosedAt = vm.DiagnosedAt,
        Notes = vm.Notes
    };

    public static UpdatePatientChronicDiseaseDto ToUpdateDto(ChronicDiseaseViewModel vm) => new()
    {
        DiagnosedAt = vm.DiagnosedAt,
        Notes = vm.Notes
    };

    public static AddPatientAllergyDto ToAddDto(AllergyViewModel vm) => new()
    {
        Name = vm.Name.Trim(),
        Description = vm.Description,
        Severity = vm.Severity,
        Reaction = vm.Reaction
    };

    public static UpdatePatientAllergyDto ToUpdateDto(AllergyViewModel vm) => new()
    {
        Severity = vm.Severity,
        Reaction = vm.Reaction
    };

    public static AddPatientMedicationDto ToAddDto(MedicationViewModel vm) => new()
    {
        Name = vm.Name.Trim(),
        Description = vm.Description,
        Dosage = vm.Dosage,
        Frequency = vm.Frequency,
        StartDate = vm.StartDate,
        EndDate = vm.EndDate
    };

    public static UpdatePatientMedicationDto ToUpdateDto(MedicationViewModel vm) => new()
    {
        Dosage = vm.Dosage,
        Frequency = vm.Frequency,
        StartDate = vm.StartDate,
        EndDate = vm.EndDate
    };

    public static SaveEmergencyContactDto ToSaveDto(EmergencyContactViewModel vm) => new()
    {
        FullName = vm.FullName.Trim(),
        Relationship = vm.Relationship,
        PhoneNumber = vm.PhoneNumber,
        IsPrimary = vm.IsPrimary
    };

    public static SaveEmergencyContactDto ToSaveDto(EmergencyContactDto dto) => new()
    {
        FullName = dto.FullName,
        Relationship = dto.Relationship,
        PhoneNumber = dto.PhoneNumber,
        IsPrimary = dto.IsPrimary
    };
}
