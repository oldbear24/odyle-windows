using static Odyle.Core.Localizer;

namespace Odyle.Core;
// Where the way from the game to the party stopped (#130): its steps in order, what each is like, when it last worked and
// what helps, for Settings → Troubleshooting, the reader tile's tooltip and Copy diagnostics, and one warning after an
// interruption that lasts. Nothing here asks Windows, the capture or the server: the window passes what it knows.
//
// Works: fine. Waits: nothing is wrong, but it cannot work yet (the game is closed, a step before it does not work).
// Fails: it should work and does not. Off: turned off, by the player or the server's operators, or not paired yet.
public enum StepKind { Capture, Game, Character, Reading, Server, Realtime }
public enum StepState { Works, Waits, Fails, Off }

// The reader and Npcap. Broken: every interface failed; the capture keeps trying.
public enum CaptureFact { Stopped, Unpaired, Paused, Starting, Works, NoNpcap, Restricted, NoLibrary, NoAdapter, Broken }
// The character the game plays. Silent: the game loaded a character long ago and does not say which (ReaderAttribution.Unnamed).
public enum CharacterFact { Unknown, Loading, Named, Silent, Unsupported }
// The server. Refused: it answered the last reading with a refusal, Outdated: because it no longer takes this adapter.
public enum ServerFact { Unpaired, Connecting, Works, Busy, Unreachable, Outdated, Refused }

// What the app knows at one moment.
public sealed record ReaderFacts
{
    public CaptureFact Capture { get; init; }
    // The interfaces being read; the one that delivered the game's data last is not among them.
    public int Adapters { get; init; }
    public bool GameAdapterDown { get; init; }
    // The game's connection is in the PC's connection table; when it is not, why (MissingConnection).
    public bool Connected { get; init; }
    public bool TwoClients { get; init; }
    public MissingConnection Missing { get; init; } = MissingConnection.Unknown;
    // The game's process runs. Only looked for while something fails.
    public bool GameRuns { get; init; }
    // Counted since the reader started: the game's segments with data, and the frames read from them (StreamCounters).
    public long Segments { get; init; }
    public long Frames { get; init; }
    public CharacterFact Character { get; init; }
    public string CharacterName { get; init; } = "";
    // The last reading: when the game said it last, and since when it is that value.
    public int? Total { get; init; }
    public DateTimeOffset ReadAt { get; init; }
    public DateTimeOffset ChangedAt { get; init; }
    public bool NoOdyle { get; init; }
    public ServerFact Server { get; init; }
    public string Refusal { get; init; } = "";
    public bool UpdateReady { get; init; }
    public bool Realtime { get; init; }
    // The warning: the account's tray channel, its quiet hours, and whether the player was shown the problem already.
    public bool Tray { get; init; } = true;
    public bool Quiet { get; init; }
    public bool Shown { get; init; }
}

// One step as it is now. Text says how it is and Help what helps, in the player's words; both are made when they are read.
public sealed class ReaderStep
{
    private readonly ReaderFacts facts;
    private readonly DateTimeOffset now;
    private readonly GameFact game;
    internal ReaderStep(StepKind kind, StepState state, ReaderFacts facts, DateTimeOffset now, GameFact game, DateTimeOffset? lastWorked) { Kind = kind; State = state; this.facts = facts; this.now = now; this.game = game; LastWorked = lastWorked; }
    public StepKind Kind { get; }
    public StepState State { get; }
    // When it worked last, null when it has not since Odyle started.
    public DateTimeOffset? LastWorked { get; }
    // A step that only waits for the one before it.
    public bool Held { get; init; }
    public string Name => Kind switch
    {
        StepKind.Capture => T("Network reading"), StepKind.Game => T("Game"), StepKind.Character => T("Character"),
        StepKind.Reading => T("Last reading"), StepKind.Server => T("Server"), _ => T("Live updates"),
    };
    public string Text => Said.Text;
    public string Help => Said.Help;
    // The text where the step's name does not stand beside it (a tooltip).
    public string Alone => Kind == StepKind.Realtime ? Name + ": " + Text : Text;
    // The text with when it last worked, for a step that does not.
    public string Line => State != StepState.Works && Kind != StepKind.Reading && LastWorked is { } at ? Text + " · " + T("last worked at {0}", Clock(at, now)) : Text;
    // The whole step in one breath, for screen readers.
    public string Spoken => $"{Name}: {Line}." + (Help.Length > 0 ? " " + Help : "");
    // "14:05" today, "Thu 14:05" on another day of the week, "3 Dec 14:05" before that.
    internal static string Clock(DateTimeOffset at, DateTimeOffset now)
    {
        var (day, today) = (at.ToLocalTime().DateTime, now.ToLocalTime().Date);
        return day.ToString(day.Date == today ? "HH:mm" : today - day.Date < TimeSpan.FromDays(7) && day.Date < today ? "ddd HH:mm" : Language == "cs" ? "d. M. HH:mm" : "d MMM HH:mm", Culture);
    }
    private (string Text, string Help) Said => Held ? (T("Waiting for the step above"), "") : Kind switch
    {
        StepKind.Capture => facts.Capture switch
        {
            CaptureFact.Works when facts.GameAdapterDown && facts.Connected => (T("The network adapter the game uses cannot be read"), T("Odyle keeps trying. If it lasts, restart Odyle.")),
            CaptureFact.Works => (Tn(facts.Adapters, "Reads {0} network adapter", "Reads {0} network adapters"), ""),
            CaptureFact.Starting => (T("Starting…"), ""),
            CaptureFact.Stopped => (T("The reader is stopped"), T("Start it with the reader tile on the card.")),
            CaptureFact.Unpaired => (T("Off until Odyle is paired"), ""),
            CaptureFact.Paused => (T("Paused by the server's operators"), T("It goes on by itself once they allow it.")),
            CaptureFact.NoNpcap => (T("Npcap is not installed"), T("Install Npcap; reading then starts by itself.")),
            CaptureFact.Restricted => (T("Npcap lets only administrators read"), T("Reinstall Npcap without “Restrict Npcap driver's access to Administrators only”.")),
            CaptureFact.NoLibrary => (T("Npcap does not work"), T("Reinstall Npcap; reading then starts by itself.")),
            CaptureFact.NoAdapter => (T("Npcap shows no network adapter"), T("Restart the PC. If that does not help, reinstall Npcap.")),
            _ => (T("No network adapter can be read"), T("Check that the PC is online. If it is, restart Odyle.")),
        },
        StepKind.Game => game switch
        {
            GameFact.Comes => (T("Its data comes in"), ""),
            GameFact.First => (T("Waiting for its first data"), ""),
            GameFact.Two => (T("Two games are running"), T("Close one; Odyle reads one at a time.")),
            GameFact.Program => (T("The game's connection runs through {0}", facts.Missing.Program), T("Turn off the accelerator or proxy for AION2.")),
            GameFact.Silent => (T("Nothing comes from the game"), T("If the game lost its connection, log in again.")),
            GameFact.Unseen => (T("Odyle does not see the game's data"), T("Turn off the VPN or accelerator, or restart the game.")),
            GameFact.Unreadable => (T("The game's data cannot be read"), T("Restart the game. After a game update, wait for a new Odyle.")),
            GameFact.Outside => (T("The game runs, but no character is in the world"), T("Log into a character. If you are already playing, log in again.")),
            _ => (T("Waiting for the game"), T("Start the game and log into a character.")),
        },
        StepKind.Character => facts.Character switch
        {
            CharacterFact.Named => (facts.CharacterName, ""),
            CharacterFact.Loading => (T("The game is loading"), ""),
            CharacterFact.Silent => (T("The game does not say which character you play"), T("A teleport, a channel change or a new login helps.")),
            CharacterFact.Unsupported => (T("The server of {0} is not supported yet", facts.CharacterName), T("Its Odyle is not saved until an update adds the server.")),
            _ => (T("The game has not said yet which one you play"), T("It does after a teleport, a channel change or a login.")),
        },
        StepKind.Reading => facts switch
        {
            { Total: { } total } when State == StepState.Works && now - facts.ChangedAt >= ReaderWatch.UnchangedAfter => (T("{0:N0} Odyle · no change since {1}, the reader works", total, Clock(facts.ChangedAt, now)), ""),
            { Total: { } total } => (T("{0:N0} Odyle at {1}", total, Clock(facts.ReadAt, now)), ""),
            { NoOdyle: true } => (T("This character has no Odyle yet"), T("It may unlock at level 22.")),
            _ => (T("None yet"), T("It comes with the next login or change of Odyle.")),
        },
        StepKind.Server => facts.Server switch
        {
            ServerFact.Works => (T("Answers"), ""),
            ServerFact.Unpaired => (T("Not paired"), T("Pair Odyle at the top of these settings.")),
            ServerFact.Connecting => (T("Connecting…"), ""),
            ServerFact.Busy => (T("Busy; Odyle waits for a moment"), T("It goes on by itself.")),
            ServerFact.Outdated => (T("The server takes no readings from this version of Odyle"), facts.UpdateReady ? T("Restart Odyle; that installs the new version.") : T("Odyle needs an update and looks for one every hour.")),
            ServerFact.Refused => (T("The server refused the reading: {0}", facts.Refusal.TrimEnd('.')), T("Odyle tries again every minute.")),
            _ => (T("The server does not answer"), T("Check your internet connection. Odyle keeps trying, and your pairing stays.")),
        },
        _ => State switch
        {
            StepState.Works => (T("Connected"), ""),
            StepState.Waits => (T("Connecting…"), ""),
            _ => (T("Not connected; changes come every 15 seconds"), T("Odyle reconnects by itself.")),
        },
    };
}
// The game's step in detail. Silent: its data came and stopped; Unseen: its connection is there and never brought any;
// Unreadable: data comes, but no frame can be read from it; Outside: it runs without the connection of a character.
internal enum GameFact { Closed, Outside, First, Comes, Two, Program, Silent, Unseen, Unreadable }

// Follows the steps, once a second. Every "how long" goes by Moments (now); clock is the time of day, only for what is shown.
public sealed class ReaderWatch
{
    // The game sends something every few seconds; 20 without a readable frame mark a reading stale too.
    public static readonly TimeSpan SilentAfter = TimeSpan.FromSeconds(20);
    // A connection just made, and one of the live updates, which the server closes every few minutes, get a minute.
    public static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(1), RealtimeAfter = TimeSpan.FromMinutes(1);
    // A value this old says that it has not changed, not when it was read.
    public static readonly TimeSpan UnchangedAfter = TimeSpan.FromMinutes(10);
    // An interruption is told once it lasted this long, and is over once everything worked for Settled: a server that
    // answers now and then is one interruption, not many.
    public static readonly TimeSpan WarnAfter = TimeSpan.FromMinutes(5), Settled = TimeSpan.FromMinutes(1);
    // Followed every second: after a longer pause the PC slept, and what was measured before it says nothing.
    public static readonly TimeSpan Slept = TimeSpan.FromSeconds(30);

    private readonly TimeSpan warnAfter;
    private readonly DateTimeOffset?[] worked = new DateTimeOffset?[6];
    private TimeSpan? last, connectedAt, frameAt, segmentAt, realtimeDownAt, failingSince, fineSince;
    private long frames, segments;
    private bool told;
    private DateTimeOffset failingAt;
    public ReaderWatch(TimeSpan? warnAfter = null) => this.warnAfter = warnAfter ?? WarnAfter;

    public IReadOnlyList<ReaderStep> Steps { get; private set; } = [];
    // The first step that does not work, and the first whose failure keeps readings from being made or saved: without the
    // live updates Odyle goes on, so they are never warned of.
    public ReaderStep? Failing => Steps.FirstOrDefault(s => s.State == StepState.Fails);
    public ReaderStep? Interrupted => Steps.FirstOrDefault(s => s.State == StepState.Fails && s.Kind != StepKind.Realtime);
    // How long ago the last whole frame of the game came; null when none did since Odyle started.
    public TimeSpan? SinceFrame(TimeSpan now) => frameAt is { } at ? now - at : null;

    // The steps from what the app knows now. Answers the step to warn of when an interruption has lasted long enough and
    // was not told yet, else null.
    public ReaderStep? Follow(ReaderFacts facts, TimeSpan now, DateTimeOffset clock)
    {
        var slept = last is { } before && now - before > Slept; last = now;
        // Counters that went back belong to a reader started again.
        if (facts.Frames > frames) frameAt = now;
        if (facts.Segments > segments) segmentAt = now;
        frames = facts.Frames; segments = facts.Segments;
        if (!facts.Connected) connectedAt = null; else if (connectedAt is null || slept) connectedAt = now;
        if (facts.Realtime || NoServer(facts)) realtimeDownAt = null; else if (realtimeDownAt is null || slept) realtimeDownAt = now;
        Steps = Look(facts, now, clock);
        if (slept) { failingSince = null; fineSince = null; }
        return Warn(facts, now, clock);
    }
    private ReaderStep[] Look(ReaderFacts facts, TimeSpan now, DateTimeOffset clock)
    {
        var steps = new ReaderStep[6]; var game = Game(facts, now);
        void Add(StepKind kind, StepState state, bool held = false)
        {
            if (state == StepState.Works) worked[(int)kind] = clock;
            steps[(int)kind] = new ReaderStep(kind, state, facts, clock, game, worked[(int)kind]) { Held = held };
        }
        var capture = facts.Capture switch
        {
            CaptureFact.Works => facts.GameAdapterDown && facts.Connected ? StepState.Fails : StepState.Works,
            CaptureFact.Starting => StepState.Waits,
            CaptureFact.Stopped or CaptureFact.Unpaired or CaptureFact.Paused => StepState.Off,
            _ => StepState.Fails,
        };
        Add(StepKind.Capture, capture);
        var comes = capture == StepState.Works && game == GameFact.Comes;
        Add(StepKind.Game, capture != StepState.Works ? StepState.Waits : comes ? StepState.Works : game is GameFact.Closed or GameFact.Outside or GameFact.First ? StepState.Waits : StepState.Fails, held: capture != StepState.Works);
        Add(StepKind.Character, !comes ? StepState.Waits : facts.Character switch { CharacterFact.Named => StepState.Works, CharacterFact.Silent or CharacterFact.Unsupported => StepState.Fails, _ => StepState.Waits }, held: !comes);
        Add(StepKind.Reading, comes && (facts.Total is not null || facts.NoOdyle) ? StepState.Works : StepState.Waits, held: !comes && facts.Total is null);
        var server = facts.Server switch { ServerFact.Works => StepState.Works, ServerFact.Unpaired => StepState.Off, ServerFact.Connecting or ServerFact.Busy => StepState.Waits, _ => StepState.Fails };
        Add(StepKind.Server, server);
        Add(StepKind.Realtime, facts.Realtime ? StepState.Works : NoServer(facts) || now - realtimeDownAt < RealtimeAfter ? StepState.Waits : StepState.Fails, held: !facts.Realtime && NoServer(facts));
        return steps;
    }
    // Without the server the live updates cannot come either; their own minute starts once it answers.
    private static bool NoServer(ReaderFacts facts) => facts.Server is ServerFact.Unpaired or ServerFact.Connecting or ServerFact.Unreachable;
    private GameFact Game(ReaderFacts facts, TimeSpan now)
    {
        if (facts.TwoClients) return GameFact.Two;
        if (connectedAt is not { } since) return facts.Missing.Program.Length > 0 ? GameFact.Program : facts.Missing.Elsewhere ? GameFact.Outside : GameFact.Closed;
        var data = segmentAt is { } segment && segment >= since;
        if (frameAt is { } frame && frame >= since) return now - frame <= SilentAfter ? GameFact.Comes : data && now - segmentAt <= SilentAfter ? GameFact.Unreadable : GameFact.Silent;
        return now - since <= FirstAfter ? GameFact.First : data ? GameFact.Unreadable : GameFact.Unseen;
    }
    private ReaderStep? Warn(ReaderFacts facts, TimeSpan now, DateTimeOffset clock)
    {
        // Stopped, paused or never paired: nothing is expected to work, so nothing is interrupted.
        var failing = facts.Capture is CaptureFact.Stopped or CaptureFact.Unpaired or CaptureFact.Paused || facts.Server == ServerFact.Unpaired ? null : Interrupted;
        if (failing is null) { fineSince ??= now; if (now - fineSince >= Settled) { failingSince = null; told = false; } }
        else fineSince = null;
        // Without the game nobody waits for a reading: the time starts over when it runs again.
        if (!facts.GameRuns) failingSince = null;
        else if (failing is not null && failingSince is null) { failingSince = now; failingAt = clock; }
        if (failing is null || told || failingSince is not { } since || now - since < warnAfter) return null;
        // The player looks at it already: that is as good as told. Quiet hours and a tray turned off only hold it back.
        if (facts.Shown) { told = true; return null; }
        if (!facts.Tray || facts.Quiet) return null;
        told = true; return failing;
    }
    // The warning's title and text: what does not work, since when, and what helps.
    public (string Title, string Text) Notice(ReaderStep step, DateTimeOffset now) =>
        (step.Kind is StepKind.Capture or StepKind.Game ? T("Odyle cannot read the game") : T("Your Odyle is not being saved"),
         step.Text + " · " + T("since {0}", ReaderStep.Clock(step.LastWorked ?? failingAt, now)) + ".\n" + step.Help);
}
