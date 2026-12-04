using Microsoft.AspNetCore.Mvc.Rendering;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Web.ViewModels.EmergencyRequest;

namespace SmartEmergency.Web.ViewModels.Paramedic;

public class ParamedicAssignmentDetailsViewModel
{
    public ParamedicAssignmentViewModel Assignment { get; set; } = new();

    public EmergencyRequestDetailsViewModel Request { get; set; } = new();

    public ParamedicMedicalSummaryViewModel MedicalSummary { get; set; } = new();

    public UpdateEmergencyStatusViewModel UpdateStatus { get; set; } = new();

    public bool CanUpdateStatus { get; set; }
    public bool CanTrackLocation { get; set; }

    public int LocationUpdateIntervalSeconds { get; set; }
}
