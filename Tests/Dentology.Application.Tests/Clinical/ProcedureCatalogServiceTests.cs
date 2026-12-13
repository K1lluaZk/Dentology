using Dentology.Application.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Clinical;

public class ProcedureCatalogServiceTests
{
    private readonly Mock<IClinicalRepository> _clinical = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRepository<Branch>> _branches = new();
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

    private ProcedureCatalogService Service() => new(_clinical.Object, _branches.Object, _unitOfWork.Object);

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

    [Fact]
    public async Task Create_KeepsCategoryUnitAndBranchPrices()
    {
        var north = ClinicBranch();

        var dto = await Service().CreateAsync(new SaveProcedureRequest
        {
            Code = "RES-02",
            Name = "Resina por superficie",
            Category = ProcedureCategories.Restorative,
            ChargeUnit = ChargeUnits.PerSurface,
            Price = 1800,
            BranchPrices = [new ProcedureBranchPriceRequest { BranchId = north, Price = 2000.004m }],
        });

        Assert.Equal((ProcedureCategories.Restorative, ChargeUnits.PerSurface), (dto.Category, dto.ChargeUnit));
        Assert.Equal(new ProcedureBranchPriceDto(north, 2000m), Assert.Single(dto.BranchPrices));
        Assert.Equal(2000m, dto.PriceAt(north));
    }

    [Fact]
    public async Task Update_ReplacesTheBranchPrices()
    {
        var north = ClinicBranch();
        var request = new SaveProcedureRequest
        {
            Code = "RES-02",
            Name = "Resina",
            Price = 1800,
            BranchPrices = [new ProcedureBranchPriceRequest { BranchId = north, Price = 2000 }],
        };
        var created = await Service().CreateAsync(request);
        request.BranchPrices = [];

        var dto = await Service().UpdateAsync(created.Id, request);

        Assert.Empty(dto.BranchPrices);
    }

    [Fact]
    public async Task BranchPrice_ForAnotherClinicsBranch_OrTwice_IsRefused()
    {
        var north = ClinicBranch();

        foreach (var prices in new[]
        {
            new[] { new ProcedureBranchPriceRequest { BranchId = Guid.NewGuid(), Price = 1 } },
            [new ProcedureBranchPriceRequest { BranchId = north, Price = 1 }, new ProcedureBranchPriceRequest { BranchId = north, Price = 2 }],
        })
        {
            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().CreateAsync(
                new SaveProcedureRequest { Code = "X-1", Name = "X", Price = 1, BranchPrices = [.. prices] }));
            Assert.Equal(ClinicalErrorCodes.InvalidBranchPrice, error.Code);
        }

        Assert.Empty(_procedures);
    }

    [Theory]
    [InlineData("Magic", ChargeUnits.General, ClinicalErrorCodes.InvalidCategory)]
    [InlineData("3", ChargeUnits.General, ClinicalErrorCodes.InvalidCategory)]
    [InlineData("restorative", ChargeUnits.General, ClinicalErrorCodes.InvalidCategory)]
    [InlineData(ProcedureCategories.Other, "PerArch", ClinicalErrorCodes.InvalidChargeUnit)]
    [InlineData(ProcedureCategories.Other, "1", ClinicalErrorCodes.InvalidChargeUnit)]
    public async Task UnknownCategoryOrUnit_IsRefused(string category, string unit, string code)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().CreateAsync(
            new SaveProcedureRequest { Code = "X-1", Name = "X", Price = 1, Category = category, ChargeUnit = unit }));

        Assert.Equal(code, error.Code);
    }

    /// <summary>The clinic's one branch (another clinic's branches are not visible to it).</summary>
    private Guid ClinicBranch()
    {
        var branch = new Branch("Sede Norte");
        _branches.Setup(b => b.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([branch]);
        return branch.Id;
    }
}
