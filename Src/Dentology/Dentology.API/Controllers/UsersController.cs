using Dentology.Application.Users;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>Staff accounts of the signed-in user's clinic (Admin only).</summary>
[ApiController]
[Route("api/users")]
[Authorize(Policy = Permissions.Settings)]
public sealed class UsersController(IUserService userService) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<UserDto>> GetAll(CancellationToken cancellationToken)
        => userService.GetAllAsync(cancellationToken);

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var user = await userService.CreateAsync(request, cancellationToken);
        return Created($"/api/users/{user.Id}", user);
    }

    [HttpPut("{id:guid}")]
    public Task<UserDto> Update(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
        => userService.UpdateAsync(id, request, cancellationToken);

    [HttpPost("{id:guid}/password")]
    public Task<UserDto> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken)
        => userService.ResetPasswordAsync(id, request, cancellationToken);
}
