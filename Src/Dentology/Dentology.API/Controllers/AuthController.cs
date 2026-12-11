using Dentology.API.Auth;
using Dentology.Application.Auth;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Infrastructure.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>Signs in. The refresh token is set as an httpOnly cookie; the access token is in the body.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<SessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var session = await authService.LoginAsync(request, cancellationToken);
        RefreshTokenCookie.Write(Response, session);
        return session.Response;
    }

    /// <summary>New access token from the refresh cookie (rotates the cookie).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<SessionResponse>> Refresh(CancellationToken cancellationToken)
    {
        try
        {
            var session = await authService.RefreshAsync(RefreshTokenCookie.Read(Request) ?? string.Empty, cancellationToken);
            RefreshTokenCookie.Write(Response, session);
            return session.Response;
        }
        catch (AuthenticationFailedException)
        {
            // A rejected cookie is useless: remove it, then let the error handler answer 401.
            RefreshTokenCookie.Delete(Response);
            throw;
        }
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(RefreshTokenCookie.Read(Request), cancellationToken);
        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }

    [HttpGet("me")]
    public Task<CurrentUserDto> Me(CancellationToken cancellationToken) => authService.GetCurrentUserAsync(cancellationToken);
}
