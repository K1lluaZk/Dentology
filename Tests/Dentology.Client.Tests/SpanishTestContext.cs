using System.Globalization;
using Bunit;

namespace Dentology.Client.Tests;

/// <summary>
/// bUnit context with localization registered and the Spanish UI culture active,
/// matching how the app runs in the browser.
/// </summary>
public abstract class SpanishTestContext : BunitContext
{
    protected SpanishTestContext()
    {
        CultureInfo.CurrentCulture = LocalizationSetup.UiCulture;
        CultureInfo.CurrentUICulture = LocalizationSetup.UiCulture;
        Services.AddClientLocalization();
    }
}
