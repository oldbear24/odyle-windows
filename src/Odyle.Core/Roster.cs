using System.Globalization;

namespace Odyle.Core;

// One of the account's characters in the card's list. Odyle and Items are the game's two numbers of its last reading,
// "825" and "+1,200" (the total alone when they are not known, "" without a reading), and Rest what follows them: its cubes
// at the card's cost and when it was read. Time says when its natural pool is full, or why that is not known, and Said the
// same where nothing around it tells what is full; Level is how near that is, by the Odyle clock (None for a reading too
// old to go by). First: the one to play first. Hint is the tooltip. Id is the character's, which a row is followed by.
public sealed record RosterRow(string Id, string Name, string Odyle, string Items, string Rest, string Time, string Said, CapLevel Level, bool First, string Hint)
{
    public string Tag => First ? Localizer.T("play first") : "";
    // The whole row in words, for the tray menu and screen readers.
    public string Line => string.Join(" · ", new[] { Name, Tag, Said, Odyle + Items + Rest }.Where(part => part.Length > 0));
}
// Any: whether the toggle shows at all (with two or more characters). Rows are filled only while the list is open.
public sealed record RosterView(bool Any, bool Open, string Title, RosterRow[] Rows)
{
    public string Toggle => Title + (Open ? " ▴" : " ▾");
}

// A character as it was last read and since when its natural pool is full, null while it is not.
public sealed record FullPool(Character Read, DateTimeOffset? Since);

// The account's characters as the tray menu and the card's "Your characters" list them (W#17; #131: moved out of
// MainWindow, which draws them), in the order the player chose (#125): the highest Odyle first, or (byCap) the natural
// pool that is full soonest.
public static class Roster
{
    public const int Limit = 20;
    // A reading gives advice until this long after its pool was full: a character left alone for longer is not being played,
    // or is played without the reader, so it says "stale" and has neither the clock's colour nor the mark. It counts by its
    // last reading alone: one read full counts from that reading, and so does one above the cap a membership's end left it.
    public static readonly TimeSpan Advises = TimeSpan.FromDays(7);

    // What is known of when a character's natural pool is full: it is, it will be, or why neither can be said.
    enum Pool { Full, Filling, CapUnknown, Paused, Unread, Unknown }
    // FullAt: since when it is full or when it will be, at the smallest cap while that is open. Stale: longer ago than Advises.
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
    // What the readings said of the pools, kept from one render to the next. The server keeps a character's last reading only,
    // and one that finds the pool full (a login, items spent) would make it full since just now, though the reading before it
    // said since when. Kept while the pool stays full; after a restart it starts over from the readings there are.
    public static IReadOnlyDictionary<string, FullPool> Follow(IReadOnlyDictionary<string, FullPool>? before, CardFacts card) =>
        card.Characters.DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => new FullPool(Played(c, card), Since(c, card, before)));
    static DateTimeOffset? Since(Character c, CardFacts card, IReadOnlyDictionary<string, FullPool>? before)
    {
        DateTimeOffset? Full(Character read) => OdyleClock.FullSince(read, card.Now, card.Rules);
        if (Full(Played(c, card)) is not { } since) return null;
        var kept = before?.GetValueOrDefault(c.Id);
        return new[] { since, Full(c), kept?.Since, kept is null ? null : Full(kept.Read) }.Min();
    }
    // The character being played goes by what the card shows, also before the server has it.
    static Character Played(Character c, CardFacts card) => card.Live is not { } live || live.CharacterId != c.Id ? c : c with { Value = live.Total, Confirmed = true, Parts = live is { Natural: { } natural, Items: { } items } ? new(natural, items) : null, LastReadingAt = live.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fffZ", CultureInfo.InvariantCulture) };
    static Entry Read(Character saved, CardFacts card)
    {
        var c = Played(saved, card); var clock = OdyleClock.Saved(c, card.Now, card.Rules); var at = clock is { Full: false } ? clock.Fills.FirstOrDefault()?.At : OdyleClock.FullSince(c, card.Now, card.Rules);
        var pool = !c.Confirmed ? Pool.Unread : card.Rules is { Paused: true } ? Pool.Paused : clock is null ? Pool.Unknown
            : !clock.Settled ? Pool.CapUnknown : clock.Full ? Pool.Full : at is null ? Pool.Unknown : Pool.Filling;
        return new(c, clock, pool, clock is { Full: true } ? Since(saved, card, card.Pools) : at, card.Now - at > Advises);
    }

    // By the cap: the full ones, longest first, and after them those with a stale reading; then the others by when they are
    // full; then those with an open cap, by when they are full at the earliest; and last those the clock says nothing of.
    // Equal ones, and all of them without byCap, go by the highest Odyle, then the longest unread, then the name, so that
    // the card and the tray always agree.
    static Entry[] Sorted(Entry[] all, bool byCap) => all.OrderBy(e => !byCap ? 0 : e.Pool switch { Pool.Full => 0, Pool.Filling => 2, Pool.CapUnknown => 3, _ => 5 } + (e.Stale ? 1 : 0)).ThenBy(e => byCap ? e.FullAt : null)
        .ThenByDescending(e => e.Who.Value).ThenBy(e => Readiness.Parse(e.Who.LastReadingAt) ?? DateTimeOffset.MinValue)
        .ThenBy(e => e.Who.CharacterName, StringComparer.Ordinal).ThenBy(e => e.Who.Id, StringComparer.Ordinal).ToArray();

    static RosterRow Row(Entry e, bool first, CardFacts card)
    {
        var c = e.Who; string Number(int value) => value.ToString("N0", Localizer.Culture);
        var age = Readiness.Parse(c.LastReadingAt) is { } read ? card.Now - read < TimeSpan.FromMinutes(1) ? Localizer.T("just now") : Times.Age(read, card.Now) : "";
        var rest = string.Join(" · ", new[] { " Odyle", Localizer.Tn(c.Value / card.PerCube, "{0} cube", "{0} cubes"), e.Stale ? Localizer.T("stale") : "", age }.Where(part => part.Length > 0));
        var (time, said) = Time(e, card);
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
            $"{c.CharacterName} · {c.Server}", !first ? "" : e.Pool == Pool.Full ? Localizer.T("Full the longest of your characters with a recent reading") : Localizer.T("The next of your characters with a recent reading to lose Odyle"),
            c is { Confirmed: true, Parts: { } known } ? Localizer.T("natural {0:N0} · items {1:N0}", known.Base, known.Bonus) : "", why,
            e.Stale ? Localizer.T("This reading is too old to go by") : "",
        }.Where(part => part.Length > 0));
        return !c.Confirmed ? new(c.Id, c.CharacterName, "", "", "", time, said, CapLevel.None, first, hint)
            : new(c.Id, c.CharacterName, Number(c.Parts?.Base ?? c.Value), c.Parts is { Bonus: > 0 and var items } ? "+" + Number(items) : "", rest, time, said, e.Stale ? CapLevel.None : OdyleClock.Level(e.Clock, card.Now), first, hint);
    }
    // "full" as read, or "≈" by the clock from an older reading. A time is only said while the clock knows it.
    static (string Time, string Said) Time(Entry e, CardFacts card)
    {
        static (string, string) Same(string text) => (text, text);
        var about = e.Clock is { Projected: true } ? "≈ " : "";
        switch (e.Pool)
        {
            case Pool.Full: return (about + Localizer.T("full"), about + Localizer.T("pool full"));
            case Pool.Filling when e.FullAt - card.Now < TimeSpan.FromMinutes(1): return (Localizer.T("≈ full within a minute"), Localizer.T("≈ pool full within a minute"));
            case Pool.Filling: var left = Checklist.Remaining(e.FullAt!.Value - card.Now); return (Localizer.T("≈ full in {0}", left), Localizer.T("≈ pool full in {0}", left));
            case Pool.CapUnknown: return Same(Localizer.T("cap unknown"));
            case Pool.Paused: return Same(Localizer.T("clock paused"));
            case Pool.Unread: return Same(Localizer.T("no reading"));
            default: return Same(Localizer.T("time unknown"));
        }
    }
}
