using System.Net;
using System.Text.Json;

namespace SmartEmergency.Web.Services.Api;

/// <summary>
/// Thin error-handling layer on top of the shared <see cref="ApiClient"/>.
/// It does not change the shared client; it only turns HTTP failures into
/// messages that an MVC page can display.
/// </summary>
public static class ApiClientExtensions
{
    public static async Task<ApiCallResult<T>> TryGetAsync<T>(
        this ApiClient api,
        string endpoint,
        CancellationToken cancellationToken = default)
        where T : class
    {
        try
        {
            var data = await api.GetAsync<T>(endpoint, cancellationToken);
            return ApiCallResult<T>.Ok(data);
        }
        catch (HttpRequestException ex)
        {
            return ApiCallResult<T>.Fail(Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return ApiCallResult<T>.Fail(
                "The server returned a response that could not be read.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiCallResult<T>.Fail(
                "The request to the server timed out. Please try again.");
        }
    }

    public static async Task<ApiCallResult<TResponse>> TryPostAsync<TRequest, TResponse>(
        this ApiClient api,
        string endpoint,
        TRequest body,
        CancellationToken cancellationToken = default)
        where TResponse : class
    {
        try
        {
            var data = await api.PostAsync<TRequest, TResponse>(
                endpoint,
                body,
                cancellationToken);

            return ApiCallResult<TResponse>.Ok(data);
        }
        catch (HttpRequestException ex)
        {
            return ApiCallResult<TResponse>.Fail(Describe(ex), (int?)ex.StatusCode);
        }
        catch (JsonException)
        {
            return ApiCallResult<TResponse>.Fail(
                "The server returned a response that could not be read.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiCallResult<TResponse>.Fail(
                "The request to the server timed out. Please try again.");
        }
    }

    /// <summary>
    /// POST for endpoints that answer with 204 No Content
    /// (for example "cancel emergency request").
    /// </summary>
    public static async Task<ApiCallResult> TryPostNoContentAsync<TRequest>(
        this ApiClient api,
        string endpoint,
        TRequest body,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await api.PostAsync<TRequest, object>(endpoint, body, cancellationToken);
            return ApiCallResult.Ok();
        }
        catch (JsonException)
        {
            // ApiClient always tries to read a JSON body. A 204 response has
            // no body, so the successful call ends up here.
            return ApiCallResult.Ok();
        }
        catch (HttpRequestException ex)
        {
            return ApiCallResult.Fail(Describe(ex), (int?)ex.StatusCode);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiCallResult.Fail(
                "The request to the server timed out. Please try again.");
        }
    }

    /// <summary>
    /// PUT for endpoints that answer with 204 No Content
    /// (for example "update ambulance location").
    /// </summary>
    public static async Task<ApiCallResult> TryPutNoContentAsync<TRequest>(
        this ApiClient api,
        string endpoint,
        TRequest body,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await api.PutAsync<TRequest, object>(endpoint, body, cancellationToken);
            return ApiCallResult.Ok();
        }
        catch (JsonException)
        {
            return ApiCallResult.Ok();
        }
        catch (HttpRequestException ex)
        {
            return ApiCallResult.Fail(Describe(ex), (int?)ex.StatusCode);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiCallResult.Fail(
                "The request to the server timed out. Please try again.");
        }
    }

    private static string Describe(HttpRequestException exception)
    {
        return exception.StatusCode switch
        {
            HttpStatusCode.BadRequest =>
                "The request was rejected. Please check the entered data and try again.",
            HttpStatusCode.Unauthorized =>
                "Your session is not authenticated. Please sign in again.",
            HttpStatusCode.Forbidden =>
                "You are not allowed to perform this operation.",
            HttpStatusCode.NotFound =>
                "The requested item was not found.",
            HttpStatusCode.Conflict =>
                "This operation conflicts with the current state. Refresh the page and try again.",
            HttpStatusCode.InternalServerError =>
                "A server error occurred. Please try again later.",
            _ => "The server could not complete the request. Please try again."
        };
    }
}
