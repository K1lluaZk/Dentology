using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Core;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Patients;

public interface IMedicalRecordService
{
    /// <summary>Every anamnesis version, newest first (empty when none was recorded).</summary>
    Task<IReadOnlyList<MedicalHistoryDto>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>Saves the answers as a new version; unchanged answers return the current one.</summary>
    Task<MedicalHistoryDto> SaveHistoryAsync(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MedicalAlertDto>> GetAlertsAsync(Guid patientId, bool includeInactive, CancellationToken cancellationToken = default);

    Task<MedicalAlertDto> AddAlertAsync(Guid patientId, CreateMedicalAlertRequest request, CancellationToken cancellationToken = default);

    Task<MedicalAlertDto> DeactivateAlertAsync(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Anamnesis (versioned) and medical alerts of the current clinic's patients.</summary>
public sealed class MedicalRecordService(
    IPatientRepository patients,
    IMedicalRecordRepository records,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUserContext currentUser,
    TimeProvider timeProvider) : IMedicalRecordService
{
    public async Task<IReadOnlyList<MedicalHistoryDto>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var versions = await records.GetHistoryAsync(patientId, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(versions.Select(v => v.CreatedBy), cancellationToken).ConfigureAwait(false);
        return [.. versions.Select(v => v.ToDto(names))];
    }

    public async Task<MedicalHistoryDto> SaveHistoryAsync(
        Guid patientId,
        SaveMedicalHistoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);

        var current = await records.GetCurrentHistoryAsync(patientId, cancellationToken).ConfigureAwait(false);
        if ((current?.Version ?? 0) != request.BaseVersion)
        {
            throw new ConflictException(
                MedicalRecordErrorCodes.MedicalHistoryOutdated,
                $"The anamnesis is at version {current?.Version ?? 0}; the form was opened on version {request.BaseVersion}.");
        }

        var content = new MedicalHistoryContent(
            request.Diseases,
            request.Medications,
            request.Allergies,
            request.Surgeries,
            request.IsPregnant,
            request.Habits,
            request.Notes);
        var next = MedicalHistory.Next(patientId, current, content);
        if (next is null)
        {
            var currentNames = await NamesAsync([current!.CreatedBy], cancellationToken).ConfigureAwait(false);
            return current.ToDto(currentNames);
        }

        await records.AddHistoryAsync(next, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var nextNames = await NamesAsync([next.CreatedBy], cancellationToken).ConfigureAwait(false);
        return next.ToDto(nextNames);
    }

    public async Task<IReadOnlyList<MedicalAlertDto>> GetAlertsAsync(
        Guid patientId,
        bool includeInactive,
        CancellationToken cancellationToken = default)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var alerts = await records.GetAlertsAsync(patientId, includeInactive, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(alerts.SelectMany(a => new[] { a.CreatedBy, a.DeactivatedBy }), cancellationToken)
            .ConfigureAwait(false);
        return [.. alerts.Select(a => a.ToDto(names))];
    }

    public async Task<MedicalAlertDto> AddAlertAsync(
        Guid patientId,
        CreateMedicalAlertRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        // Names only: Enum.TryParse would also take "0" or "severe".
        if (!Enum.GetNames<AlertSeverity>().Contains(request.Severity))
        {
            throw new BusinessRuleException(MedicalRecordErrorCodes.InvalidAlertSeverity, $"Unknown severity '{request.Severity}'.");
        }

        var alert = new MedicalAlert(patientId, request.Description, Enum.Parse<AlertSeverity>(request.Severity));
        await records.AddAlertAsync(alert, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync([alert.CreatedBy], cancellationToken).ConfigureAwait(false);
        return alert.ToDto(names);
    }

    public async Task<MedicalAlertDto> DeactivateAlertAsync(
        Guid patientId,
        Guid alertId,
        DeactivateMedicalAlertRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var alert = await records.GetAlertAsync(patientId, alertId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(MedicalAlert), alertId);
        if (!alert.IsActive)
        {
            throw new ConflictException(MedicalRecordErrorCodes.AlertAlreadyInactive, "The alert is already inactive.");
        }

        alert.Deactivate(request.Reason, currentUser.RequireUserId(), timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync([alert.CreatedBy, alert.DeactivatedBy], cancellationToken).ConfigureAwait(false);
        return alert.ToDto(names);
    }

    /// <summary>404 for unknown patients and for patients of another clinic (tenant filter).</summary>
    private async Task EnsurePatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new NotFoundException(nameof(Patient), patientId);
        }
    }

    /// <summary>Names of the users behind audit ids ("system" and unknown ids are skipped).</summary>
    private Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<string?> userIds, CancellationToken cancellationToken)
        => users.GetNamesAsync(
            userIds.Select(id => Guid.TryParse(id, out var guid) ? guid : (Guid?)null).OfType<Guid>(),
            cancellationToken);
}
