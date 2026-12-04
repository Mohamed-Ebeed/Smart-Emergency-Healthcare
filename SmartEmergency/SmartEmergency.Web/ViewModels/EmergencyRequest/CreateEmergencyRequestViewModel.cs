using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SmartEmergency.Web.ViewModels.EmergencyRequest;

public class CreateEmergencyRequestViewModel : IValidatableObject
{
    [Range(1, int.MaxValue, ErrorMessage = "Please choose the emergency type.")]
    [Display(Name = "Emergency type")]
    public int EmergencyTypeId { get; set; }

    [StringLength(1000)]
    [Display(Name = "What happened?")]
    public string? Description { get; set; }

    [StringLength(500)]
    [Display(Name = "Address")]
    public string? AddressText { get; set; }

    /// <summary>
    /// Coordinates are kept as strings so the browser can fill them and the
    /// server can validate them before they are converted to decimals.
    /// </summary>
    public string? Latitude { get; set; }
    public string? Longitude { get; set; }

    public List<SelectListItem> EmergencyTypes { get; set; } = new();

    public decimal? LatitudeValue => ParseCoordinate(Latitude);
    public decimal? LongitudeValue => ParseCoordinate(Longitude);

    public bool HasDetectedLocation =>
        LatitudeValue.HasValue && LongitudeValue.HasValue;

    public string? MapUrl => HasDetectedLocation
        ? string.Format(
            CultureInfo.InvariantCulture,
            "https://www.openstreetmap.org/?mlat={0}&mlon={1}#map=16/{0}/{1}",
            LatitudeValue,
            LongitudeValue)
        : null;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasLat = !string.IsNullOrWhiteSpace(Latitude);
        var hasLng = !string.IsNullOrWhiteSpace(Longitude);

        // No coordinates at all: the patient must give a written address.
        if (!hasLat && !hasLng)
        {
            if (string.IsNullOrWhiteSpace(AddressText))
            {
                yield return new ValidationResult(
                    "Please allow location access or write your address so the ambulance can find you.",
                    new[] { nameof(AddressText) });
            }

            yield break;
        }

        // One coordinate without the other is never a valid location.
        if (hasLat != hasLng)
        {
            yield return new ValidationResult(
                "The detected location is incomplete. Please detect it again.",
                new[] { nameof(Latitude) });
            yield break;
        }

        if (LatitudeValue == null || LongitudeValue == null)
        {
            yield return new ValidationResult(
                "The detected location is invalid. Please detect it again.",
                new[] { nameof(Latitude) });
            yield break;
        }

        if (LatitudeValue < -90 || LatitudeValue > 90)
            yield return new ValidationResult(
                "Latitude must be between -90 and 90.",
                new[] { nameof(Latitude) });

        if (LongitudeValue < -180 || LongitudeValue > 180)
            yield return new ValidationResult(
                "Longitude must be between -180 and 180.",
                new[] { nameof(Longitude) });
    }

    private static decimal? ParseCoordinate(string? value)
    {
        if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
            return result;

        return null;
    }
}
