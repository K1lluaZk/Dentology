using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Clinical;

public interface IProcedureCatalogService
{
    Task<IReadOnlyList<ProcedureDto>> GetAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<ProcedureDto> CreateAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default);

    Task<ProcedureDto> UpdateAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// The clinic's procedure catalog: category, charge unit, base price and branch prices. Codes are unique per clinic.
/// Price changes only reach lines saved afterwards: notes and charges keep the price they were saved with.
/// </summary>
public sealed class ProcedureCatalogService(
    IClinicalRepository clinical,
    IRepository<Branch> branches,
    IUnitOfWork unitOfWork) : IProcedureCatalogService
{
    public async Task<IReadOnlyList<ProcedureDto>> GetAsync(bool includeInactive, CancellationToken cancellationToken = default)
    {
        var procedures = await clinical.GetProceduresAsync(includeInactive, cancellationToken).ConfigureAwait(false);
        return [.. procedures.Select(p => p.ToDto())];
    }

    public async Task<ProcedureDto> CreateAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (category, unit) = Kind(request);
        var branchPrices = await BranchPricesAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureCodeFreeAsync(request.Code, null, cancellationToken).ConfigureAwait(false);
        var procedure = new Procedure(request.Code, request.Name, Price(request.Price), category, unit);
        if (!request.IsActive)
        {
            procedure.Update(request.Code, request.Name, procedure.Price, isActive: false, category, unit);
        }

        procedure.SetBranchPrices(branchPrices);
        procedure.SetSuggestedFor(SuggestedFor(request));
        await clinical.AddProcedureAsync(procedure, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return procedure.ToDto();
    }

    public async Task<ProcedureDto> UpdateAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var procedure = await clinical.GetProcedureAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Procedure), id);
        var (category, unit) = Kind(request);
        var branchPrices = await BranchPricesAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureCodeFreeAsync(request.Code, id, cancellationToken).ConfigureAwait(false);
        procedure.Update(request.Code, request.Name, Price(request.Price), request.IsActive, category, unit);
        procedure.SetBranchPrices(branchPrices);
        procedure.SetSuggestedFor(SuggestedFor(request));
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return procedure.ToDto();
    }

    /// <summary>Odontogram condition names, as listed in Contracts.</summary>
    private static List<ToothCondition> SuggestedFor(SaveProcedureRequest request)
    {
        var conditions = new List<ToothCondition>(request.SuggestedFor.Count);
        foreach (var name in request.SuggestedFor)
        {
            if (!ToothConditionNames.All.Contains(name) || !Enum.TryParse<ToothCondition>(name, ignoreCase: false, out var condition))
            {
                throw new BusinessRuleException(OdontogramErrorCodes.InvalidCondition, $"'{name}' is not an odontogram condition.");
            }

            conditions.Add(condition);
        }

        return conditions;
    }

    private static (ProcedureCategory Category, ChargeUnit Unit) Kind(SaveProcedureRequest request)
    {
        // The names listed in Contracts only: Enum.TryParse alone would also take numbers.
        if (!ProcedureCategories.All.Contains(request.Category)
            || !Enum.TryParse<ProcedureCategory>(request.Category, ignoreCase: false, out var category))
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidCategory, $"'{request.Category}' is not a catalog category.");
        }

        if (!ChargeUnits.All.Contains(request.ChargeUnit)
            || !Enum.TryParse<ChargeUnit>(request.ChargeUnit, ignoreCase: false, out var unit))
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidChargeUnit, $"'{request.ChargeUnit}' is not a charge unit.");
        }

        return (category, unit);
    }

    /// <summary>Prices of the clinic's own branches only; a branch listed twice is refused.</summary>
    private async Task<Dictionary<Guid, decimal>> BranchPricesAsync(SaveProcedureRequest request, CancellationToken cancellationToken)
    {
        var prices = new Dictionary<Guid, decimal>();
        if (request.BranchPrices.Count == 0)
        {
            return prices;
        }

        var clinicBranches = (await branches.GetAllAsync(cancellationToken).ConfigureAwait(false)).Select(b => b.Id).ToHashSet();
        foreach (var price in request.BranchPrices)
        {
            if (!clinicBranches.Contains(price.BranchId) || !prices.TryAdd(price.BranchId, Price(price.Price)))
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidBranchPrice, $"Branch {price.BranchId} is unknown or listed twice.");
            }
        }

        return prices;
    }

    private async Task EnsureCodeFreeAsync(string code, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (await clinical.ProcedureCodeExistsAsync(Procedure.NormalizeCode(code), exceptId, cancellationToken).ConfigureAwait(false))
        {
            throw new ConflictException(ClinicalErrorCodes.ProcedureCodeTaken, $"Another procedure already uses the code '{code}'.");
        }
    }

    /// <summary>Prices are kept to the cent.</summary>
    private static decimal Price(decimal price) => decimal.Round(price, 2, MidpointRounding.AwayFromZero);
}
