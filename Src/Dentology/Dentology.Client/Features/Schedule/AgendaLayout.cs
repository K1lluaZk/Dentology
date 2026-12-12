using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Features.Schedule;

/// <summary>One column of the day view: a chair, or the appointments booked without a chair.</summary>
public sealed record AgendaColumn(Guid? ChairId, string Name, string? Dentists);

/// <summary>
/// Geometry of the day view (64 px per hour, 15-minute snapping) and the columns it shows. Pure, so the
/// drag and drop arithmetic is unit tested without a browser.
/// </summary>
public static class AgendaLayout
{
    public const double PixelsPerHour = 64;
    public const int SnapMinutes = 15;
    public const int DefaultFirstHour = 8;
    public const int DefaultLastHour = 14;

    /// <summary>
    /// Hours shown: 08:00–14:00 widened to the day's working periods, appointments and blocks.
    /// </summary>
    public static (int First, int Last) HourRange(AgendaDto agenda)
    {
        ArgumentNullException.ThrowIfNull(agenda);
        var first = DefaultFirstHour;
        var last = DefaultLastHour;
        foreach (var period in agenda.Dentists.SelectMany(d => d.WorkingPeriods)
            .Where(p => p.BranchId == agenda.BranchId && p.DayOfWeek == agenda.Date.DayOfWeek))
        {
            first = Math.Min(first, period.Start.Hour);
            last = Math.Max(last, CeilingHour(period.End.ToTimeSpan()));
        }

        foreach (var (start, end) in agenda.Appointments.Select(a => (a.Start, a.End)).Concat(agenda.Blocks.Select(b => (b.Start, b.End))))
        {
            var (from, to) = Clip(agenda.Date, start, end);
            first = Math.Min(first, (int)from.TotalHours);
            last = Math.Max(last, CeilingHour(to));
        }

        return (first, Math.Min(last, 24));
    }

    /// <summary>Pixels from the top of the grid to <paramref name="time"/> (clipped to the day).</summary>
    public static double Top(DateOnly date, int firstHour, DateTime time)
    {
        var (from, _) = Clip(date, time, time);
        return (from.TotalMinutes - (firstHour * 60)) * PixelsPerHour / 60;
    }

    public static double Height(DateOnly date, DateTime start, DateTime end)
    {
        var (from, to) = Clip(date, start, end);
        return Math.Max((to - from).TotalMinutes * PixelsPerHour / 60, 18);
    }

    /// <summary>
    /// The time <paramref name="offsetY"/> pixels below the grid's top, on the 15-minute grid: the nearest
    /// step for a drop, the step the point falls in for a click (<paramref name="floor"/>).
    /// </summary>
    public static DateTime SlotAt(DateOnly date, int firstHour, int lastHour, double offsetY, bool floor = false)
    {
        var minutes = (firstHour * 60) + (offsetY * 60 / PixelsPerHour);
        var steps = minutes / SnapMinutes;
        var snapped = (int)(floor ? Math.Floor(steps) : Math.Round(steps)) * SnapMinutes;
        snapped = Math.Clamp(snapped, firstHour * 60, (lastHour * 60) - SnapMinutes);
        return date.ToDateTime(TimeOnly.MinValue).AddMinutes(snapped);
    }

    /// <summary>The branch's chairs, plus a "no chair" column when some appointment has none.</summary>
    public static IReadOnlyList<AgendaColumn> Columns(AgendaDto agenda, string noChairName)
    {
        ArgumentNullException.ThrowIfNull(agenda);
        var columns = agenda.Chairs
            .Select(c => new AgendaColumn(c.Id, c.Name, DentistsIn(agenda, c.Id)))
            .ToList();
        if (agenda.Appointments.Any(a => a.ChairId is null || agenda.Chairs.All(c => c.Id != a.ChairId)))
        {
            columns.Add(new AgendaColumn(null, noChairName, DentistsIn(agenda, null)));
        }

        return columns;
    }

    public static bool InColumn(AgendaColumn column, Guid? chairId, IReadOnlyList<AgendaColumn> columns)
        => column.ChairId is null
            ? chairId is null || columns.All(c => c.ChairId != chairId)
            : column.ChairId == chairId;

    /// <summary>True when the appointment still holds its time (not cancelled, not a no-show).</summary>
    public static bool HoldsTime(string status) => status is not ("Cancelled" or "NoShow");

    /// <summary>Booked or confirmed: it can still be moved or cancelled.</summary>
    public static bool IsPending(string status) => status is "Scheduled" or "Confirmed";

    /// <summary>CSS class of a status: "status-in-waiting-room".</summary>
    public static string StatusClass(string status)
        => "status-" + string.Concat(status.Select((c, i) => char.IsUpper(c) && i > 0 ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    public static string Range(DateTime start, DateTime end) => $"{start:HH:mm}–{end:HH:mm}";

    private static string? DentistsIn(AgendaDto agenda, Guid? chairId)
    {
        var names = agenda.Appointments
            .Where(a => a.ChairId == chairId && HoldsTime(a.Status))
            .Select(a => a.DentistName)
            .Distinct()
            .ToList();
        return names.Count == 0 ? null : string.Join(" · ", names);
    }

    private static int CeilingHour(TimeSpan time) => (int)Math.Ceiling(time.TotalHours);

    /// <summary>Start and end as time of day, clipped to [00:00, 24:00] of <paramref name="date"/>.</summary>
    private static (TimeSpan From, TimeSpan To) Clip(DateOnly date, DateTime start, DateTime end)
    {
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var from = start < dayStart ? TimeSpan.Zero : start - dayStart;
        var to = end - dayStart;
        if (to > TimeSpan.FromHours(24))
        {
            to = TimeSpan.FromHours(24);
        }

        if (from > TimeSpan.FromHours(24))
        {
            from = TimeSpan.FromHours(24);
        }

        return (from, to < from ? from : to);
    }
}
