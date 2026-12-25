namespace Odyle.Core;

// Another member's character as the party list shows it. Key names the row, which a click opens to show its details
// under it (Open) and closes again; Live is whether its reader reports it now (else stale). Place is where it was last
// seen while its player shares their location, "" otherwise: it follows Detail, in place of the server. Progress is its
// ring, 0 to 100: the natural pool towards its cap from the last saved reading (an estimate, as the card's for a saved
// character). Tag follows the name: "party" in yours, or how long ago a stale one was seen.
public record MateRow(string Key, string Name, bool Live, string Detail, string Place, string Value, string Cubes, string ToNext, double Progress, string Tag, string Hint, bool Open, string Toggle);
// A room of the party list: its party line (your character included, the dashboard's rules), whether the party can do a
// cube, and the other members' characters online, with the party and force the game put each in.
public sealed record RoomRows(string Id, string Name, string Summary, bool Ready, (MateRow Row, Band Band)[] Mates);

// The party under the card (#131: moved out of MainWindow, which draws it): each room with characters, and the other
// members' that are live or recently stale, the players of one party or force in the game together, yours first.
// Offline characters and your own are left out; your own is the card above.
public static class PartyCard
{
    // open: the keys of the rows opened by a click.
    public static RoomRows[] Rooms(CardFacts card, IReadOnlySet<string> open) => card.Snapshots.Select(s =>
        {
            var now = card.ServerNow; var cost = s.Room.Cost > 0 ? s.Room.Cost : card.PerCube;
            var party = PartyReadiness.Party(PartyReadiness.Entries(s), now, cost);
            var listed = s.Members.Where(m => m.User != card.AccountId)
                .SelectMany(m => m.Characters.Where(c => c.Shared ?? true).Select(c => (Member: m, Character: c, State: Readiness.Of(c, now))))
                .Where(x => x.State is Presence.Live or Presence.Stale)
                .OrderBy(x => x.State).ThenByDescending(x => x.Character.Value).ToArray();
            var (_, rows) = GameBands.Arrange(listed, x => (x.Member.User, x.State == Presence.Live ? x.Character.GameGroup : null), card.AccountId, GameBands.Own([s], card.AccountId, now));
            return (Party: party, Room: new RoomRows(s.Room.Id, s.Room.Name, RunChip.PartyLine(party, card.AccountId), party.Cubes > 0,
                rows.Select(r => (Row(r.Item.Member, r.Item.Character, r.Item.State == Presence.Live, cost, r.Band, card, open), r.Band)).ToArray()));
        })
        .Where(r => r.Party.Characters.Length > 0).Select(r => r.Room).ToArray();

    static MateRow Row(RoomMember member, Character c, bool live, int cost, Band band, CardFacts card, IReadOnlySet<string> open)
    {
        var seen = !live && Readiness.Parse(c.LastSeenAt) is { } at ? Times.Age(at, card.Now) : null;
        // The class leads the detail, so a narrow row trims the server rather than the class. A place
        // the player shares takes the server's place (the player's name stays in the tooltip).
        var place = Places.Line(c.Location, card.Maps, card.Now);
        var where = place.Length > 0 ? "" : c.CharacterName == member.DisplayName ? c.ServerLine : $"{member.DisplayName} · {c.Server}";
        var detail = string.Join(" · ", new[] { live ? "" : Localizer.T("stale"), seen is null ? "" : Localizer.T("seen {0}", seen), c.ClassLine, where }.Where(part => part.Length > 0));
        var key = c.Id.Length > 0 ? c.Id : member.User + "|" + c.CharacterName; var opened = open.Contains(key);
        return new(key, c.CharacterName, live, detail, place, c.Value.ToString("N0", Localizer.Culture), Localizer.Tn(c.Value / cost, "{0} cube", "{0} cubes"),
            Localizer.T("{0}/{1} to the next cube", c.Value % cost, cost), OdyleClock.NaturalPart(OdyleClock.Saved(c, card.Now, card.Rules)) * 100,
            // Your party's players, or how long ago a stale one was seen. Your force's other players go untagged: its
            // violet frame says it once, where a tag on every row of a big force only repeated it.
            !live ? seen ?? Localizer.T("stale") : band.YourParty ? Localizer.T("party") : "",
            (c.ClassLine.Length > 0 ? c.ClassLine + " · " : "") + MateHint(member.DisplayName, live) + GameBands.Hint(band),
            opened, opened ? Localizer.T("{0} · hide the details", c.CharacterName) : Localizer.T("{0} · show the details", c.CharacterName));
    }
    // Whose character a row is and whether its value is live, as compact mode's rows say it too.
    public static string MateHint(string player, bool live) => live ? Localizer.T("{0} · live from the game", player) : Localizer.T("{0} · last value; their reader stopped reporting", player);
}
