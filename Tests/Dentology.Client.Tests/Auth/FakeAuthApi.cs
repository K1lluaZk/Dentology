using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Auth;

namespace Dentology.Client.Tests.Auth;

internal sealed class FakeAuthApi : IAuthApi
{
    public static readonly DateTime Now = new(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);

    public SessionResponse? RefreshResult { get; set; }

    public (SessionResponse? Session, SignInResult Result) LoginResult { get; set; }

    public int RefreshCalls { get; private set; }

    public int LogoutCalls { get; private set; }

    public static SessionResponse Session(string role = "Receptionist", string name = "Laura Peña", DateTime? expiresAt = null)
        => new(
            $"token-{Guid.NewGuid():N}",
            expiresAt ?? Now.AddMinutes(15),
            new CurrentUserDto(Guid.NewGuid(), "laura@clinica.do", name, role, Guid.NewGuid(), "Clínica Demo", null));

    public Task<(SessionResponse? Session, SignInResult Result)> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(LoginResult);

    public Task<SessionResponse?> RefreshAsync(CancellationToken cancellationToken = default)
    {
        RefreshCalls++;
        return Task.FromResult(RefreshResult);
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        LogoutCalls++;
        return Task.CompletedTask;
    }
}
