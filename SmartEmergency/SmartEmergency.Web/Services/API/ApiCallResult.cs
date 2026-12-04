namespace SmartEmergency.Web.Services.Api;

/// <summary>
/// Result of a call made through <see cref="ApiClient"/>.
/// Keeps controllers free from HTTP/JSON exception handling.
/// </summary>
public sealed class ApiCallResult<T> where T : class
{
    public bool Success { get; private init; }
    public T? Data { get; private init; }
    public string? Error { get; private init; }
    public int? StatusCode { get; private init; }

    public static ApiCallResult<T> Ok(T? data) =>
        new() { Success = true, Data = data };

    public static ApiCallResult<T> Fail(string error, int? statusCode = null) =>
        new() { Success = false, Error = error, StatusCode = statusCode };
}

/// <summary>
/// Result for API operations that return 204 No Content.
/// </summary>
public sealed class ApiCallResult
{
    public bool Success { get; private init; }
    public string? Error { get; private init; }
    public int? StatusCode { get; private init; }

    public static ApiCallResult Ok() =>
        new() { Success = true };

    public static ApiCallResult Fail(string error, int? statusCode = null) =>
        new() { Success = false, Error = error, StatusCode = statusCode };
}
