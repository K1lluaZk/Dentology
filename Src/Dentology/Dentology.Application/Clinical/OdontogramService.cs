using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Odontogram;
using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Pdf;

namespace Dentology.Application.Clinical;

public interface IOdontogramService
{
    /// <summary>The newest version, or <paramref name="version"/> when given (0 = the empty chart).</summary>
    Task<OdontogramDto> GetAsync(Guid patientId, int? version, CancellationToken cancellationToken = default);

    /// <summary>Every saved version, newest first.</summary>
    Task<IReadOnlyList<OdontogramVersionDto>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>Saves the whole chart as the next version; an unchanged chart returns the current one.</summary>
    Task<OdontogramDto> SaveAsync(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken = default);

    /// <summary>The chart of a version (the newest when null) as a PDF, with its file name.</summary>
    Task<(byte[] Pdf, string FileName)> PdfAsync(Guid patientId, int? version, CancellationToken cancellationToken = default);
}

/// <summary>The patient's odontogram (work plan §10): versioned, never overwritten.</summary>
public sealed class OdontogramService(
    IOdontogramRepository odontograms,
    IPatientRepository patients,
    ISchedulingRepository scheduling,
    IClinicRepository clinics,
    IRepository<Branch> branches,
    IUserRepository users,
    IOdontogramRenderer renderer,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IOdontogramService
{
    public async Task<OdontogramDto> GetAsync(Guid patientId, int? version, CancellationToken cancellationToken = default)
    {
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var current = await odontograms.GetCurrentAsync(patientId, cancellationToken).ConfigureAwait(false);
        var wanted = await VersionAsync(patientId, version, current, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(patientId, wanted, current?.Number ?? 0, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OdontogramVersionDto>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var versions = await odontograms.GetVersionsAsync(patientId, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(versions.Select(v => v.CreatedBy), cancellationToken).ConfigureAwait(false);
        return
        [
            .. versions.Select(v => new OdontogramVersionDto(
                v.Number,
                DateTime.SpecifyKind(v.RecordedAt, DateTimeKind.Utc),
                Name(names, v.CreatedBy),
                v.Note,
                v.Marks.Count(m => m.Status == MarkStatus.Finding),
                v.Marks.Count(m => m.Status == MarkStatus.Done))),
        ];
    }

    public async Task<OdontogramDto> SaveAsync(Guid patientId, SaveOdontogramRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var current = await odontograms.GetCurrentAsync(patientId, cancellationToken).ConfigureAwait(false);
        if ((current?.Number ?? 0) != request.BaseVersion)
        {
            throw new ConflictException(
                OdontogramErrorCodes.Outdated,
                $"The odontogram is at version {current?.Number ?? 0}; the screen loaded version {request.BaseVersion}.");
        }

        if (!Dentitions.All.Contains(request.Dentition) || !Enum.TryParse<Dentition>(request.Dentition, out var dentition))
        {
            throw new BusinessRuleException(OdontogramErrorCodes.InvalidDentition, $"'{request.Dentition}' is not a dentition.");
        }

        if (request.AppointmentId is { } appointmentId
            && (await scheduling.GetAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false))?.PatientId != patientId)
        {
            throw new BusinessRuleException(OdontogramErrorCodes.InvalidAppointment, "The appointment is not this patient's.");
        }

        var marks = Marks(request.Marks);
        var next = OdontogramVersion.Next(
            patientId,
            current,
            dentition,
            marks,
            request.AppointmentId,
            request.Note,
            timeProvider.GetUtcNow().UtcDateTime);
        if (next is null)
        {
            return await ToDtoAsync(patientId, current, current!.Number, cancellationToken).ConfigureAwait(false);
        }

        await odontograms.AddAsync(next, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(patientId, next, next.Number, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(byte[] Pdf, string FileName)> PdfAsync(Guid patientId, int? version, CancellationToken cancellationToken = default)
    {
        var patient = await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var current = await odontograms.GetCurrentAsync(patientId, cancellationToken).ConfigureAwait(false);
        var wanted = await VersionAsync(patientId, version, current, cancellationToken).ConfigureAwait(false);
        var dto = await ToDtoAsync(patientId, wanted, current?.Number ?? 0, cancellationToken).ConfigureAwait(false);
        var clinic = await clinics.GetByIdAsync(patient.ClinicId, cancellationToken).ConfigureAwait(false);
        var clock = await ClockAsync(wanted, cancellationToken).ConfigureAwait(false);
        var shapes = OdontogramDrawing.Draw(dto.Dentition, dto.Marks);
        var pdf = renderer.Render(new OdontogramPdfModel(
            clinic?.Name ?? string.Empty,
            patient.FullName,
            Patient.FormatRecordNumber(patient.RecordNumber),
            dto.Version,
            wanted is null ? null : clock.ToLocal(wanted.RecordedAt),
            dto.RecordedBy,
            dto.Dentition,
            dto.Note,
            OdontogramSvg.Write(shapes, OdontogramDrawing.Width, OdontogramDrawing.Height(dto.Dentition)),
            [.. dto.Marks.Select(m => new OdontogramPdfLine(m.Tooth, m.Surfaces, m.Condition, m.Status, m.Note))],
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime)));
        return (pdf, $"odontograma-{Patient.FormatRecordNumber(patient.RecordNumber)}-v{dto.Version}.pdf");
    }

    /// <summary>Request marks as domain marks; each problem has its own error code.</summary>
    private static List<ToothMark> Marks(List<ToothMarkRequest> requests)
    {
        if (requests.Count > OdontogramVersion.MaxMarks)
        {
            throw new BusinessRuleException(OdontogramErrorCodes.DuplicateMark, $"A chart has at most {OdontogramVersion.MaxMarks} marks.");
        }

        var marks = new List<ToothMark>(requests.Count);
        foreach (var request in requests)
        {
            if (!Tooth.IsValidFdi(request.Tooth))
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidTooth, $"{request.Tooth} is not an FDI tooth number.");
            }

            if (!ToothConditionNames.All.Contains(request.Condition) || !Enum.TryParse<ToothCondition>(request.Condition, out var condition))
            {
                throw new BusinessRuleException(OdontogramErrorCodes.InvalidCondition, $"'{request.Condition}' is not a condition.");
            }

            if (!MarkStatuses.All.Contains(request.Status) || !Enum.TryParse<MarkStatus>(request.Status, out var status))
            {
                throw new BusinessRuleException(OdontogramErrorCodes.InvalidStatus, $"'{request.Status}' is not a mark status.");
            }

            marks.Add(new ToothMark(request.Tooth, Surfaces(request, condition), condition, status, request.Note));
        }

        var repeated = marks.GroupBy(m => (m.Tooth, m.Condition, m.Status)).FirstOrDefault(g => g.Count() > 1);
        if (repeated is not null)
        {
            throw new BusinessRuleException(OdontogramErrorCodes.DuplicateMark, $"Tooth {repeated.Key.Tooth} has {repeated.Key.Condition} twice.");
        }

        var missing = marks.GroupBy(m => m.Tooth).FirstOrDefault(g => g.Count() > 1 && g.Any(m => m.Condition == ToothCondition.Missing));
        if (missing is not null)
        {
            throw new BusinessRuleException(OdontogramErrorCodes.MissingToothMarked, $"Tooth {missing.Key} is missing: it has no other marks.");
        }

        return marks;
    }

    private static ToothSurfaces Surfaces(ToothMarkRequest request, ToothCondition condition)
    {
        var rule = ToothConditions.RuleFor(condition);
        if (string.IsNullOrWhiteSpace(request.Surfaces))
        {
            return rule == SurfaceRule.Surfaces
                ? throw new BusinessRuleException(ClinicalErrorCodes.SurfacesRequired, $"{condition} on {request.Tooth} needs its surfaces.")
                : ToothSurfaces.None;
        }

        if (rule == SurfaceRule.WholeTooth)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"{condition} is marked on the whole tooth.");
        }

        return ToothSurfaceCodes.TryParse(request.Surfaces, out var surfaces)
            ? surfaces
            : throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"'{request.Surfaces}' are not surfaces (M, O, D, V, L).");
    }

    private async Task<OdontogramVersion?> VersionAsync(Guid patientId, int? version, OdontogramVersion? current, CancellationToken cancellationToken)
    {
        if (version is null || version == current?.Number)
        {
            return current;
        }

        if (version == 0)
        {
            return null;
        }

        return await odontograms.GetVersionAsync(patientId, version.Value, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException($"{nameof(OdontogramVersion)} {version} of patient", patientId);
    }

    private async Task<OdontogramDto> ToDtoAsync(Guid patientId, OdontogramVersion? version, int latest, CancellationToken cancellationToken)
    {
        if (version is null)
        {
            return new OdontogramDto(patientId, 0, latest, null, null, Dentitions.Permanent, null, null, []);
        }

        var names = await NamesAsync([version.CreatedBy], cancellationToken).ConfigureAwait(false);
        return new OdontogramDto(
            patientId,
            version.Number,
            latest,
            DateTime.SpecifyKind(version.RecordedAt, DateTimeKind.Utc),
            Name(names, version.CreatedBy),
            version.Dentition.ToString(),
            version.AppointmentId,
            version.Note,
            [.. version.Marks.Select(m => new ToothMarkDto(
                m.Tooth,
                ToothSurfaceCodes.FormatOrNull(m.Surfaces),
                m.Condition.ToString(),
                m.Status.ToString(),
                m.Note))]);
    }

    /// <summary>The branch of the visit it was charted in, else the clinic's first branch.</summary>
    private async Task<BranchClock> ClockAsync(OdontogramVersion? version, CancellationToken cancellationToken)
    {
        var appointment = version?.AppointmentId is { } id
            ? await scheduling.GetAppointmentAsync(id, cancellationToken).ConfigureAwait(false)
            : null;
        var all = await branches.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var branch = all.FirstOrDefault(b => b.Id == appointment?.BranchId) ?? all.OrderBy(b => b.CreatedAt).FirstOrDefault();
        return branch is null ? BranchClock.For(new Branch("—")) : BranchClock.For(branch);
    }

    private async Task<Patient> PatientAsync(Guid patientId, CancellationToken cancellationToken)
        => await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Patient), patientId);

    private Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<string?> userIds, CancellationToken cancellationToken)
        => users.GetNamesAsync(
            userIds.Select(id => Guid.TryParse(id, out var guid) ? guid : (Guid?)null).OfType<Guid>(),
            cancellationToken);

    private static string? Name(IReadOnlyDictionary<Guid, string> names, string? userId)
        => Guid.TryParse(userId, out var id) ? names.GetValueOrDefault(id) : null;
}
