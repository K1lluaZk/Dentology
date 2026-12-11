using System.Net;
using System.Text.Json;

namespace Dentology.Client.Shared.Api;

/// <summary>
/// An error answered by the API (ProblemDetails), or a network failure (<see cref="Status"/> null).
/// <see cref="Code"/> is the API's machine-readable code; components map it to Spanish text.
/// </summary>
public sealed record ApiError(HttpStatusCode? Status, string? Code, IReadOnlyDictionary<string, JsonElement> Extensions)
{
    public static readonly ApiError Network = new(null, null, new Dictionary<string, JsonElement>());

    public bool IsNetwork => Status is null;

    public string? GetString(string key)
        => Extensions.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>A value or an <see cref="ApiError"/>.</summary>
public sealed record ApiResult<T>(T? Value, ApiError? Error)
{
    public bool Succeeded => Error is null;
}

public static class ApiResult
{
    public static ApiResult<T> Ok<T>(T value) => new(value, null);

    public static ApiResult<T> Fail<T>(ApiError error) => new(default, error);
}
