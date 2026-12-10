using Bunit;
using Dentology.Client.Pages;
using Dentology.Client.Shared.Auth;
using Dentology.Client.Tests.Auth;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Pages;

public class LoginTests : SpanishTestContext
{
    private readonly FakeSessionService _session = new();

    public LoginTests()
    {
        AddAuthorization();
        Services.AddSingleton<ISessionService>(_session);
    }

    [Fact]
    public void ShowsTheSpanishForm()
    {
        var cut = Render<Login>();

        Assert.Equal("Iniciar sesión", cut.Find("h1").TextContent);
        Assert.Contains("Correo electrónico", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Mantener sesión iniciada", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void EmptyForm_ShowsFieldErrors_AndDoesNotCallTheApi()
    {
        var cut = Render<Login>();

        cut.Find("form").Submit();

        Assert.Contains("Escribe un correo electrónico válido.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Escribe tu contraseña.", cut.Markup, StringComparison.Ordinal);
        Assert.Null(_session.LastRequest);
    }

    [Fact]
    public void ValidForm_SignsIn_AndGoesToTheReturnUrl()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("login?returnUrl=agenda");
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Clave1234", rememberMe: true);
        cut.Find("form").Submit();

        Assert.Equal("laura@clinica.do", _session.LastRequest!.Email);
        Assert.True(_session.LastRequest.RememberMe);
        Assert.EndsWith("/agenda", navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://otro-sitio.com")]
    [InlineData("//otro-sitio.com")]
    [InlineData("login")]
    public void ReturnUrlOutsideTheApp_GoesHome(string returnUrl)
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Clave1234");
        cut.Find("form").Submit();

        Assert.Equal(navigation.BaseUri, navigation.Uri);
    }

    [Fact]
    public void WrongPassword_ShowsRemainingAttempts_AndClearsThePassword()
    {
        _session.NextResult = new SignInResult(SignInError.InvalidCredentials, RemainingAttempts: 2);
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Mala1234");
        cut.Find("form").Submit();

        Assert.Equal(
            "Correo o contraseña incorrectos. Te quedan 2 intentos; después la cuenta se bloquea 15 minutos.",
            cut.Find("[role=alert]").TextContent);
        Assert.Equal(string.Empty, cut.Find("input[autocomplete=current-password]").GetAttribute("value"));
    }

    [Fact]
    public void LastAttempt_UsesTheSingular()
    {
        _session.NextResult = new SignInResult(SignInError.InvalidCredentials, RemainingAttempts: 1);
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Mala1234");
        cut.Find("form").Submit();

        Assert.Contains("Te queda 1 intento", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void LockedAccount_SaysWhenToTryAgain()
    {
        var until = new DateTime(2026, 12, 10, 19, 45, 0, DateTimeKind.Utc);
        _session.NextResult = new SignInResult(SignInError.LockedOut, LockedUntil: until);
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Mala1234");
        cut.Find("form").Submit();

        var expectedTime = until.ToLocalTime().ToString("t", LocalizationSetup.UiCulture);
        Assert.Contains($"a las {expectedTime}", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ApiDown_ShowsANetworkMessage()
    {
        _session.NextResult = new SignInResult(SignInError.Network);
        var cut = Render<Login>();

        Fill(cut, "laura@clinica.do", "Clave1234");
        cut.Find("form").Submit();

        Assert.StartsWith("No se pudo conectar con el servidor", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowPassword_TogglesTheInputType()
    {
        var cut = Render<Login>();

        cut.Find(".toggle-password").Click();

        Assert.Equal("text", cut.Find("input[autocomplete=current-password]").GetAttribute("type"));
        Assert.Equal("Ocultar", cut.Find(".toggle-password").TextContent.Trim());
    }

    [Fact]
    public void ForgotPassword_ExplainsWhoResetsIt()
    {
        var cut = Render<Login>();

        cut.Find(".link-button").Click();

        Assert.Equal(
            "Pide a la administración de tu clínica que restablezca tu contraseña.",
            cut.Find("[role=note]").TextContent);
    }

    [Fact]
    public void AlreadySignedIn_GoesStraightIn()
    {
        AddAuthorization().SetAuthorized("Laura Peña");
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("login?returnUrl=pacientes");

        Render<Login>();

        Assert.EndsWith("/pacientes", navigation.Uri, StringComparison.Ordinal);
    }

    private static void Fill(IRenderedComponent<Login> cut, string email, string password, bool rememberMe = false)
    {
        cut.Find("input[type=email]").Change(email);
        cut.Find("input[autocomplete=current-password]").Change(password);
        cut.Find("input[type=checkbox]").Change(rememberMe);
    }
}
