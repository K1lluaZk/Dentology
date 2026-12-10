using Bunit;
using Dentology.Client.Shared.Auth;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Auth;

public class RedirectToLoginTests : SpanishTestContext
{
    [Fact]
    public void KeepsTheRequestedPageAsReturnUrl()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("sala-de-espera");

        Render<RedirectToLogin>();

        Assert.EndsWith("/login?returnUrl=sala-de-espera", navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void FromHome_GoesToPlainLogin()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();

        Render<RedirectToLogin>();

        Assert.EndsWith("/login", navigation.Uri, StringComparison.Ordinal);
    }
}
