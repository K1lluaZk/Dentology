namespace Dentology.Client.Shared;

/// <summary>Dates as the clinic reads them (es-DO): "14 mar 1992".</summary>
public static class Formatting
{
    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", LocalizationSetup.UiCulture).Replace(".", "", StringComparison.Ordinal);

    public static string Date(DateTime utc) => Date(DateOnly.FromDateTime(utc.ToLocalTime()));
}
