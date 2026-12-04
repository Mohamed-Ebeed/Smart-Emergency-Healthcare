namespace SmartEmergency.Web.ViewModels.Paramedic;

public class ParamedicMedicalInformationViewModel
{
    public long AssignmentId { get; set; }
    public long EmergencyRequestId { get; set; }
    public int PatientId { get; set; }

    public bool HasProfile { get; set; }
    public MedicalProfileViewModel? Profile { get; set; }

    public IReadOnlyList<MedicalConditionViewModel> ChronicDiseases { get; set; }
        = Array.Empty<MedicalConditionViewModel>();

    public IReadOnlyList<MedicalAllergyViewModel> Allergies { get; set; }
        = Array.Empty<MedicalAllergyViewModel>();

    public IReadOnlyList<MedicalMedicationViewModel> Medications { get; set; }
        = Array.Empty<MedicalMedicationViewModel>();

    /// <summary>
    /// Emergency contacts are only exposed by the API to Admin users,
    /// so the paramedic page shows a note instead of the phone numbers.
    /// </summary>
    public bool CanViewEmergencyContacts { get; set; }

    public string? ErrorMessage { get; set; }
}

public class ParamedicMedicalSummaryViewModel
{
    public bool HasProfile { get; set; }
    public string? BloodType { get; set; }
    public string? PrimaryConditions { get; set; }
    public int ChronicDiseasesCount { get; set; }
    public int AllergiesCount { get; set; }
    public int MedicationsCount { get; set; }
}

public class MedicalProfileViewModel
{
    public string? BloodType { get; set; }
    public string? PrimaryConditions { get; set; }
    public string? CurrentNotes { get; set; }
    public DateTime LastUpdatedAt { get; set; }
}

public class MedicalConditionViewModel
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly? DiagnosedAt { get; set; }
    public string? Notes { get; set; }
}

public class MedicalAllergyViewModel
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Severity { get; set; }
    public string? Reaction { get; set; }
}

public class MedicalMedicationViewModel
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Dosage { get; set; }
    public string? Frequency { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}
