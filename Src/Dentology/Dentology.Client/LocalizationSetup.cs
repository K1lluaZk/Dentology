using System.Globalization;

namespace Dentology.Client;

/// <summary>
/// Single place for UI localization settings, shared by the app and the component tests.
/// </summary>
public static class LocalizationSetup
{
    /// <summary>The UI is Spanish only (Dominican Republic).</summary>
    public static readonly CultureInfo UiCulture = CultureInfo.GetCultureInfo("es-DO");

    public static IServiceCollection AddClientLocalization(this IServiceCollection services)
        => services.AddLocalization(options => options.ResourcesPath = "Resources");
}
