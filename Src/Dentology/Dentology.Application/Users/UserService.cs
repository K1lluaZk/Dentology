using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Security;

namespace Dentology.Application.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sets a new password, lifts a lockout and signs the user out of every device.</summary>
    Task<UserDto> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Staff accounts of the current clinic (Admin only, enforced by the API).</summary>
public sealed class UserService(
    IUserRepository users,
    IRepository<Branch> branches,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IRefreshTokenRepository refreshTokens,
    ICurrentUserContext currentUser,
    TimeProvider timeProvider) : IUserService
{
    public const string EmailTakenCode = "email_taken";
    public const string InvalidRoleCode = "invalid_role";
    public const string InvalidBranchCode = "invalid_branch";
    public const string OwnAccessCode = "cannot_change_own_access";

    public async Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var all = await users.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return [.. all.OrderBy(u => u.FullName, StringComparer.CurrentCulture).Select(ToDto)];
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = ParseRole(request.Role);
        PasswordPolicy.EnsureValid(request.Password);
        await EnsureBranchExistsAsync(request.BranchId, cancellationToken).ConfigureAwait(false);

        if (await users.EmailExistsAsync(request.Email, cancellationToken).ConfigureAwait(false))
        {
            throw new ConflictException(EmailTakenCode, "A user with this email already exists.");
        }

        var user = new User(request.Email, request.FullName, role, request.BranchId);
        user.SetPasswordHash(passwordHasher.Hash(user, request.Password));
        await users.AddAsync(user, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = ParseRole(request.Role);
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(User), id);
        await EnsureBranchExistsAsync(request.BranchId, cancellationToken).ConfigureAwait(false);

        // An admin cannot lock themselves out of the clinic settings.
        if (user.Id == currentUser.RequireUserId() && (!request.IsActive || role != user.Role))
        {
            throw new BusinessRuleException(OwnAccessCode, "You cannot change your own role or deactivate yourself.");
        }

        user.Update(request.FullName, role, request.BranchId, request.IsActive);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(user);
    }

    public async Task<UserDto> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(User), id);
        PasswordPolicy.EnsureValid(request.NewPassword);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        user.SetPasswordHash(passwordHasher.Hash(user, request.NewPassword));
        user.Unlock();
        foreach (var token in await refreshTokens.GetActiveForUserAsync(user.Id, now, cancellationToken).ConfigureAwait(false))
        {
            token.Revoke(now);
        }

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(user);
    }

    private UserDto ToDto(User user) => user.ToDto() with { IsLockedOut = user.IsLockedOut(timeProvider.GetUtcNow().UtcDateTime) };

    /// <summary>Exact role name only (no numbers, no case changes): "Dentist", not "dentist" or "1".</summary>
    private static UserRole ParseRole(string role)
        => Enum.GetNames<UserRole>().Contains(role)
            ? Enum.Parse<UserRole>(role)
            : throw new BusinessRuleException(InvalidRoleCode, $"Unknown role '{role}'.");

    private async Task EnsureBranchExistsAsync(Guid? branchId, CancellationToken cancellationToken)
    {
        if (branchId is { } id && await branches.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new BusinessRuleException(InvalidBranchCode, "The branch does not exist in this clinic.");
        }
    }
}
