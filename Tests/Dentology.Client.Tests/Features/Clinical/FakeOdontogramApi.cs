using System.Net;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>An in-memory odontogram: saved versions are kept in order, like the API keeps them.</summary>
public sealed class FakeOdontogramApi : IOdontogramApi
{
    public static readonly Guid PatientId = Guid.Parse("7a1d3f00-0000-4000-8000-000000000001");

    public List<OdontogramDto> Versions { get; } = [];

    public List<SaveOdontogramRequest> Saved { get; } = [];

    public ApiError? SaveError { get; set; }

    public List<int> PdfRequests { get; } = [];

    /// <summary>Saves a version as if it had been recorded at the given UTC time.</summary>
    public OdontogramDto Seed(DateTime recordedAtUtc, string dentition, params ToothMarkDto[] marks)
    {
        var number = Versions.Count + 1;
        var version = new OdontogramDto(PatientId, number, number, recordedAtUtc, "Carlos Méndez", dentition, null, $"Versión {number}", marks);
        Versions.Add(version);
        return version;
    }

    public Task<ApiResult<OdontogramDto>> GetAsync(Guid patientId, int? version = null, CancellationToken cancellationToken = default)
    {
        var latest = Versions.Count;
        var number = version ?? latest;
        if (number == 0)
        {
            return Task.FromResult(ApiResult.Ok(new OdontogramDto(patientId, 0, latest, null, null, Dentitions.Permanent, null, null, [])));
        }

        return Task.FromResult(number > latest
            ? ApiResult.Fail<OdontogramDto>(FakeClinicalApi.Problem(HttpStatusCode.NotFound, "not_found"))
            : ApiResult.Ok(Versions[number - 1] with { LatestVersion = latest }));
    }

    public Task<ApiResult<List<OdontogramVersionDto>>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Versions
            .Select(v => new OdontogramVersionDto(
                v.Version, v.RecordedAt!.Value, v.RecordedBy, v.Note,
                v.Marks.Count(m => m.Status == MarkStatuses.Finding), v.Marks.Count(m => m.Status == MarkStatuses.Done)))
            .Reverse()
            .ToList()));

    public Task<ApiResult<OdontogramDto>> SaveAsync(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken = default)
    {
        if (SaveError is { } error)
        {
            return Task.FromResult(ApiResult.Fail<OdontogramDto>(error));
        }

        Saved.Add(request);
        var marks = request.Marks.Select(m => new ToothMarkDto(m.Tooth, m.Surfaces, m.Condition, m.Status, m.Note)).ToArray();
        var number = Versions.Count + 1;
        var version = new OdontogramDto(patientId, number, number, new DateTime(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc), "Carlos Méndez", request.Dentition, request.AppointmentId, request.Note, marks);
        Versions.Add(version);
        return Task.FromResult(ApiResult.Ok(version));
    }

    public Task<ApiResult<byte[]>> GetPdfAsync(Guid patientId, int version, CancellationToken cancellationToken = default)
    {
        PdfRequests.Add(version);
        return Task.FromResult(ApiResult.Ok(new byte[] { 0x25, 0x50, 0x44, 0x46 }));
    }
}
