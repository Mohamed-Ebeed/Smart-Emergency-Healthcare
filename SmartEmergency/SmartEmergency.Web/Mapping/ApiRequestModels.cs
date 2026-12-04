using System.Text.Json.Serialization;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Web.Mapping;

/// <summary>
/// Body for POST api/emergency-requests/{requestId}/status.
/// The API declares the same model locally (with a string enum converter),
/// so the Web keeps its own copy to send the status exactly as Swagger does.
/// </summary>
public sealed class ChangeEmergencyStatusApiRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public RequestStatus NewStatus { get; set; }
}
