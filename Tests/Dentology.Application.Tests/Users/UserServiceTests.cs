using Dentology.Application.Users;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Security;
using Moq;

namespace Dentology.Application.Tests.Users;

public class UserServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IRepository<Branch>> _branches = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUserContext> _currentUser = new();
    private readonly IdentityPasswordHasher _hasher = new();

    [Fact]
    public async Task Create_HashesThePassword_AndSaves()
    {
        User? added = null;
        _users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((user, _) => added = user);

        var dto = await CreateService().CreateAsync(NewUser());

        Assert.NotNull(added);
        Assert.Equal("Dentist", dto.Role);
        Assert.NotEqual("Clave1234", added.PasswordHash);
        Assert.True(_hasher.Verify(added, "Clave1234"));
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_WithTakenEmail_IsAConflict()
    {
        _users.Setup(u => u.EmailExistsAsync("nuevo@clinica.do", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var error = await Assert.ThrowsAsync<ConflictException>(() => CreateService().CreateAsync(NewUser()));

        Assert.Equal(UserService.EmailTakenCode, error.Code);
    }

    [Theory]
    [InlineData("dentist")]
    [InlineData("1")]
    [InlineData("SuperAdmin")]
    public async Task Create_WithUnknownRole_IsRejected(string role)
    {
        var request = NewUser();
        request.Role = role;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(UserService.InvalidRoleCode, error.Code);
    }

    [Theory]
    [InlineData("corta1")]
    [InlineData("sinnumeros")]
    [InlineData("12345678")]
    public async Task Create_WithWeakPassword_IsRejected(string password)
    {
        var request = NewUser();
        request.Password = password;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(PasswordPolicy.WeakPasswordCode, error.Code);
    }

    [Fact]
    public async Task Create_WithBranchOfAnotherClinic_IsRejected()
    {
        var request = NewUser();
        request.BranchId = Guid.NewGuid();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateAsync(request));

        Assert.Equal(UserService.InvalidBranchCode, error.Code);
    }

    [Fact]
    public async Task Update_OwnRole_IsRejected()
    {
        var admin = new User("admin@clinica.do", "Admin", UserRole.Admin);
        _users.Setup(u => u.GetByIdAsync(admin.Id, It.IsAny<CancellationToken>())).ReturnsAsync(admin);
        _currentUser.Setup(c => c.UserId).Returns(admin.Id);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().UpdateAsync(
            admin.Id,
            new UpdateUserRequest { FullName = "Admin", Role = "Dentist", IsActive = true }));

        Assert.Equal(UserService.OwnAccessCode, error.Code);
    }

    [Fact]
    public async Task Update_UnknownUser_IsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().UpdateAsync(
            Guid.NewGuid(),
            new UpdateUserRequest { FullName = "X", Role = "Dentist" }));
    }

    private static CreateUserRequest NewUser() => new()
    {
        Email = "nuevo@clinica.do",
        FullName = "Dra. Nueva",
        Role = "Dentist",
        Password = "Clave1234",
    };

    private UserService CreateService()
        => new(_users.Object, _branches.Object, _unitOfWork.Object, _hasher, _currentUser.Object);
}
