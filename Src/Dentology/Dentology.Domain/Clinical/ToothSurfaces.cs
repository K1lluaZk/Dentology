namespace Dentology.Domain.Clinical;

/// <summary>
/// The five surfaces of a tooth. Written as letters in this order: M (mesial), O (occlusal, or incisal on front
/// teeth), D (distal), V (vestibular / buccal) and L (lingual, or palatal on upper teeth); e.g. "MOD".
/// </summary>
[Flags]
public enum ToothSurfaces
{
    None = 0,
    Mesial = 1,
    Occlusal = 2,
    Distal = 4,
    Vestibular = 8,
    Lingual = 16,
}

public static class ToothSurfaceCodes
{
    private static readonly (char Letter, ToothSurfaces Surface)[] Order =
    [
        ('M', ToothSurfaces.Mesial),
        ('O', ToothSurfaces.Occlusal),
        ('D', ToothSurfaces.Distal),
        ('V', ToothSurfaces.Vestibular),
        ('L', ToothSurfaces.Lingual),
    ];

    /// <summary>
    /// Reads letters in any order and case, ignoring spaces, commas and dashes. "I" (incisal) counts as O,
    /// "B" (buccal) as V and "P" (palatal) as L. False on any other letter or on a repeated surface.
    /// </summary>
    public static bool TryParse(string? text, out ToothSurfaces surfaces)
    {
        surfaces = ToothSurfaces.None;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var ch in text)
        {
            if (ch is ' ' or ',' or '-' or '/')
            {
                continue;
            }

            var surface = char.ToUpperInvariant(ch) switch
            {
                'M' => ToothSurfaces.Mesial,
                'O' or 'I' => ToothSurfaces.Occlusal,
                'D' => ToothSurfaces.Distal,
                'V' or 'B' => ToothSurfaces.Vestibular,
                'L' or 'P' => ToothSurfaces.Lingual,
                _ => ToothSurfaces.None,
            };
            if (surface == ToothSurfaces.None || surfaces.HasFlag(surface))
            {
                surfaces = ToothSurfaces.None;
                return false;
            }

            surfaces |= surface;
        }

        return surfaces != ToothSurfaces.None;
    }

    /// <summary>Letters in the fixed order M, O, D, V, L ("" for none).</summary>
    public static string Format(ToothSurfaces surfaces)
        => new([.. Order.Where(o => surfaces.HasFlag(o.Surface)).Select(o => o.Letter)]);

    /// <summary>The letters, or null when there are none (lines that are not per surface).</summary>
    public static string? FormatOrNull(ToothSurfaces surfaces)
        => surfaces == ToothSurfaces.None ? null : Format(surfaces);

    public static int Count(ToothSurfaces surfaces)
        => Order.Count(o => surfaces.HasFlag(o.Surface));
}
