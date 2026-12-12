using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Scheduling;

public class ScheduleSetupServiceTests
{
    private readonly SchedulingFixture _clinic = new();

    [Fact]
    public async Task CreateChair_AddsIt()
    {
        _clinic.Scheduling.Setup(s => s.AddChairAsync(It.IsAny<Chair>(), It.IsAny<CancellationToken>()))
            .Callback<Chair, CancellationToken>((chair, _) => _clinic.Chairs.Add(chair));

        var dto = await _clinic.Setup().CreateChairAsync(new SaveChairRequest { BranchId = _clinic.Branch.Id, Name = "Sillón 03", SortOrder = 3 });

        Assert.Equal("Sillón 03", dto.Name);
        Assert.True(dto.IsActive);
        Assert.Equal(3, _clinic.Chairs.Count);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task CreateChair_NameTakenInTheBranch_IsAConflict()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(
            () => _clinic.Setup().CreateChairAsync(new SaveChairRequest { BranchId = _clinic.Branch.Id, Name = "sillón 01" }));

        Assert.Equal(SchedulingErrorCodes.ChairNameTaken, error.Code);
    }

    [Fact]
    public async Task UpdateChair_CanDeactivateIt()
    {
        var chair = _clinic.Chairs[1];

        var dto = await _clinic.Setup().UpdateChairAsync(chair.Id, new SaveChairRequest { Name = "Sillón 02", SortOrder = 2, IsActive = false });

        Assert.False(dto.IsActive);
        Assert.False(chair.IsActive);
    }

    [Fact]
    public async Task GetDentists_ListsOnlyDentists()
    {
        var dentists = await _clinic.Setup().GetDentistsAsync();

        Assert.Equal(["Dr. Carlos Méndez", "Dra. Ana Gómez"], dentists.Select(d => d.FullName));
    }

    [Fact]
    public async Task SaveWorkingPeriods_ReplacesTheWeek()
    {
        var request = new SaveWorkingPeriodsRequest
        {
            Periods =
            [
                new(_clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
                new(_clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            ],
        };

        var dto = await _clinic.Setup().SaveWorkingPeriodsAsync(_clinic.Dentist.Id, request);

        Assert.Equal(2, dto.WorkingPeriods.Count);
        _clinic.Scheduling.Verify(
            s => s.ReplaceSchedulesAsync(_clinic.Dentist.Id, It.Is<IReadOnlyCollection<DentistSchedule>>(w => w.Count == 2), It.IsAny<CancellationToken>()),
            Times.Once);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task SaveWorkingPeriods_Overlapping_IsRejected()
    {
        var request = new SaveWorkingPeriodsRequest
        {
            Periods =
            [
                new(_clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
                new(_clinic.Branch.Id, DayOfWeek.Monday, new TimeOnly(11, 0), new TimeOnly(13, 0)),
            ],
        };

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _clinic.Setup().SaveWorkingPeriodsAsync(_clinic.Dentist.Id, request));

        Assert.Equal(SchedulingErrorCodes.WorkingPeriodsOverlap, error.Code);
        _clinic.VerifySaved(Times.Never());
    }

    [Fact]
    public async Task SaveWorkingPeriods_ForAUserWhoIsNotADentist_IsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(
            () => _clinic.Setup().SaveWorkingPeriodsAsync(_clinic.Receptionist.Id, new SaveWorkingPeriodsRequest()));
}
