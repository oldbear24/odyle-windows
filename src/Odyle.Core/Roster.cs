namespace Odyle.Core;

// One of the account's characters in the card's list. Odyle and Items are the game's two numbers of its last reading,
// "825" and "+1,200" (the total alone when they are not known, "" without a reading), and Rest what follows them: its cubes
// at the card's cost and when it was read. Time says when its natural pool is full, or why that is not known; Level is how
// near that is, by the Odyle clock (None for a reading too old to go by). First: the one to play first. Hint is the tooltip.
public sealed record RosterRow(string Name, string Odyle, string Items, string Rest, string Time, CapLevel Level, bool First, string Hint)
{
    public string Tag => First ? Localizer.T("play first") : "";
    // The whole row in words, for the tray menu and screen readers.
    public string Line => string.Join(" · ", new[] { Name, Tag, Time, Odyle + Items + Rest }.Where(part => part.Length > 0));
}
// Any: whether the toggle shows at all (with two or more characters). Rows are filled only while the list is open.
public sealed record RosterView(bool Any, bool Open, string Title, RosterRow[] Rows)
{
    public string Toggle => Title + (Open ? " ▴" : " ▾");
}

// The account's characters as the tray menu and the card's "Your characters" list them (W#17; #131: moved out of
// MainWindow, which draws them), in the order the player chose (#125): the highest Odyle first, or (byCap) the natural
// pool that is full soonest.
public static class Roster
{
    public const int Limit = 20;

    // What is known of when a character's natural pool is full: it is, it will be, or why neither can be said.
    enum Pool { Full, Filling, CapUnknown, Paused, Unread, Unknown }
    // FullAt only while Filling. Stale: the reading is too old to go by (OdyleClock.Stale).
    sealed record Entry(Character Who, ClockState? Clock, Pool Pool, DateTimeOffset? FullAt, bool Stale);

    // The rows in their order, at most Limit of them; nameless records are left out. The one to play first is marked in
    // both orders; when the limit leaves it out, no other gets its mark.
    public static RosterRow[] Rows(CardFacts card, bool byCap)
    {
        var all = Named(card).Select(c => Read(c, card)).ToArray(); var soonest = Sorted(all, byCap: true);
        var first = all.Length > 1 ? soonest.FirstOrDefault(e => e is { Pool: Pool.Full or Pool.Filling, Stale: false } && OdyleClock.Level(e.Clock, card.Now) != CapLevel.None) : null;
        return (byCap ? soonest : Sorted(all, byCap: false)).Take(Limit).Select(e => Row(e, ReferenceEquals(e, first), card)).ToArray();
    }

    // The card's list opens on demand (opened), and by itself while the game switches characters (switching), until it
    // names the next one.
    public static RosterView Show(CardFacts card, bool byCap, bool opened, bool switching)
    {
        var count = card.Paired ? Math.Min(Limit, Named(card).Count()) : 0; var open = count > 1 && (opened || switching);
        return new(count > 1, open, Localizer.T("Your characters ({0})", count), open ? Rows(card, byCap) : []);
    }

    static IEnumerable<Character> Named(CardFacts card) => card.Characters.Where(c => c.CharacterName.Length > 0);
    static Entry Read(Character c, CardFacts card)
    {
        var clock = OdyleClock.Saved(c, card.Now, card.Rules); var at = clock is { Settled: true, Full: false } ? clock.Fills.FirstOrDefault()?.At : null;
        var pool = !c.Confirmed ? Pool.Unread : card.Rules is { Paused: true } ? Pool.Paused : clock is null ? Pool.Unknown
            : !clock.Settled ? Pool.CapUnknown : clock.Full ? Pool.Full : at is null ? Pool.Unknown : Pool.Filling;
        return new(c, clock, pool, at, OdyleClock.Stale(c, card.Now, card.Rules));
    }

    // By the cap: the full ones first (those only an old reading calls full after the others), then by when they are full,
    // then those whose time is not known. Equal ones, and all of them without byCap, go by the highest Odyle, then the
    // longest unread, then the name, so that the card and the tray always agree.
    static Entry[] Sorted(Entry[] all, bool byCap) => all.OrderBy(e => !byCap ? 0 : e.Pool switch { Pool.Full => e.Stale ? 1 : 0, Pool.Filling => 2, _ => 3 }).ThenBy(e => byCap ? e.FullAt : null)
        .ThenByDescending(e => e.Who.Value).ThenBy(e => Readiness.Parse(e.Who.LastReadingAt) ?? DateTimeOffset.MinValue)
        .ThenBy(e => e.Who.CharacterName, StringComparer.Ordinal).ThenBy(e => e.Who.Id, StringComparer.Ordinal).ToArray();

    static RosterRow Row(Entry e, bool first, CardFacts card)
    {
        var c = e.Who; string Number(int value) => value.ToString("N0", Localizer.Culture);
        var age = Readiness.Parse(c.LastReadingAt) is { } read ? Times.Age(read, card.Now) : "";
        var rest = string.Join(" · ", new[] { " Odyle", Localizer.Tn(c.Value / card.PerCube, "{0} cube", "{0} cubes"), e.Stale ? Localizer.T("stale") : "", age }.Where(part => part.Length > 0));
        // Where the pool stands and goes, in the card's words; else why the clock does not say.
        var why = e.Pool switch
        {
            Pool.Unread => Localizer.T("No reading yet · start the reader before logging in."),
            Pool.Paused => Localizer.T("The server's operators paused the Odyle clock."),
            Pool.Unknown => Localizer.T("When its natural pool is full is not known."),
            _ => OdyleClock.Line(e.Clock, card.Now, fresh: false),
        };
        var hint = string.Join("\n", new[]
        {
            $"{c.CharacterName} · {c.Server}", first ? Localizer.T("The first of your characters to lose Odyle") : "",
            c is { Confirmed: true, Parts: { } known } ? Localizer.T("natural {0:N0} · items {1:N0}", known.Base, known.Bonus) : "", why,
            e.Stale ? Localizer.T("Read so long ago that even an empty pool would be full by now") : "",
        }.Where(part => part.Length > 0));
        return !c.Confirmed ? new(c.CharacterName, "", "", "", Time(e, card), CapLevel.None, first, hint)
            : new(c.CharacterName, Number(c.Parts?.Base ?? c.Value), c.Parts is { Bonus: > 0 and var items } ? "+" + Number(items) : "", rest, Time(e, card), e.Stale ? CapLevel.None : OdyleClock.Level(e.Clock, card.Now), first, hint);
    }
    // "full" as read, or "≈" by the clock from an older reading. A time is only said while the clock knows it.
    static string Time(Entry e, CardFacts card) => e.Pool switch
    {
        Pool.Full => e.Clock is { Projected: true } ? "≈ " + Localizer.T("full") : Localizer.T("full"),
        Pool.Filling when e.FullAt - card.Now < TimeSpan.FromMinutes(1) => Localizer.T("≈ full within a minute"),
        Pool.Filling => Localizer.T("≈ full in {0}", Checklist.Remaining(e.FullAt!.Value - card.Now)),
        Pool.CapUnknown => Localizer.T("cap unknown"),
        Pool.Paused => Localizer.T("clock paused"),
        Pool.Unread => Localizer.T("no reading"),
        _ => Localizer.T("time unknown"),
    };
}
