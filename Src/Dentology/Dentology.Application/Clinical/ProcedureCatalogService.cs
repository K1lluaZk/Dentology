using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Clinical;

public interface IProcedureCatalogService
{
    Task<IReadOnlyList<ProcedureDto>> GetAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<ProcedureDto> CreateAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default);

    Task<ProcedureDto> UpdateAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The clinic's procedure catalog (simple: one price per procedure). Codes are unique per clinic.</summary>
public sealed class ProcedureCatalogService(IClinicalRepository clinical, IUnitOfWork unitOfWork) : IProcedureCatalogService
{
    public async Task<IReadOnlyList<ProcedureDto>> GetAsync(bool includeInactive, CancellationToken cancellationToken = default)
    {
        var procedures = await clinical.GetProceduresAsync(includeInactive, cancellationToken).ConfigureAwait(false);
        return [.. procedures.Select(p => p.ToDto())];
    }

    public async Task<ProcedureDto> CreateAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureCodeFreeAsync(request.Code, null, cancellationToken).ConfigureAwait(false);
        var procedure = new Procedure(request.Code, request.Name, Price(request.Price));
        if (!request.IsActive)
        {
            procedure.Update(request.Code, request.Name, procedure.Price, isActive: false);
        }

        await clinical.AddProcedureAsync(procedure, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return procedure.ToDto();
    }

    public async Task<ProcedureDto> UpdateAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var procedure = await clinical.GetProcedureAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Procedure), id);
        await EnsureCodeFreeAsync(request.Code, id, cancellationToken).ConfigureAwait(false);
        procedure.Update(request.Code, request.Name, Price(request.Price), request.IsActive);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return procedure.ToDto();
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
