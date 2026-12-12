namespace Dentology.Domain.Clinical;

/// <summary>Tooth numbers in FDI notation: permanent 11–48, primary 51–85.</summary>
public static class Tooth
{
    /// <summary>Quadrants 1–4 have teeth 1–8 (permanent); quadrants 5–8 have teeth 1–5 (primary).</summary>
    public static bool IsValidFdi(int number)
    {
        var quadrant = number / 10;
        var tooth = number % 10;
        return quadrant switch
        {
            >= 1 and <= 4 => tooth is >= 1 and <= 8,
            >= 5 and <= 8 => tooth is >= 1 and <= 5,
            _ => false,
        };
    }
}
