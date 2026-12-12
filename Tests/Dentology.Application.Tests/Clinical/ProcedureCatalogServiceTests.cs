using Dentology.Application.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Clinical;

public class ProcedureCatalogServiceTests
{
    private readonly Mock<IClinicalRepository> _clinical = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly List<Procedure> _procedures = [];

    public ProcedureCatalogServiceTests()
    {
        _clinical.Setup(c => c.AddProcedureAsync(It.IsAny<Procedure>(), It.IsAny<CancellationToken>()))
            .Callback<Procedure, CancellationToken>((p, _) => _procedures.Add(p));
        _clinical.Setup(c => c.GetProcedureAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _procedures.FirstOrDefault(p => p.Id == id));
        _clinical.Setup(c => c.ProcedureCodeExistsAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string code, Guid? except, CancellationToken _) => _procedures.Any(p => p.Code == code && p.Id != except));
    }

    private ProcedureCatalogService Service() => new(_clinical.Object, _unitOfWork.Object);

    [Fact]
    public async Task Create_NormalizesTheCode_AndRoundsToTheCent()
    {
        var dto = await Service().CreateAsync(new SaveProcedureRequest { Code = " res-01 ", Name = "Resina", Price = 3500.004m });

        Assert.Equal("RES-01", dto.Code);
        Assert.Equal(3500.00m, dto.Price);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public async Task Create_WithATakenCode_Is409()
    {
        await Service().CreateAsync(new SaveProcedureRequest { Code = "RES-01", Name = "Resina", Price = 1 });

        var error = await Assert.ThrowsAsync<ConflictException>(
            () => Service().CreateAsync(new SaveProcedureRequest { Code = "res-01", Name = "Otra", Price = 1 }));

        Assert.Equal(ClinicalErrorCodes.ProcedureCodeTaken, error.Code);
    }

    [Fact]
    public async Task Update_ChangesPriceAndDeactivates()
    {
        var created = await Service().CreateAsync(new SaveProcedureRequest { Code = "RES-01", Name = "Resina", Price = 3500 });

        var dto = await Service().UpdateAsync(created.Id, new SaveProcedureRequest { Code = "RES-01", Name = "Resina", Price = 3800, IsActive = false });

        Assert.Equal(3800m, dto.Price);
        Assert.False(dto.IsActive);
    }

    [Fact]
    public async Task Update_Unknown_Is404()
        => await Assert.ThrowsAsync<NotFoundException>(
            () => Service().UpdateAsync(Guid.NewGuid(), new SaveProcedureRequest { Code = "X", Name = "X" }));
}
