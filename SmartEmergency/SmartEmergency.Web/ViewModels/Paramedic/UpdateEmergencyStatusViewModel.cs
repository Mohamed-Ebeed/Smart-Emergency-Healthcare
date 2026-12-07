using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.ViewModels.Paramedic;

public class UpdateEmergencyStatusViewModel
{
    [Range(typeof(long), "1", "9223372036854775807")]
    public long AssignmentId { get; set; }

    [Range(typeof(long), "1", "9223372036854775807")]
    public long EmergencyRequestId { get; set; }

    public RequestStatus CurrentStatus { get; set; }

    [Required(ErrorMessage = "Please choose the next status.")]
    public RequestStatus? NewStatus { get; set; }

    public List<SelectListItem> AllowedStatuses { get; set; } = new();
}

public class UpdateAmbulanceLocationViewModel
{
    [Range(typeof(long), "1", "9223372036854775807")]
    public long AssignmentId { get; set; }

    [Range(typeof(decimal), "-90", "90", ErrorMessage = "Latitude must be between -90 and 90.")]
    public decimal Latitude { get; set; }

    [Range(typeof(decimal), "-180", "180", ErrorMessage = "Longitude must be between -180 and 180.")]
    public decimal Longitude { get; set; }
}
