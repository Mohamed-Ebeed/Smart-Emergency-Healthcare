using System.ComponentModel.DataAnnotations;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Patient;

public class PatientProfileViewModel : IValidatableObject
{
    public int PatientId { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Gender? Gender { get; set; }

    [StringLength(300)]
    public string? Address { get; set; }

    public DateTime CreatedAt { get; set; }
    public string? LoadError { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (DateOfBirth is { } dob && dob > DateOnly.FromDateTime(DateTime.UtcNow))
            yield return new ValidationResult("Date of birth cannot be in the future.", new[] { nameof(DateOfBirth) });
    }
}

/// <summary>Patient-entered, self-reported information; not a clinician-confirmed diagnosis.</summary>
public class MedicalProfileViewModel
{
    [StringLength(3)]
    [RegularExpression(@"^(A|B|AB|O)[+-]$", ErrorMessage = "Choose a valid blood type or leave it blank.")]
    public string? BloodType { get; set; }

    [StringLength(500)]
    public string? PrimaryConditions { get; set; }

    [StringLength(1000)]
    public string? CurrentNotes { get; set; }

    public DateTime LastUpdatedAt { get; set; }
}

public class ChronicDiseaseViewModel : IValidatableObject
{
    public int Id { get; set; }

    [Required, StringLength(150, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    public DateOnly? DiagnosedAt { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (DiagnosedAt is { } d && d > DateOnly.FromDateTime(DateTime.UtcNow))
            yield return new ValidationResult("Diagnosis date cannot be in the future.", new[] { nameof(DiagnosedAt) });
    }
}

public class AllergyViewModel
{
    public int Id { get; set; }

    [Required, StringLength(150, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(50)]
    public string? Severity { get; set; }

    [StringLength(300)]
    public string? Reaction { get; set; }
}

public class MedicationViewModel : IValidatableObject
{
    public int Id { get; set; }

    [Required, StringLength(150, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(100)]
    public string? Dosage { get; set; }

    [StringLength(100)]
    public string? Frequency { get; set; }

    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (StartDate is { } s && EndDate is { } e && e < s)
            yield return new ValidationResult("End date cannot be before start date.", new[] { nameof(EndDate) });
    }
}

public class EmergencyContactViewModel
{
    public int Id { get; set; }

    [Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(50)]
    public string? Relationship { get; set; }

    [Required]
    [RegularExpression(@"^\+?[0-9]{8,15}$", ErrorMessage = "Phone number must be 8-15 digits, optionally starting with +.")]
    public string PhoneNumber { get; set; } = string.Empty;

    public bool IsPrimary { get; set; }
}

public class PatientMedicalInformationViewModel
{
    public PatientProfileViewModel Patient { get; set; } = new();
    public MedicalProfileViewModel? MedicalProfile { get; set; }
    public List<ChronicDiseaseViewModel> ChronicDiseases { get; set; } = new();
    public List<AllergyViewModel> Allergies { get; set; } = new();
    public List<MedicationViewModel> Medications { get; set; } = new();
    public List<EmergencyContactViewModel> EmergencyContacts { get; set; } = new();
    public string? LoadError { get; set; }
}
