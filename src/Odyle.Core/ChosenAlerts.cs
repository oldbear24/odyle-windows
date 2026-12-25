namespace Odyle.Core;

// The alerts a player chooses on the dashboard under Account & data → Notifications (odyle-dashboard#277, from
// dashboard 3.15.0), on the account's topic: a character has enough Odyle for a dungeon, one may be short for a
// planned run, and weekly entries are left before the reset. The server checked the settings and the quiet hours and
// sends each alert once, so the app shows what comes in the tray while it is on for the account and remembers nothing.
// Worded as the dashboard's browser notifications (its src/notify.js), with local times; what the server forecasts is
// called an estimate.

// A character has enough for the dungeons, now for the first time since it had less. Estimate is false when the
// value was read from the game now.
public sealed record AffordAlert(string CharacterId, string CharacterName, int Value, bool Estimate, AffordDungeon[] Dungeons)
{
    public (string Title, string Text) Notice() => (Localizer.T("{0} has enough Odyle", CharacterName),
        TrayText.Fit(Dungeons, Dungeons.Length, d => $"{d.Name} ({d.Cost.ToString("N0", Localizer.Culture)})", list => Estimate ? Localizer.T("An estimate: about {0:N0} Odyle now, enough for: {1}.", Value, list) : Localizer.T("{0:N0} Odyle now, enough for: {1}.", Value, list)));
}
public sealed record AffordDungeon(string Name, int Cost);

// The account's character for a run is forecast to hold Expected of its Cost at the start, Missing short of it. With
// MembershipUntil the membership ends before the start and the forecast counts with Cap from then on.
public sealed record ShortAlert(string RunId, string RoomId, string Room, string Dungeon, string StartsAt, string CharacterId, string CharacterName, int Cost, int Expected, int Missing, string? MembershipUntil = null, int Cap = 0)
{
    public (string Title, string Text) Notice()
    {
        var text = Localizer.T("An estimate for the start {0}: about {1:N0} Odyle missing ({2:N0} of {3:N0}) · {4}.", Times.Date(StartsAt), Missing, Expected, Cost, Room);
        if (MembershipUntil is { Length: > 0 }) text += " " + Localizer.T("Your membership ends before it, so this counts with the cap of {0:N0} from then on.", Cap);
        return (Localizer.T("{0} may be short for {1}", CharacterName, Dungeon), text);
    }
}

// Weekly entries left on a server before the reset: its own once, and those of the characters there by their names.
public sealed record EntryAlert(string Server, string Region, string ResetAt, EntryLeft[] Entries)
{
    // How many are named; the rest are "+n".
    private const int Named = 6;
    public (string Title, string Text) Notice() => (Localizer.T("{0}: unused entries, reset {1}", Server, Times.Date(ResetAt)),
        TrayText.Fit(Entries, Named, e => $"{Name(e.Name)} {e.Left}{(e.CharacterName is { Length: > 0 } own ? $" ({own})" : "")}", list => Localizer.T("Left as the game last showed them: {0}. They are lost at the weekly reset; tickets from items stay.", list)));
    // The game's names, in Czech too, as on the dashboard.
    private static string Name(string kind) => kind switch { "daily" => "Daily Dungeon", "ascension" => "Ascension Trial", "ludra" => "Ludra", _ => kind };
}
public sealed record EntryLeft(string Name, int Left, string? CharacterId = null, string? CharacterName = null);

public static class TrayText
{
    // Windows keeps 63 characters of a notification's title and 255 of its text.
    public const int TitleLimit = 63, TextLimit = 255;
    public static string Cut(string text, int limit) => text.Length > limit ? text[..(limit - 1)] + "…" : text;
    // The text around a list that names at most `most` of the items and as many as fit, the rest as "+n", so the end of
    // the text is never what Windows cuts off.
    internal static string Fit<T>(T[] items, int most, Func<T, string> name, Func<string, string> text)
    {
        for (var named = Math.Min(most, items.Length); ; named--)
        {
            var list = string.Join(", ", items.Take(named).Select(name)) + (named < items.Length ? $", +{items.Length - named}" : "");
            if (text(list) is var whole && (whole.Length <= TextLimit || named <= 1)) return whole;
        }
    }
}
