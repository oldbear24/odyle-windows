namespace Odyle.Core;

// One of the account's characters in the card's list: Level is how near its natural pool is to the cap, by the Odyle
// clock from its last reading, and Hint says so (null while it is not near).
public sealed record RosterRow(string Name, string Detail, CapLevel Level, string? Hint);
// Any: whether the toggle shows at all (with two or more characters). Rows are filled only while the list is open.
public sealed record RosterView(bool Any, bool Open, string Title, RosterRow[] Rows)
{
    public string Toggle => Title + (Open ? " ▴" : " ▾");
}

// The account's characters as the tray menu and the card's "Your characters" list them (W#17; #131: moved out of
// MainWindow, which draws them).
public static class Roster
{
    public const int Limit = 20;

    // The fullest first (equal ones: the longest unread first), at most Limit of them; nameless records are left out.
    public static Character[] Listed(IEnumerable<Character> characters) => characters.Where(c => c.CharacterName.Length > 0)
        .OrderByDescending(c => c.Value).ThenBy(c => Readiness.Parse(c.LastReadingAt) ?? DateTimeOffset.MinValue).Take(Limit).ToArray();

    // A character's Odyle, cubes at the card's cost and when it was read.
    public static string Detail(Character c, CardFacts card)
    {
        var read = Readiness.Parse(c.LastReadingAt) is { } at ? " · " + Times.Age(at, card.Now) : "";
        return $"{c.Value.ToString("N0", Localizer.Culture)} Odyle · {Localizer.Tn(c.Value / card.PerCube, "{0} cube", "{0} cubes")}{read}";
    }

    // The card's list opens on demand (opened), and by itself while the game switches characters (switching), until it
    // names the next one.
    public static RosterView Show(CardFacts card, bool opened, bool switching)
    {
        var listed = card.Paired ? Listed(card.Characters) : [];
        var open = listed.Length > 1 && (opened || switching);
        return new(listed.Length > 1, open, Localizer.T("Your characters ({0})", listed.Length), open ? listed.Select(c => Row(c, card)).ToArray() : []);
    }
    static RosterRow Row(Character c, CardFacts card)
    {
        var level = OdyleClock.Level(OdyleClock.Saved(c, card.Now, card.Rules), card.Now);
        return new(c.CharacterName, Detail(c, card), level, level switch
        {
            CapLevel.Soon => Localizer.T("{0} · natural pool full within two days", c.CharacterName),
            CapLevel.Full => Localizer.T("{0} · natural pool full, or full within the hour", c.CharacterName),
            _ => null,
        });
    }
}
