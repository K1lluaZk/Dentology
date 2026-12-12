using System.Net;
using System.Text;
using Dentology.Client.Shared.Api;
using Dentology.Client.Tests.Auth;

namespace Dentology.Client.Tests.Shared.Api;

public class ApiClientTests
{
    private sealed record Item(string Name);

    private sealed class TestClient(HttpClient http) : ApiClient(http, new FakeSessionService())
    {
        public Task<ApiResult<Item>> Load() => GetAsync<Item>("api/items/1");

        public Task<ApiResult<byte[]>> Download() => GetBytesAsync("api/items/1/file");
    }

    private sealed class StubHandler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(answer());
    }

    private static TestClient Client(Func<HttpResponseMessage> answer)
        => new(new HttpClient(new StubHandler(answer)) { BaseAddress = new Uri("http://localhost/") });

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Success_ReturnsTheValue()
    {
        var result = await Client(() => Json(HttpStatusCode.OK, """{"name":"uno"}""")).Load();

        Assert.True(result.Succeeded);
        Assert.Equal("uno", result.Value!.Name);
    }

    [Fact]
    public async Task ProblemDetails_GivesCodeAndExtensions()
    {
        var result = await Client(() => Json(HttpStatusCode.Conflict,
            """{"status":409,"code":"national_id_taken","existingRecordNumber":"HC-0001"}""")).Load();

        Assert.False(result.Succeeded);
        Assert.Equal(HttpStatusCode.Conflict, result.Error!.Status);
        Assert.Equal("national_id_taken", result.Error.Code);
        Assert.Equal("HC-0001", result.Error.GetString("existingRecordNumber"));
        Assert.Null(result.Error.GetString("missing"));
    }

    [Fact]
    public async Task AFile_ReturnsItsBytes()
    {
        var result = await Client(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0x25, 0x50, 0x44, 0x46]) }).Download();

        Assert.Equal("%PDF"u8.ToArray(), result.Value);
    }

    [Fact]
    public async Task AFileError_ReadsTheProblemDetails()
    {
        var result = await Client(() => Json(HttpStatusCode.NotFound, """{"status":404,"code":"not_found"}""")).Download();

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (result.Error!.Status, result.Error.Code));
    }

    [Fact]
    public async Task ErrorWithoutJson_KeepsTheStatus()
    {
        var result = await Client(() => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>") }).Load();

        Assert.Equal(HttpStatusCode.BadGateway, result.Error!.Status);
        Assert.Null(result.Error.Code);
    }

    [Fact]
    public async Task NetworkFailure_IsANetworkError()
    {
        var result = await Client(() => throw new HttpRequestException("down")).Load();

        Assert.True(result.Error!.IsNetwork);
    }
}
