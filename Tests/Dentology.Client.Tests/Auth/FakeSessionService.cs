using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Auth;

namespace Dentology.Client.Tests.Auth;

/// <summary>Records calls; answers sign-in with <see cref="NextResult"/>.</summary>
internal sealed class FakeSessionService : ISessionService
{
    public SignInResult NextResult { get; set; } = SignInResult.Success;

    public LoginRequest? LastRequest { get; private set; }

    public int SignOutCalls { get; private set; }

    public Task<SignInResult> SignInAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        LastRequest = new LoginRequest { Email = request.Email, Password = request.Password, RememberMe = request.RememberMe };
        return Task.FromResult(NextResult);
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        SignOutCalls++;
        return Task.CompletedTask;
    }

    public Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
