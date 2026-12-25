namespace Odyle.Core;

// The card's short times.
public static class Times
{
    // When something further ahead starts: "Fri 20:00" within a day, else with its date, "Fri 1 Jan 20:00", since the
    // weekday alone would name the same day of any week.
    public static string When(DateTimeOffset at, DateTimeOffset now) => at.ToLocalTime().ToString(at - now <= TimeSpan.FromDays(1) ? "ddd HH:mm" : "ddd d MMM HH:mm", Localizer.Culture);
    // A moment by its weekday, date and time whatever the distance, "Wed 30 Dec 08:00" ("st 30. 12. 08:00"), in local
    // time; "" for a text that is no time.
    public static string Date(string? at) => Readiness.Parse(at) is { } moment ? moment.ToLocalTime().ToString(Localizer.Language == "cs" ? "ddd d. M. HH:mm" : "ddd d MMM HH:mm", Localizer.Culture) : "";
    // How long ago a moment was: "40s ago", "5m ago", "3h ago", "2d ago".
    public static string Age(DateTimeOffset moment, DateTimeOffset now)
    {
        var seconds = Math.Max(0, (long)(now - moment).TotalSeconds);
        return seconds < 60 ? Localizer.T("{0}s ago", seconds) : seconds < 3600 ? Localizer.T("{0}m ago", seconds / 60) : seconds < 86400 ? Localizer.T("{0}h ago", seconds / 3600) : Localizer.T("{0}d ago", seconds / 86400);
    }
    // A shorter countdown for compact mode's pill: hours and minutes, 1:12 (0:04 under an hour).
    public static string Hours(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return $"{(int)left.TotalHours}:{left.Minutes:00}";
    }
    // A countdown to the second for the card's HUD lines: 1:12:04, or 4:05 under an hour.
    public static string Countdown(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}" : $"{left.Minutes}:{left.Seconds:00}";
    }
}
