namespace Odyle.Core;

// The card's short times.
public static class Times
{
    // A countdown to the second for the card's HUD lines: 1:12:04, or 4:05 under an hour.
    public static string Countdown(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}" : $"{left.Minutes}:{left.Seconds:00}";
    }
}
