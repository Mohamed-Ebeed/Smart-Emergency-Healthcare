using System.Net;
using System.Text.Json;

namespace SmartEmergency.Web.Helpers;

/// <summary>
/// Turns failures coming from the existing ApiClient into user-friendly messages.
/// ApiClient calls EnsureSuccessStatusCode, so only the HTTP status code is available
/// (not the ProblemDetails body) - see the note for Mohamed in the PR description.
/// </summary>
public static class ApiErrorMessages
{
    public static bool IsApiFailure(Exception ex) => ex is HttpRequestException or JsonException;

    public static HttpStatusCode? StatusOf(Exception ex) => (ex as HttpRequestException)?.StatusCode;

    public static string From(Exception ex) => StatusOf(ex) switch
    {
        HttpStatusCode.Unauthorized => "You are not signed in or your session has expired.",
        HttpStatusCode.Forbidden => "You do not have permission to perform this action.",
        HttpStatusCode.NotFound => "The requested data was not found.",
        HttpStatusCode.BadRequest => "The data was rejected by the server. Please check the fields and try again.",
        HttpStatusCode.Conflict => "This action conflicts with the current state of the data (already exists or already answered).",
        null when ex is JsonException => "The server returned an unexpected response.",
        null => "The server could not be reached. Please try again.",
        _ => "Something went wrong while contacting the server. Please try again."
    };
}
