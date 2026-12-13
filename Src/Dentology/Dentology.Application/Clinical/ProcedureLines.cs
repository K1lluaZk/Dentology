using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Clinical;

/// <summary>
/// Priced procedure lines (clinical notes and treatment plans): the catalog's current code, name and the branch's
/// price. Unknown or inactive procedures are refused, and each line must follow its procedure's charge unit
/// (tooth, surfaces, quantity); every problem has its own error code.
/// </summary>
internal static class ProcedureLines
{
    public sealed record Request(Guid ProcedureId, int? Tooth, string? Surfaces, int Quantity);

    public static async Task<IReadOnlyList<NoteProcedure>> BuildAsync(
        IClinicalRepository clinical,
        IReadOnlyList<Request> requests,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        var catalog = (await clinical.GetProceduresAsync(requests.Select(r => r.ProcedureId), cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var lines = new List<NoteProcedure>(requests.Count);
        foreach (var request in requests)
        {
            if (!catalog.TryGetValue(request.ProcedureId, out var procedure) || !procedure.IsActive)
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"Procedure {request.ProcedureId} is unknown or inactive.");
            }

            if (request.Tooth is { } tooth && !Tooth.IsValidFdi(tooth))
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidTooth, $"{tooth} is not an FDI tooth number.");
            }

            if (request.Quantity is < 1 or > NoteProcedure.MaxQuantity)
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"Quantities go from 1 to {NoteProcedure.MaxQuantity}.");
            }

            var surfaces = Surfaces(procedure, request);
            if (procedure.ChargeUnit != ChargeUnit.General)
            {
                if (request.Tooth is null)
                {
                    throw new BusinessRuleException(ClinicalErrorCodes.ToothRequired, $"{procedure.Code} is charged per tooth: name the tooth.");
                }

                if (request.Quantity != 1)
                {
                    throw new BusinessRuleException(ClinicalErrorCodes.InvalidQuantity, $"{procedure.Code} is one line per tooth.");
                }
            }

            lines.Add(new NoteProcedure(procedure, branchId, request.Tooth, surfaces, request.Quantity));
        }

        return lines;
    }

    /// <summary>The surfaces a line names: required on per-surface procedures, refused on the others.</summary>
    private static ToothSurfaces Surfaces(Procedure procedure, Request request)
    {
        var given = !string.IsNullOrWhiteSpace(request.Surfaces);
        if (procedure.ChargeUnit != ChargeUnit.PerSurface)
        {
            return given
                ? throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"{procedure.Code} is not charged per surface.")
                : ToothSurfaces.None;
        }

        if (!given)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.SurfacesRequired, $"{procedure.Code} is charged per surface: mark the surfaces.");
        }

        return ToothSurfaceCodes.TryParse(request.Surfaces, out var surfaces)
            ? surfaces
            : throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"'{request.Surfaces}' are not surfaces (M, O, D, V, L).");
    }
}
