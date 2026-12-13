using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;

namespace Dentology.Application.Clinical;

internal static class ClinicalMappings
{
    public static ProcedureDto ToDto(this Procedure procedure) => new(
        procedure.Id,
        procedure.Code,
        procedure.Name,
        procedure.Category.ToString(),
        procedure.ChargeUnit.ToString(),
        procedure.Price,
        procedure.IsActive,
        [.. procedure.BranchPrices.Select(p => new ProcedureBranchPriceDto(p.BranchId, p.Price))])
    {
        SuggestedFor = [.. procedure.SuggestedFor.Select(c => c.ToString())],
    };

    public static NoteProcedureDto ToDto(this NoteProcedure line) => new(
        line.ProcedureId,
        line.Code,
        line.Name,
        line.Tooth,
        ToothSurfaceCodes.FormatOrNull(line.Surfaces),
        line.Quantity,
        line.UnitPrice,
        line.Amount)
    {
        PlanItemId = line.PlanItemId,
        PlanNumber = line.PlanNumber is { } number ? Dentology.Domain.Treatment.TreatmentPlan.FormatNumber(number) : null,
    };

    /// <summary>The note, or the empty draft of an appointment in treatment when <paramref name="note"/> is null.</summary>
    public static ClinicalNoteDto ToDto(
        this ClinicalNote? note,
        Appointment appointment,
        BranchClock clock,
        IReadOnlyDictionary<Guid, string> names,
        DateTime utcNow)
    {
        var dentistId = note?.DentistId ?? appointment.DentistId ?? Guid.Empty;
        return new ClinicalNoteDto(
            note?.Id,
            appointment.Id,
            Appointment.FormatNumber(appointment.Number),
            clock.ToLocal(appointment.StartsAt),
            appointment.PatientId,
            dentistId,
            names.GetValueOrDefault(dentistId) ?? string.Empty,
            (note?.Status ?? ClinicalNoteStatus.Draft).ToString(),
            note?.Reason,
            note?.Findings,
            note?.TreatmentDone,
            note?.NoCharge ?? false,
            note is null ? [] : [.. note.Procedures.Select(p => p.ToDto())],
            note?.Total ?? 0m,
            note?.Version ?? 0,
            note is null ? null : clock.ToLocal(note.UpdatedAt ?? note.CreatedAt),
            note?.ClosedAt is { } closedAt ? clock.ToLocal(closedAt) : null,
            note?.ClosedBy is { } closedBy ? names.GetValueOrDefault(closedBy) : null,
            note is null
                ? []
                : [.. note.Addenda.OrderBy(a => a.AddedAt).Select(a => new ClinicalNoteAddendumDto(
                    a.Id,
                    a.Text,
                    clock.ToLocal(a.AddedAt),
                    Guid.TryParse(a.CreatedBy, out var author) ? names.GetValueOrDefault(author) : null))],
            clock.ToLocal(utcNow));
    }

    /// <summary>User ids a note's DTO shows by name.</summary>
    public static IEnumerable<Guid> UserIds(this ClinicalNote? note, Appointment appointment)
    {
        if (appointment.DentistId is { } dentistId)
        {
            yield return dentistId;
        }

        if (note is null)
        {
            yield break;
        }

        yield return note.DentistId;
        if (note.ClosedBy is { } closedBy)
        {
            yield return closedBy;
        }

        foreach (var addendum in note.Addenda)
        {
            if (Guid.TryParse(addendum.CreatedBy, out var author))
            {
                yield return author;
            }
        }
    }
}
