namespace Odyle.Core;

// What the card itself says, which compact mode repeats: its title and value, the state beside it (the word, and whether
// it is live from the game), the Odyle clock, and the next run with your cubes for it when it has a cost of its own.
public sealed record CardShown(string Title, int? Value, string State, bool Live, ClockState? Clock = null, NextRun? Run = null, RunCubes? RunCubes = null);
// What the window knows of the connection beyond CardFacts: the next try of a saved pairing and whether the server was
// busy at the last one, a value read here meanwhile, the operators' pause, a 429's wait and a lost session; Fault is what
// else keeps the reading from being made or saved and what helps (ReaderWatch.Interrupted), null while nothing does.
public sealed record ConnectionFacts(DateTimeOffset? RetryAt = null, bool RetryBusy = false, bool ReadHere = false, bool ReaderPaused = false, DateTimeOffset BusyUntil = default, bool NeedsReconnect = false, (string Text, string Help)? Fault = null);

// A countdown in compact mode, its lead in colour: "+15 1:12", "RUN 2:10:00".
public sealed record CompactCount(string Lead, string Rest);
// Another member's character (CompactStrip.Mate) as its chip says it.
public sealed record CompactRow(string Name, string Value, string Cubes, bool Live, string Hint, Band Band);
// The strip: your row, then the others' chips. Those of your party and force in the game follow your row (OwnParty,
// OwnForce with the rest of it in InForce, null outside one); Rest are the others, behind a divider without either.
// State is "" for a live value; Note is what is wrong, how many more are online or why nobody is listed, or "", and
// NoteHint its tooltip.
public sealed record CompactView(string Name, string Cubes, string State, string Hint, CompactCount? Tick, CapLevel Level, CompactCount? Run,
    Nested<CompactRow>? OwnParty, Nested<CompactRow>? OwnForce, Nested<CompactRow>[] InForce, Nested<CompactRow>[] Rest, string Note, string NoteHint = "")
{
    public bool Divider => Rest.Length > 0 && OwnForce is null && OwnParty is null;
}

// What compact mode shows (#131: moved out of MainWindow, which draws it): your row (the card's character, value, cubes
// and state), then the other members' characters online in your rooms (CompactStrip.Mates), the players of one party or
// force in the game together, then a short note when needed. What the player turned off (StripOptions) is left out, but
// never the word for a value that is not live nor the note about what is wrong.
public static class CompactCard
{
    public static CompactView Show(CardFacts card, CardShown shown, ConnectionFacts connection, StripOptions? wanted = null)
    {
        var options = wanted ?? StripOptions.Default; var whose = options.Whose(card.Rooms);
        // A run that is not shown needs no cubes of its own, and the card's then need not name their cost.
        if (!options.Run || !options.Cubes) shown = shown with { Run = options.Run ? shown.Run : null, RunCubes = null };
        var (mates, more, own) = card.Connected ? CompactStrip.Mates(card.Snapshots, card.AccountId, card.ServerNow, card.PerCube, whose: whose, stale: options.Stale) : ([], 0, Band.None);
        // Your force and party come first (GameBands.Arrange): your row goes into their frames, which
        // take the divider's place, and the rest follow.
        var rest = GameBands.Nest(mates.Select(m => (Row(m, card), m.Band)).ToArray());
        var force = rest is [{ Kind: "force", Yours: true } leading, ..] ? leading : null;
        if (force is not null) rest = rest[1..];
        var inForce = force?.Children ?? [];
        var party = (force is null ? rest : inForce) is [{ Kind: "party", Yours: true } first, ..] ? first : null;
        if (party is not null) { if (force is null) rest = rest[1..]; else inForce = inForce[1..]; }
        var (note, hint) = Note(card, connection, mates.Length, more, whose);
        return new(card.Connected && card.Character is { } character ? character.CharacterName : shown.Title,
            // With a run on screen that costs something else, each count names its cost, as on the card.
            !card.Connected || !options.Cubes || shown.Value is not { } value ? "" : shown.RunCubes is null ? Localizer.Tn(value / card.PerCube, "{0} cube", "{0} cubes") : Localizer.Tn(value / card.PerCube, "{0} cube at {1}", "{0} cubes at {1}", card.PerCube),
            // A value that is not live says so in a word under the cubes, the card's own (saved, stale, offline, not
            // saved…), so it never looks live. Without a pairing there is no value to name.
            shown.Live || !card.Paired ? "" : shown.State.ToLower(Localizer.Culture),
            Localizer.T("{0} · {1} · double-click for the full card", shown.Title, shown.State) + GameBands.Hint(own),
            options.Tick && card.Connected && shown.Clock is { Full: false, Next: { } next } clock ? new("+" + clock.Tick, Times.Hours(next - card.Now)) : null, OdyleClock.Level(card.Connected ? shown.Clock : null, card.Now),
            shown.Run is { } run && run.StartsAt > card.ServerNow ? new(Localizer.T("RUN"), Times.Countdown(run.StartsAt - card.ServerNow) + (shown.RunCubes is { } cubes ? " · " + RunChip.CubesLine(cubes, card.Character?.Id) : "")) : null,
            party, force, inForce, rest,
            note, hint);
    }
    // One note at a time: what is wrong, how many more are online, or why nobody is listed. Nobody else online needs none:
    // your pill alone says it. An empty party says why, once the rooms are read.
    static (string Text, string Hint) Note(CardFacts card, ConnectionFacts connection, int listed, int more, string whose)
    {
        if (Trouble(card, connection) is { Length: > 0 } trouble) return (trouble, connection.Fault is { } fault && trouble == fault.Text ? fault.Help : "");
        if (more > 0) return (Localizer.T("+{0} more online", more), "");
        if (listed > 0) return ("", "");
        if (card.Rooms.Length == 0) return (Localizer.T("No rooms yet · create or join one on the dashboard."), "");
        if (whose != StripOptions.Party || card.Snapshots.Length == 0) return ("", "");
        return GameBands.Own(card.Snapshots, card.AccountId, card.ServerNow) is { Party.Length: > 0 } ? (Localizer.T("Nobody else of your party is online in your rooms."), "")
            : (Localizer.T("Odyle knows of no party of yours in the game."), Localizer.T("The game tells it when a party forms or changes. Everyone in your rooms again: Settings → Window → What compact mode shows."));
    }
    static CompactRow Row(CompactStrip.Mate m, CardFacts card) => new(m.Name, m.Value.ToString("N0", Localizer.Culture), Localizer.Tn(m.Cubes, "{0} cube", "{0} cubes"), m.Live,
        PartyCard.MateHint(m.Player, m.Live) + (Places.Line(m.Location, card.Maps, card.Now) is { Length: > 0 } place ? " · " + place : "") + GameBands.Hint(m.Band), m.Band);

    // What keeps compact mode from being up to date, "" when nothing does. Pairing is only asked for when there
    // is none: a saved one is tried again by itself, and the note counts down to it as the card's footer does.
    public static string Trouble(CardFacts card, ConnectionFacts connection)
    {
        if (!card.Connected)
        {
            if (connection.RetryAt is not { } at) return Localizer.T("Open settings to pair with the dashboard.");
            var retry = connection.RetryBusy ? Localizer.T("Server busy · retrying in {0}.", Localizer.Wait(at - card.Now)) : Localizer.T("Offline · retrying in {0}.", Localizer.Wait(at - card.Now));
            return connection.ReadHere ? retry + "\n" + Localizer.T("Read here, sent when the server is back.") : retry;
        }
        if (card.AccountId.Length == 0) return Localizer.T("Connecting to your account…");
        if (connection.ReaderPaused) return Localizer.T("Paused by the server");
        if (connection.BusyUntil > card.Now) return Localizer.T("Server busy · retrying in {0}.", Localizer.Wait(connection.BusyUntil - card.Now));
        return connection.NeedsReconnect ? Localizer.T("Server unavailable · reconnecting.") : connection.Fault?.Text ?? "";
    }
}
