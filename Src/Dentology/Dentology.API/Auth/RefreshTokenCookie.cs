using Dentology.Application.Auth;

namespace Dentology.API.Auth;

/// <summary>
/// The refresh token travels only in this httpOnly cookie, scoped to the auth endpoints,
/// so page scripts can never read it.
/// </summary>
public static class RefreshTokenCookie
{
    public const string Name = "dentology_refresh";
    public const string Path = "/api/auth";

    public static void Write(HttpResponse response, AuthSession session)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(session);

        var options = BaseOptions(response.HttpContext.Request);

        // Without "keep me signed in" it is a session cookie: closing the browser ends it.
        options.Expires = session.IsPersistent ? session.RefreshTokenExpiresAt : null;
        response.Cookies.Append(Name, session.RefreshToken, options);
    }

    public static string? Read(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies[Name];
    }

    public static void Delete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name, BaseOptions(response.HttpContext.Request));
    }

    private static CookieOptions BaseOptions(HttpRequest request) => new()
    {
        HttpOnly = true,
        Secure = request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        IsEssential = true,
    };
}
