using System.Net;
using System.Text;
using Dentology.Client.Features.Patients;
using Dentology.Client.Tests.Auth;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientsApiTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"items":[],"total":0,"page":1,"pageSize":20}""", Encoding.UTF8, "application/json"),
            });
        }
    }

    [Theory]
    [InlineData(null, null, false, "/api/patients?page=1&pageSize=20")]
    [InlineData(" vargas ", null, false, "/api/patients?page=1&pageSize=20&search=vargas")]
    [InlineData(null, PatientsApi.WithoutInsurance, false, "/api/patients?page=1&pageSize=20&withoutInsurance=true")]
    [InlineData(null, null, true, "/api/patients?page=1&pageSize=20&withMedicalAlerts=true")]
    public async Task Search_BuildsTheQueryString(string? search, string? insurance, bool withAlerts, string expected)
    {
        var handler = new RecordingHandler();
        var api = new PatientsApi(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") }, new FakeSessionService());

        await api.SearchAsync(new PatientQuery(search, insurance, 1, WithMedicalAlerts: withAlerts));

        Assert.Equal(expected, handler.Requests.Single().PathAndQuery);
    }
}
