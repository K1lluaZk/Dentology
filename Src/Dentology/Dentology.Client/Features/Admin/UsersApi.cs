using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Users;

namespace Dentology.Client.Features.Admin;

/// <summary>Staff accounts of the clinic (Admin).</summary>
public interface IUsersApi
{
    Task<ApiResult<List<UserDto>>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<UserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<UserDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<UserDto>> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken = default);
}

public sealed class UsersApi(HttpClient http, ISessionService session) : ApiClient(http, session), IUsersApi
{
    public Task<ApiResult<List<UserDto>>> GetAllAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<UserDto>>("api/users", cancellationToken);

    public Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default)
        => GetAsync<List<BranchDto>>("api/branches", cancellationToken);

    public Task<ApiResult<UserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
        => PostAsync<UserDto>("api/users", request, cancellationToken);

    public Task<ApiResult<UserDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default)
        => PutAsync<UserDto>($"api/users/{id}", request, cancellationToken);

    public Task<ApiResult<UserDto>> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken = default)
        => PostAsync<UserDto>($"api/users/{id}/password", request, cancellationToken);
}

/// <summary>Spanish text for a user-admin error; other codes fall back to the generic messages.</summary>
public static class AdminErrors
{
    public static string Text(Microsoft.Extensions.Localization.IStringLocalizer localizer, ApiError error)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(error);
        if (!error.IsNetwork && error.Code is { } code)
        {
            var text = localizer["AdminError_" + code];
            if (!text.ResourceNotFound)
            {
                return text;
            }
        }

        return Schedule.SchedulingErrors.Text(localizer, error);
    }

    /// <summary>Resource key of a permission's Spanish name ("payments.void" → "Permission_payments_void").</summary>
    public static string PermissionKey(string permission)
        => "Permission_" + permission.Replace('.', '_').Replace('-', '_');
}
