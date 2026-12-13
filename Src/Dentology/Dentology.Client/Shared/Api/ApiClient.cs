using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Client.Shared.Auth;

namespace Dentology.Client.Shared.Api;

/// <summary>
/// Base for the feature API clients: adds the access token, reads JSON and turns error responses
/// (ProblemDetails) and network failures into <see cref="ApiError"/> instead of exceptions.
/// </summary>
public abstract class ApiClient(HttpClient http, ISessionService session)
{
    protected Task<ApiResult<T>> GetAsync<T>(string url, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Get, url, null, cancellationToken);

    protected Task<ApiResult<T>> PostAsync<T>(string url, object body, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Post, url, JsonContent.Create(body), cancellationToken);

    protected Task<ApiResult<T>> PutAsync<T>(string url, object body, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Put, url, JsonContent.Create(body), cancellationToken);

    /// <summary>DELETE that answers 204: the value is <c>true</c> on success.</summary>
    protected Task<ApiResult<bool>> DeleteAsync(string url, CancellationToken cancellationToken = default)
        => SendAsync<bool>(HttpMethod.Delete, url, null, cancellationToken);

    /// <summary>POST of one file as multipart/form-data (field <c>file</c>).</summary>
    protected Task<ApiResult<T>> PostFileAsync<T>(string url, byte[] content, string fileName, CancellationToken cancellationToken = default)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return SendAsync<T>(HttpMethod.Post, url, new MultipartFormDataContent { { file, "file", fileName } }, cancellationToken);
    }

    /// <summary>GET of a file (e.g. a PDF): the value is the response body.</summary>
    protected Task<ApiResult<byte[]>> GetBytesAsync(string url, CancellationToken cancellationToken = default)
        => SendAsync(HttpMethod.Get, url, null, async (response, ct) => await response.Content.ReadAsByteArrayAsync(ct), cancellationToken);

    private Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, HttpContent? content, CancellationToken cancellationToken)
        => SendAsync(method, url, content, (response, ct) => response.Content.ReadFromJsonAsync<T>(ct), cancellationToken);

    private async Task<ApiResult<T>> SendAsync<T>(
        HttpMethod method,
        string url,
        HttpContent? content,
        Func<HttpResponseMessage, CancellationToken, Task<T?>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url) { Content = content };
            var token = await session.GetAccessTokenAsync(cancellationToken);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent && typeof(T) == typeof(bool))
            {
                return ApiResult.Ok((T)(object)true);
            }

            if (response.IsSuccessStatusCode)
            {
                var value = await read(response, cancellationToken);
                return value is null ? ApiResult.Fail<T>(new ApiError(response.StatusCode, null, Empty)) : ApiResult.Ok(value);
            }

            return ApiResult.Fail<T>(await ReadErrorAsync(response, cancellationToken));
        }
        catch (HttpRequestException)
        {
            return ApiResult.Fail<T>(ApiError.Network);
        }
    }

    private static readonly IReadOnlyDictionary<string, JsonElement> Empty = new Dictionary<string, JsonElement>();

    private static async Task<ApiError> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new ApiError(response.StatusCode, null, Empty);
            }

            var extensions = document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
            var code = extensions.TryGetValue("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            return new ApiError(response.StatusCode, code, extensions);
        }
        catch (JsonException)
        {
            return new ApiError(response.StatusCode, null, Empty);
        }
    }
}
