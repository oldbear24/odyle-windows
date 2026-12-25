using Odyle.Core;

// Where reading stops (ReaderWatch, #130): the steps from the game to the party, unchanged Odyle that is fine, the one
// warning after an interruption that lasts, and the counters of the report (#134). Time is the checks' own.
static class WatchChecks
{
    static readonly DateTimeOffset Noon = new(new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Local));
    // The app as it plays: ticks once a second, the game sending a frame with every tick while Sends is set.
    sealed class Evening
    {
        public readonly ReaderWatch Watch = new();
        public ReaderFacts Facts = new()
        {
            Capture = CaptureFact.Works, Adapters = 3, Connected = true, GameRuns = true, Character = CharacterFact.Named, CharacterName = "TestHero",
            Total = 825, ReadAt = Noon, ChangedAt = Noon, Server = ServerFact.Works, Realtime = true,
        };
        public bool Sends = true, Readable = true;
        public readonly List<(int At, string Title, string Text)> Told = [];
        public TimeSpan Time = TimeSpan.FromHours(30);
        public int Seconds;
        public DateTimeOffset Clock => Noon.AddSeconds(Seconds);
        public Evening Play(double minutes) { for (var i = 0; i < minutes * 60; i++) Tick(1); return this; }
        public void Tick(int seconds)
        {
            Seconds += seconds; Time += TimeSpan.FromSeconds(seconds);
            if (Sends && Facts.Connected && Facts.Capture == CaptureFact.Works) Facts = Facts with { Segments = Facts.Segments + 2, Frames = Facts.Frames + (Readable ? 5 : 0) };
            if (Watch.Follow(Facts, Time, Clock) is { } step) { var (title, text) = Watch.Notice(step, Clock); Told.Add((Seconds, title, text)); }
        }
        // The game's process and connection come and go together.
        public void Game(bool runs) => Facts = Facts with { Connected = runs, GameRuns = runs };
        public ReaderStep Step(StepKind kind) => Watch.Steps[(int)kind];
        public string Is(StepKind kind) => $"{Step(kind).State}: {Step(kind).Line}";
        public string All => string.Join(" / ", Watch.Steps.Select(s => s.Kind + " " + s.State));
        public string Said => string.Join(" | ", Told.Select(t => $"{t.At}: {t.Title}: {t.Text}"));
    }
    const string Fine = "Capture Works / Game Works / Character Works / Reading Works / Server Works / Realtime Works";
    public static void Run()
    {
        Localizer.Use("en"); Unchanged(); Refused(); Patched(); Since(); Soon(); Partly(); Steps(); Missing(); Adapters(); Unnamed(); Server(); Outdated(); Realtime(); Interruptions(); Held(); Sleep(); Silence(); Texts();
        Counted(); Report();
        Console.WriteLine("The steps of a reading, the one warning of an interruption, unchanged Odyle and the reader's counters passed.");
    }
    // Hours without a change while the game's data comes in: normal, said so, and never warned of.
    static void Unchanged()
    {
        var e = new Evening(); e.Play(1);
        Check(e.All == Fine && e.Watch.Failing is null, "everything works: " + e.All);
        Check(e.Step(StepKind.Reading).Text == "825 Odyle at 12:00", "a fresh reading says when it was read: " + e.Step(StepKind.Reading).Text);
        e.Play(10); Check(e.Step(StepKind.Reading).Text == "825 Odyle · no change since 12:00, the reader works", "one that did not change is fine: " + e.Step(StepKind.Reading).Text);
        // The game repeats the same value after a teleport: still unchanged since noon.
        e.Facts = e.Facts with { ReadAt = e.Clock }; e.Tick(1); Check(e.Step(StepKind.Reading).Text == "825 Odyle · no change since 12:00, the reader works", "the same value said again is no change: " + e.Step(StepKind.Reading).Text); e.Play(7 * 60);
        Check(e.Told.Count == 0 && e.All == Fine && e.Step(StepKind.Reading).Text == "825 Odyle · no change since 12:00, the reader works", "after seven hours too: " + e.All + e.Said);
        e.Play(12 * 60); Check(e.Step(StepKind.Reading).Text == "825 Odyle · no change since yesterday 12:00, the reader works", "the next day it says so: " + e.Step(StepKind.Reading).Text);
        e.Play(2 * 24 * 60); Check(e.Step(StepKind.Reading).Text == "825 Odyle · no change since 25 Dec 12:00, the reader works", "later it has a date: " + e.Step(StepKind.Reading).Text);
        // The same silence of the value without the game's data is not fine.
        e.Sends = false; e.Play(1);
        Check(e.Step(StepKind.Game).State == StepState.Fails && !e.Step(StepKind.Reading).Text.Contains("the reader works"), "without the game's data nothing says that the reader works: " + e.Is(StepKind.Reading));
    }
    // The order, and what waits for what.
    static void Steps()
    {
        var e = new Evening(); e.Play(1);
        Check(e.Watch.Steps.Select(s => s.Name).SequenceEqual(["Network reading", "Game", "Character", "Last reading", "Server", "Live updates"]), "the steps come in order");
        e.Facts = e.Facts with { Capture = CaptureFact.Broken, Server = ServerFact.Unreachable, Realtime = false }; e.Play(2);
        Check(e.All == "Capture Fails / Game Waits / Character Waits / Reading Waits / Server Fails / Realtime Waits", "what comes after a step that does not work waits: " + e.All);
        Check(e.Watch.Failing!.Kind == StepKind.Capture && e.Is(StepKind.Game) == "Waits: Waiting for the step above · last worked at 12:01", "the first one is named, the others say when they worked: " + e.Is(StepKind.Game));
        Check(e.Step(StepKind.Game).Spoken == "Game: Waiting for the step above · last worked at 12:01." && e.Step(StepKind.Capture).Spoken == "Network reading: No network adapter can be read · last worked at 12:01. Check that the PC is online. If it is, restart Odyle.", "a screen reader hears the whole step: " + e.Step(StepKind.Capture).Spoken);
        // The game closed: nothing fails.
        e = new Evening(); e.Play(1); e.Game(false); e.Play(30);
        Check(e.Watch.Failing is null && e.Is(StepKind.Game) == "Waits: Waiting for the game · last worked at 12:01" && e.Is(StepKind.Reading) == "Waits: 825 Odyle at 12:00", "a closed game is no failure: " + e.All);
        // At the character selection the game holds other connections.
        e.Facts = e.Facts with { GameRuns = true, Missing = new(true, "", [7000, 7001]) }; e.Play(60);
        Check(e.Told.Count == 0 && e.Step(StepKind.Game).State == StepState.Waits && e.Step(StepKind.Game).Text == "The game runs, but no character is in the world", "an hour at the character selection neither: " + e.Is(StepKind.Game));
        // Another program holds its connection.
        e.Facts = e.Facts with { Missing = new(true, "ExitLag") }; e.Play(6);
        Check(e.Told.Count == 1 && e.Told[0].Text.StartsWith("The game's connection runs through ExitLag · since 13:31.", StringComparison.Ordinal), "a proxy hides the game, since it does, not since the game was last read: " + e.Said);
        // Two clients.
        e = new Evening(); e.Play(1); e.Facts = e.Facts with { TwoClients = true }; e.Play(1);
        Check(e.Step(StepKind.Game).State == StepState.Fails && e.Step(StepKind.Game).Text == "Two games are running", "two games: " + e.Is(StepKind.Game));
        // Nothing read yet, joined in the middle of the game, and a character without Odyle.
        e = new Evening(); e.Facts = e.Facts with { Total = null, ReadHere = false, Character = CharacterFact.Unknown }; e.Play(90);
        Check(e.Told.Count == 0 && e.Watch.Failing is null && e.Is(StepKind.Character) == "Waits: The game has not said yet which one you play" && e.Is(StepKind.Reading) == "Waits: None yet", "started in the middle of the game: " + e.Is(StepKind.Character));
        e.Facts = e.Facts with { NoOdyle = true, ReadHere = true, Character = CharacterFact.Named }; e.Tick(1);
        Check(e.Is(StepKind.Reading) == "Works: This character has no Odyle yet", "a character without Odyle: " + e.Is(StepKind.Reading));
    }
    static void Missing()
    {
        var e = new Evening { Facts = new() { Capture = CaptureFact.NoNpcap, Server = ServerFact.Works, Realtime = true, GameRuns = false } }; e.Play(60);
        Check(e.Told.Count == 0 && e.Is(StepKind.Capture) == "Fails: Npcap is not installed" && e.Step(StepKind.Capture).Help == "Install Npcap; reading then starts by itself.", "without Npcap and without the game nobody is warned: " + e.Said);
        e.Facts = e.Facts with { GameRuns = true }; e.Play(0.9); Check(e.Told.Count == 0, "nor at once when the game starts: " + e.Said);
        e.Play(120); Check(e.Told.Count == 1 && e.Told[0].At is >= 3660 and <= 3662 && e.Told[0].Title == "Odyle cannot read the game" && e.Told[0].Text == "Npcap is not installed · since 13:00.\nInstall Npcap; reading then starts by itself.", "a minute later, once: only the player can install it: " + e.Said);
        foreach (var (fact, text) in new[] { (CaptureFact.Restricted, "Npcap lets only administrators read"), (CaptureFact.NoLibrary, "Npcap does not work"), (CaptureFact.NoAdapter, "Npcap shows no network adapter") })
        {
            e.Facts = e.Facts with { Capture = fact }; e.Tick(1); Check(e.Step(StepKind.Capture).State == StepState.Fails && e.Step(StepKind.Capture).Text == text, fact + ": " + e.Is(StepKind.Capture));
        }
    }
    // Every adapter fails, or only the one the game uses, and comes back.
    static void Adapters()
    {
        var e = new Evening(); e.Play(10); e.Facts = e.Facts with { Capture = CaptureFact.Broken, Adapters = 0, Connected = false }; e.Play(3);
        Check(e.Watch.Failing?.Text == "No network adapter can be read" && e.Told.Count == 0, "every adapter lost: " + e.All);
        e.Facts = e.Facts with { Capture = CaptureFact.Works, Adapters = 3, Connected = true }; e.Play(10);
        Check(e.All == Fine && e.Told.Count == 0, "back within three minutes, nothing was told: " + e.All + e.Said);
        e.Facts = e.Facts with { GameAdapterDown = true, Adapters = 2 }; e.Sends = false; e.Play(6);
        Check(e.Watch.Failing?.Text == "The network adapter the game uses cannot be read" && e.Told.Count == 1, "the game's adapter alone is one too: " + e.All);
        e.Facts = e.Facts with { GameAdapterDown = false }; e.Sends = true; e.Play(2); Check(e.All == Fine && e.Step(StepKind.Capture).Text == "Reads 2 network adapters", "and is back: " + e.All);
        // Its adapter is gone with the game: nothing to miss.
        e.Game(false); e.Facts = e.Facts with { GameAdapterDown = true }; e.Tick(1); Check(e.Watch.Failing is null, "an adapter the closed game used is not missed: " + e.All);
    }
    static void Unnamed()
    {
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { Character = CharacterFact.Loading }; e.Play(2);
        Check(e.Told.Count == 0 && e.Is(StepKind.Character).StartsWith("Waits: The game is loading", StringComparison.Ordinal), "a loading screen: " + e.Is(StepKind.Character));
        e.Facts = e.Facts with { Character = CharacterFact.Silent }; e.Play(6);
        Check(e.Told is [{ Title: "Your Odyle is not being saved", Text: "The game does not say which character you play · since 12:03.\nA teleport, a channel change or a new login helps. After a game update, wait for a new Odyle." }], "a character the game does not name: " + e.Said);
        e.Facts = e.Facts with { Character = CharacterFact.Unsupported }; e.Tick(1); Check(e.Watch.Failing?.Text == "The server of TestHero is not supported yet", "a server the app does not know: " + e.Is(StepKind.Character));
    }
    // A timeout now and then is nothing; a server that is gone is told once, and again only after it was back.
    static void Server()
    {
        var e = new Evening(); e.Play(5);
        for (var i = 0; i < 20; i++) { e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(0.5); e.Facts = e.Facts with { Server = ServerFact.Works }; e.Play(2); }
        Check(e.Told.Count == 0, "single timeouts are never told: " + e.Said);
        // Three and a half minutes, the longest of three weeks of play.
        e.Facts = e.Facts with { Server = ServerFact.Unreachable, Realtime = false }; e.Play(3.5); e.Facts = e.Facts with { Server = ServerFact.Works, Realtime = true }; e.Play(5);
        Check(e.Told.Count == 0, "nor an outage of three and a half minutes: " + e.Said);
        var from = e.Seconds; e.Facts = e.Facts with { Server = ServerFact.Unreachable, Realtime = false }; e.Play(30);
        Check(e.Told.Count == 1 && e.Told[0].At - from is 301 && e.Told[0].Title == "Your Odyle is not being saved" && e.Told[0].Text.Contains("The server does not answer · since 13:0"), "one of half an hour once, after five minutes: " + e.Said);
        Check(e.Step(StepKind.Reading).State == StepState.Works && e.Step(StepKind.Realtime).Held, "the game is still read meanwhile: " + e.All);
        // An answer now and then does not make it a new interruption.
        for (var i = 0; i < 10; i++) { e.Facts = e.Facts with { Server = ServerFact.Works }; e.Play(0.5); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(6); }
        Check(e.Told.Count == 1, "an answer for half a minute does not start another: " + e.Said);
        e.Facts = e.Facts with { Server = ServerFact.Works, Realtime = true }; e.Play(2); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(6);
        Check(e.Told.Count == 2, "after a recovery the next one is told: " + e.Said);
        // A busy server asked to wait; that is no failure.
        e = new Evening(); e.Facts = e.Facts with { Server = ServerFact.Busy }; e.Play(20); Check(e.Told.Count == 0 && e.Step(StepKind.Server).State == StepState.Waits, "a busy server only waits: " + e.Is(StepKind.Server));
        e.Facts = e.Facts with { Server = ServerFact.Refused, Refusal = "Outdated reading." }; e.Tick(1); Check(e.Watch.Failing?.Text == "The server refused the reading: Outdated reading", "a refusal says why: " + e.Is(StepKind.Server));
        // Not paired: nothing is expected.
        e = new Evening(); e.Facts = e.Facts with { Server = ServerFact.Unpaired, Capture = CaptureFact.NoNpcap }; e.Play(20); Check(e.Told.Count == 0 && e.Step(StepKind.Server).State == StepState.Off, "an app never paired is not warned: " + e.Said);
    }
    // The server does not take the character (a 31st one), or has not yet: nothing is saved, whatever else works.
    static void Refused()
    {
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { Character = CharacterFact.Refused, CharacterRefusal = "You can keep up to 30 characters. Delete one you no longer play under My rooms & characters." }; e.Play(6);
        Check(e.Told is [{ Title: "Your Odyle is not being saved", Text: "The server refused this character: You can keep up to 30 characters. Delete one you no longer play under My rooms & characters · since 12:01.\nOdyle tries again after a teleport, a channel change or a login." }], "a refused character: " + e.Said);
        e.Facts = e.Facts with { Character = CharacterFact.Unsaved }; e.Tick(1); Check(e.Watch.Failing is { Kind: StepKind.Character, Text: "The server has not saved this character", Help: "Odyle keeps trying." }, "one that is asked for again: " + e.Is(StepKind.Character));
        e = new Evening(); e.Facts = e.Facts with { Character = CharacterFact.Saving }; e.Tick(1); Check(e.Watch.Failing is null && e.Is(StepKind.Character) == "Waits: TestHero", "one on its way: " + e.Is(StepKind.Character));
    }
    // A game patch: frames come, but the snapshot or the Odyle in it is not found any more.
    static void Patched()
    {
        var e = new Evening(); e.Facts = e.Facts with { Total = null, ReadHere = false, NamedSinceLogin = 2 }; e.Play(60);
        Check(e.Told.Count == 0 && e.Is(StepKind.Reading) == "Waits: None yet", "two names without a reading are nothing yet: " + e.Is(StepKind.Reading));
        e.Facts = e.Facts with { NamedSinceLogin = 3 }; var from = e.Seconds; e.Play(6);
        Check(e.Told is [{ Title: "Odyle cannot read the game" } told] && told.At - from == 301 && told.Text.StartsWith("The game does not say how much Odyle you have · since 13:00.\nAfter a game update, wait for a new Odyle.", StringComparison.Ordinal), "a third is a patch: " + e.Said);
        // The value of the game's last run stays on the card, and says nothing of this one.
        e = new Evening(); e.Facts = e.Facts with { ReadHere = false }; e.Play(60); Check(e.Is(StepKind.Reading) == "Waits: 825 Odyle at 12:00" && e.Step(StepKind.Reading).Help == "The next one comes with a login or a change of Odyle.", "an old value does not say that the reader works: " + e.Is(StepKind.Reading));
        e.Facts = e.Facts with { NamedSinceLogin = 3 }; e.Tick(1); Check(e.Watch.Failing?.Kind == StepKind.Reading, "nor hide a patch: " + e.All);
        // A snapshot in which no Odyle was found: a patch for a character that had some, else perhaps a low level.
        e = new Evening(); e.Facts = e.Facts with { Total = null, ReadHere = false, SnapshotUnread = true, NamedSinceLogin = 30 }; e.Play(60);
        Check(e.Told.Count == 0 && e.Is(StepKind.Reading) == "Waits: The game's data holds no Odyle for this character" && e.Step(StepKind.Reading).Help == "Below level 22 a character has none yet. Otherwise wait for a new Odyle.", "a new character is not warned of: " + e.Is(StepKind.Reading) + e.Said);
        e.Facts = e.Facts with { HadOdyle = true }; e.Tick(1); Check(e.Watch.Failing?.Text == "The game does not say how much Odyle you have", "one that had Odyle is a patch: " + e.Is(StepKind.Reading));
        // Joined in the middle of the game, where 48 loads in a row brought no snapshot.
        e = new Evening(); e.Facts = e.Facts with { Total = null, ReadHere = false, NamedSinceLogin = 0 }; e.Play(300); Check(e.Told.Count == 0 && e.Watch.Failing is null, "a reader started later waits: " + e.Is(StepKind.Reading));
    }
    // Since when: this interruption, not the last time the step happened to work.
    static void Since()
    {
        var e = new Evening(); e.Play(1); e.Game(false); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(3 * 24 * 60); e.Game(true); e.Play(6);
        Check(e.Told is [{ } told] && told.Text.StartsWith("The server does not answer · since 12:01.", StringComparison.Ordinal) && e.Is(StepKind.Server) == "Fails: The server does not answer · last worked on 25 Dec at 12:01", "three days without the game are no interruption, the list still says when it worked: " + e.Said + " / " + e.Is(StepKind.Server));
        Check(e.Clock.Day == 28, "it is three days later");
        // One that began yesterday.
        e = new Evening(); e.Play(11.5 * 60); e.Facts = e.Facts with { Server = ServerFact.Unreachable, Quiet = true }; e.Play(60); e.Facts = e.Facts with { Quiet = false }; e.Tick(1); Check(e.Told is [{ } night] && night.Text.StartsWith("The server does not answer · since yesterday 23:30.", StringComparison.Ordinal), "one from before midnight: " + e.Said);
    }
    // What only the player can end is told after a minute of the game, what mostly passes after five.
    static void Soon()
    {
        foreach (var (facts, soon) in new (Func<ReaderFacts, ReaderFacts>, bool)[]
        {
            (f => f with { Capture = CaptureFact.NoNpcap, Connected = false }, true), (f => f with { Capture = CaptureFact.Restricted, Connected = false }, true), (f => f with { Capture = CaptureFact.NoLibrary, Connected = false }, true), (f => f with { Capture = CaptureFact.NoAdapter, Connected = false }, true), (f => f with { TwoClients = true }, true),
            (f => f with { Capture = CaptureFact.Broken, Connected = false }, false), (f => f with { GameAdapterDown = true }, false), (f => f with { Connected = false, Missing = new(true, "ExitLag") }, false), (f => f with { Character = CharacterFact.Silent }, false), (f => f with { Character = CharacterFact.Refused }, false), (f => f with { Server = ServerFact.Unreachable }, false), (f => f with { Server = ServerFact.Outdated }, false),
        })
        {
            var e = new Evening(); e.Play(2); e.Facts = facts(e.Facts); e.Play(0.95); var early = e.Told.Count; e.Play(0.2); var minute = e.Told.Count; e.Play(3.7); var before = e.Told.Count; e.Play(0.3);
            Check(early == 0 && minute == (soon ? 1 : 0) && before == minute && e.Told.Count == 1, $"{e.Watch.Failing?.Text}: {early}, {minute}, {before}, {e.Told.Count}");
        }
        // A minute of its own, also inside another interruption.
        var two = new Evening(); two.Play(1); two.Facts = two.Facts with { Server = ServerFact.Unreachable }; two.Play(3); two.Facts = two.Facts with { TwoClients = true }; two.Play(0.5); Check(two.Told.Count == 0, "a second game for half a minute: " + two.Said);
        two.Facts = two.Facts with { TwoClients = false }; two.Tick(1); two.Facts = two.Facts with { TwoClients = true }; two.Play(0.9); Check(two.Told.Count == 0, "and again: " + two.Said); two.Play(0.2); Check(two.Told.Count == 1, "a whole minute of it: " + two.Said);
    }
    // One of the game's connections given up while another brings frames.
    static void Partly()
    {
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { GivenUp = true }; e.Play(1);
        Check(e.All == "Capture Works / Game Fails / Character Works / Reading Works / Server Works / Realtime Works" && e.Watch.Failing is { Text: "Part of the game's data cannot be read", Help: "Restart the game. After a game update, wait for a new Odyle." }, "a connection given up: " + e.All + e.Is(StepKind.Game));
        e.Facts = e.Facts with { Server = ServerFact.Trouble, GivenUp = false }; e.Tick(1); Check(e.Watch.Failing is { Text: "The server has a problem", Help: "Odyle keeps trying." } && e.Step(StepKind.Realtime).State == StepState.Works, "a server that answers with an error: " + e.Is(StepKind.Server));
        e.Facts = e.Facts with { Realtime = false }; e.Play(5); Check(e.Step(StepKind.Realtime).Held, "takes the live updates with it: " + e.Is(StepKind.Realtime));
    }
    static void Outdated()
    {
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { Server = ServerFact.Outdated }; e.Play(6);
        Check(e.Told is [{ Text: "The server takes no readings from this version of Odyle · since 12:01.\nOdyle needs an update and looks for one every hour." }], "a rejected adapter: " + e.Said);
        e.Facts = e.Facts with { UpdateReady = true }; e.Tick(1); Check(e.Watch.Failing!.Help == "Restart Odyle; that installs the new version.", "with the update downloaded a restart helps: " + e.Watch.Failing!.Help);
    }
    // The server closes the live updates every few minutes, and Odyle goes on without them.
    static void Realtime()
    {
        var e = new Evening(); e.Play(5); e.Facts = e.Facts with { Realtime = false }; e.Play(0.5);
        Check(e.Watch.Failing is null && e.Step(StepKind.Realtime).State == StepState.Waits, "a moment without live updates is not a failure: " + e.All);
        e.Play(60); Check(e.Watch.Failing is { Kind: StepKind.Realtime, Text: "Not connected; changes come every 15 seconds" } && e.Told.Count == 0, "an hour is, but nobody is warned: " + e.All + e.Said);
        e.Facts = e.Facts with { Realtime = true }; e.Tick(1); Check(e.All == Fine, "back: " + e.All);
        // After an outage of the server they get their minute again.
        e.Facts = e.Facts with { Realtime = false, Server = ServerFact.Unreachable }; e.Play(3); e.Facts = e.Facts with { Server = ServerFact.Works }; e.Play(0.5); Check(e.Watch.Failing is null, "their minute starts once the server answers: " + e.All);
    }
    static void Interruptions()
    {
        // The game closes in the middle of one, and comes back with it.
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(4); e.Game(false); e.Play(120);
        Check(e.Told.Count == 0, "a closed game ends the counting: " + e.Said);
        e.Game(true); var from = e.Seconds; e.Play(4); Check(e.Told.Count == 0, "the time starts over with the game: " + e.Said);
        e.Play(2); Check(e.Told.Count == 1 && e.Told[0].At - from is >= 300 and <= 302, "five minutes of it: " + e.Said);
        // Closed and started again without a recovery: told already.
        e.Game(false); e.Play(20); e.Game(true); e.Play(20); Check(e.Told.Count == 1, "the same interruption is not told twice: " + e.Said);
        // One trouble after another without a minute of rest is one interruption.
        e = new Evening(); e.Play(1); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(3); e.Facts = e.Facts with { Server = ServerFact.Works, Character = CharacterFact.Silent }; e.Play(30);
        Check(e.Told.Count == 1 && e.Told[0].At is >= 360 and <= 362 && e.Told[0].Text.StartsWith("The game does not say", StringComparison.Ordinal), "the time counts from the first, and what fails now is told: " + e.Said);
        // Stopped or paused in the middle.
        foreach (var off in new[] { CaptureFact.Stopped, CaptureFact.Paused })
        {
            e = new Evening(); e.Play(1); e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Play(4); e.Facts = e.Facts with { Capture = off }; e.Play(60);
            Check(e.Told.Count == 0 && e.Step(StepKind.Capture).State == StepState.Off, off + " by hand or by the operators is no interruption: " + e.Said);
        }
    }
    // Quiet hours and the tray turned off hold the warning back; a window that shows the problem is as good as one.
    static void Held()
    {
        foreach (var held in new Func<ReaderFacts, bool, ReaderFacts>[] { (f, on) => f with { Quiet = on }, (f, on) => f with { Tray = !on } })
        {
            var e = new Evening(); e.Play(1); e.Facts = held(e.Facts with { Server = ServerFact.Unreachable }, true); e.Play(120);
            Check(e.Told.Count == 0, "nothing in quiet hours, nor with the tray off: " + e.Said);
            e.Facts = held(e.Facts, false); e.Tick(1); Check(e.Told.Count == 1, "what is still broken after them is told: " + e.Said);
            e = new Evening(); e.Play(1); e.Facts = held(e.Facts with { Server = ServerFact.Unreachable }, true); e.Play(120); e.Facts = e.Facts with { Server = ServerFact.Works }; e.Play(1.1); e.Facts = held(e.Facts, false); e.Play(20);
            Check(e.Told.Count == 0, "what is over by then is not: " + e.Said);
        }
        // The player looks at the card, then goes back to the game with the problem still there.
        var seen = new Evening(); seen.Play(1); seen.Facts = seen.Facts with { Server = ServerFact.Unreachable, InFront = true }; seen.Play(60); Check(seen.Told.Count == 0, "nothing while the card is in front: " + seen.Said);
        seen.Facts = seen.Facts with { InFront = false }; seen.Play(30); Check(seen.Told.Count == 1, "once back in the game it comes: " + seen.Said);
        seen = new Evening(); seen.Play(1); seen.Facts = seen.Facts with { Server = ServerFact.Unreachable, InFront = true }; seen.Play(10); seen.Facts = seen.Facts with { Server = ServerFact.Works }; seen.Tick(1); seen.Facts = seen.Facts with { InFront = false }; seen.Play(60); Check(seen.Told.Count == 0, "over by then, it does not: " + seen.Said);
        // Another notice told the same: once is enough.
        var shown = new Evening(); shown.Play(1); shown.Facts = shown.Facts with { Server = ServerFact.Outdated, Announced = true }; shown.Play(6); shown.Facts = shown.Facts with { Announced = false }; shown.Play(60);
        Check(shown.Told.Count == 0, "another notice stands for the warning: " + shown.Said);
        shown.Facts = shown.Facts with { Server = ServerFact.Works }; shown.Play(2); shown.Facts = shown.Facts with { Server = ServerFact.Unreachable }; shown.Play(6); Check(shown.Told.Count == 1, "the next interruption is told again: " + shown.Said);
    }
    // A night's sleep is no interruption of eight hours.
    static void Sleep()
    {
        var e = new Evening(); e.Play(1); e.Facts = e.Facts with { Server = ServerFact.Unreachable, Realtime = false }; e.Sends = false; e.Play(0.2);
        e.Tick(8 * 3600); Check(e.Told.Count == 0 && e.Step(StepKind.Game).Text == "Waiting for its first data", "waking up tells nothing: " + e.Is(StepKind.Game) + e.Said);
        e.Play(0.5); e.Facts = e.Facts with { Server = ServerFact.Works, Realtime = true }; e.Sends = true; e.Play(30); Check(e.Told.Count == 0 && e.All == Fine, "and everything is back within a minute: " + e.All + e.Said);
        e.Facts = e.Facts with { Server = ServerFact.Unreachable }; e.Tick(8 * 3600); var woke = e.Seconds; e.Play(6); Check(e.Told.Count == 1 && e.Told[0].At - woke is >= 300 and <= 302, "a server that stays away is told five minutes after waking up: " + e.Said);
        // Asleep in an interruption told already: waking up does not make it a new one.
        e.Tick(3600); e.Play(20); Check(e.Told.Count == 1, "it is still the same one: " + e.Said);
    }
    // Data that stops, never comes, or cannot be read.
    static void Silence()
    {
        var e = new Evening(); e.Play(1); e.Sends = false; e.Play(0.25); Check(e.Step(StepKind.Game).State == StepState.Works, "a quarter of a minute without data is nothing: " + e.Is(StepKind.Game));
        e.Play(1); Check(e.Is(StepKind.Game) == "Fails: Nothing comes from the game · last worked at 12:01", "longer is: " + e.Is(StepKind.Game));
        e.Play(6); Check(e.Told is [{ Title: "Odyle cannot read the game", Text: "Nothing comes from the game · since 12:01.\nIf the game lost its connection, log in again." }], "and told: " + e.Said);
        // Logged in again.
        e.Game(false); e.Tick(1); e.Game(true); e.Tick(1); Check(e.Step(StepKind.Game).Text == "Waiting for its first data", "a new connection gets a minute: " + e.Is(StepKind.Game)); e.Sends = true; e.Play(2); Check(e.All == Fine, "and works: " + e.All);
        e.Readable = false; e.Play(1); Check(e.Is(StepKind.Game).StartsWith("Fails: The game's data cannot be read", StringComparison.Ordinal), "data without a frame: " + e.Is(StepKind.Game));
        e = new Evening { Sends = false }; e.Play(0.9); Check(e.Watch.Failing is null, "a connection just made: " + e.All); e.Play(0.3); Check(e.Watch.Failing?.Text == "Odyle does not see the game's data", "one that never brings any: " + e.All);
        e = new Evening { Readable = false }; e.Play(1.2); Check(e.Watch.Failing?.Text == "The game's data cannot be read", "one no frame of which can be read: " + e.All);
        // A reader started again counts from zero, and that is not data.
        e = new Evening(); e.Play(1); e.Sends = false; e.Play(0.25); e.Facts = e.Facts with { Segments = 0, Frames = 0 }; e.Play(0.2); Check(e.Step(StepKind.Game).State == StepState.Fails, "counters that go back are no data: " + e.Is(StepKind.Game));
    }
    // Every step has its words in both languages, and what does not work says what helps in one or two sentences.
    static void Texts()
    {
        try
        {
            foreach (var language in new[] { "en", "cs" })
            {
                Localizer.Use(language, null, System.Globalization.CultureInfo.GetCultureInfo(language == "cs" ? "cs-CZ" : "en-GB"));
                foreach (var capture in Enum.GetValues<CaptureFact>())
                    foreach (var server in Enum.GetValues<ServerFact>())
                        foreach (var character in Enum.GetValues<CharacterFact>())
                        {
                            var e = new Evening { Sends = false }; e.Facts = e.Facts with { Capture = capture, Server = server, Character = character, Realtime = false }; e.Play(2);
                            foreach (var step in e.Watch.Steps)
                                Check(step.Text.Length > 0 && (step.State != StepState.Fails || step.Help.Length > 0) && step.Name.Length > 0, $"{language} {capture} {server} {character}: {step.Kind} {step.Text}");
                        }
            }
            // No warning is longer than what Windows shows of it, also with the longest date and every message of the server.
            var longest = "";
            foreach (var language in new[] { "en", "cs" })
            {
                Localizer.Use(language, null, System.Globalization.CultureInfo.GetCultureInfo(language == "cs" ? "cs-CZ" : "en-GB"));
                void Measure(Func<ReaderFacts, ReaderFacts> fails)
                {
                    var e = new Evening(); e.Facts = e.Facts with { CharacterName = "Sixteenletters16", Missing = new(true, "Some game accelerator service") }; e.Play(0.1); e.Facts = fails(e.Facts) with { Quiet = true }; e.Play(5.1);
                    var (title, text) = e.Watch.Notice(e.Watch.Interrupted!, e.Clock.AddDays(10)); if (text.Length > longest.Length) longest = text;
                    Check(title.Length <= TrayText.TitleLimit && text.Length <= TrayText.TextLimit, $"{language}: {title.Length}, {text.Length} characters: {text}");
                }
                foreach (var capture in Enum.GetValues<CaptureFact>().Where(c => c > CaptureFact.Works)) Measure(f => f with { Capture = capture });
                foreach (var character in new[] { CharacterFact.Silent, CharacterFact.Unsupported, CharacterFact.Unsaved }) Measure(f => f with { Character = character });
                foreach (var server in new[] { ServerFact.Unreachable, ServerFact.Trouble, ServerFact.Outdated }) Measure(f => f with { Server = server });
                foreach (var message in LocalizationChecks.ServerMessages) { Measure(f => f with { Character = CharacterFact.Refused, CharacterRefusal = Localizer.T(message) }); Measure(f => f with { Server = ServerFact.Refused, Refusal = Localizer.T(message) }); }
                Measure(f => f with { TwoClients = true }); Measure(f => f with { Connected = false }); Measure(f => f with { GivenUp = true }); Measure(f => f with { GameAdapterDown = true }); Measure(f => f with { ReadHere = false, NamedSinceLogin = 3 });
            }
            Console.WriteLine($"The longest warning has {longest.Length} characters.");
            var cs = new Evening(); cs.Play(11);
            Check(cs.Step(StepKind.Reading).Text == "825 Odyle · od 12:00 beze změny, čtečka funguje" && cs.Step(StepKind.Capture).Text == "Čte 3 síťové adaptéry", "in Czech: " + cs.Step(StepKind.Reading).Text);
            cs.Facts = cs.Facts with { Server = ServerFact.Unreachable, Adapters = 5 }; cs.Play(6);
            var old = new Evening(); old.Play(1); old.Facts = old.Facts with { Server = ServerFact.Unreachable }; old.Seconds += 24 * 3600; old.Tick(1); var yesterday = old.Is(StepKind.Server); old.Seconds += 24 * 3600; old.Tick(1);
            Check(yesterday == "Fails: Server neodpovídá · naposledy fungovalo včera v 12:01" && old.Is(StepKind.Server) == "Fails: Server neodpovídá · naposledy fungovalo 25. 12. v 12:01" && old.Step(StepKind.Reading).Text == "825 Odyle · od 25. 12. 12:00 beze změny, čtečka funguje", "older days: " + yesterday + " / " + old.Is(StepKind.Server) + " / " + old.Step(StepKind.Reading).Text);
            Check(cs.Told is [{ Title: "Tvoje Odyle se neukládá", Text: "Server neodpovídá · od 12:11.\nZkontroluj připojení k internetu. Odyle to zkouší dál a párování zůstává." }] && cs.Step(StepKind.Capture).Text == "Čte 5 síťových adaptérů", "and the warning: " + cs.Said);
        }
        finally { Localizer.Use("en"); }
    }
    static readonly TcpFlow Flow = new("10.0.0.2", 50000, "203.0.113.5", 13328);
    // What happens to the segments of a connection, counted once each.
    static void Counted()
    {
        var c = new StreamCounters(); var streams = new GameStreams(_ => { }, (_, _) => { }, c); byte[] beat = Frame([0, 0x36]), other = Frame([1, 2, 3]);
        streams.Feed(Flow, 1000, 0x12, []); var next = 1001u;
        int Data(byte[] bytes) { var read = streams.Feed(Flow, next, 0x18, bytes); next += (uint)bytes.Length; return read; }
        Data(beat); Data([.. beat, .. other]); Check(c.Segments == 2 && c.Frames == 3 && c.Refused == 0 && c.Gaps == 0 && c.Duplicates == 0, $"frames and segments: {c.Segments}, {c.Frames}");
        streams.Feed(Flow, next - (uint)other.Length, 0x18, other); streams.Feed(Flow, next, 0x18, []); Check(c.Duplicates == 1 && c.Segments == 3 && c.Frames == 3, "a repeated segment is a duplicate, an empty one nothing: " + c.Duplicates);
        // The second of three comes last, and the third twice.
        var at = next; streams.Feed(Flow, at + 4, 0x18, other); streams.Feed(Flow, at + 4, 0x18, other); streams.Maintain([Flow], DateTimeOffset.UtcNow);
        Check(c.Gaps == 1 && c.Duplicates == 2 && c.WaitingSegments == 1 && c.WaitingBytes == other.Length, $"a gap, a repeated held segment, and what waits: {c.Gaps}, {c.Duplicates}, {c.WaitingBytes}");
        next = at; Data(other); next = at + 4 + (uint)other.Length; streams.Maintain([Flow], DateTimeOffset.UtcNow); Check(c.WaitingSegments == 0 && c.WaitingBytes == 0 && c.AllResyncs == 0, "nothing waits once it came");
        // Every reason to start over.
        streams.Feed(Flow, next + 100, 0x18, other); streams.Maintain([Flow], DateTimeOffset.UtcNow.AddSeconds(4)); Check(c.Resyncs(ResyncReason.Lost) == 1 && c.AllResyncs == 1, "a segment that never came");
        next += 200; Data(beat); byte[] damaged = [.. beat]; damaged[^1] ^= 0x5a; streams.Feed(Flow, next - (uint)beat.Length, 0x18, damaged); Check(c.Resyncs(ResyncReason.Conflict) == 1 && c.AllResyncs == 2 && c.Refused == 0, "two copies that differ");
        next += 200; Data(beat); streams.Feed(Flow, next + 600_000, 0x18, other); Check(c.Resyncs(ResyncReason.Overflow) == 1 && c.AllResyncs == 3, "more than fits behind a gap");
        next += 700_000; Data([.. beat, .. beat]); Data([1, 0, 0, 0, 0, 0]); Check(c.Resyncs(ResyncReason.Unreadable) == 1 && c.Refused == 1 && c.AllResyncs == 4 && c.Blocked == 0, $"bytes that are no frame: {c.Resyncs(ResyncReason.Unreadable)}, {c.Refused}");
        for (var i = 0; i < 2; i++) { next += 200; Data([.. beat, .. beat]); Data([1, 0, 0, 0, 0, 0]); }
        streams.Maintain([Flow], DateTimeOffset.UtcNow); Check(c.Blocked == 1 && c.Refused == 3 && c.GivenUp == 1, "a connection given up is counted once: " + c.Blocked); var segments = c.Segments; Data(beat); Check(c.Segments == segments + 1 && c.Blocked == 1, "its segments still count"); streams.Feed(Flow, next, 0x14, []); streams.Maintain([Flow], DateTimeOffset.UtcNow); Check(c.GivenUp == 0 && c.Blocked == 1, "closed, it is not given up any more");
        // Npcap's numbers: 32 bits, from zero with each handle, and not there at all until it gives some.
        var a = new AdapterCounters("Wi-Fi"); Check(a.Captured is null && a.Dropped is null, "not available is not zero");
        a.HandleOpened(); a.Capturing(); a.Counted(0, 0); Check(a.Captured == 0 && a.Dropped == 0, "zero is zero"); a.Counted(100, 2); a.Counted(150, 2);
        a.HandleOpened(); a.Capturing(); a.Counted(30, 1); Check(a.Captured == 180 && a.Dropped == 3 && a.Opened == 2, $"a handle opened again starts from zero: {a.Captured}, {a.Dropped}");
        a.Counted(uint.MaxValue, 1); a.Counted(9, 1); Check(a.Captured == 180L + (uint.MaxValue - 30) + 10, "a counter that wraps goes on: " + a.Captured);
        // Opened again, but it failed at its filter: its last look must not take the numbers of the handle before.
        a = new AdapterCounters("Wi-Fi"); a.HandleOpened(); a.Capturing(); a.Counted(500, 3); a.Streams.GivenUp = a.Streams.WaitingBytes = 7; a.HandleOpened(); a.Counted(0, 0); Check(a.Captured == 500 && a.Dropped == 3 && a.Opened == 1 && a.Streams.GivenUp == 0 && a.Streams.WaitingBytes == 0, $"a handle that failed at once adds nothing: {a.Captured}, {a.Dropped}");
    }
    // The report's lines hold numbers only, and its masks cover them like everything else.
    static void Report()
    {
        var wifi = new AdapterCounters("Intel(R) Wi-Fi 6E"); wifi.HandleOpened(); wifi.Capturing(); wifi.Counted(182_311, 4); wifi.Packets = 96_214; var vpn = new AdapterCounters("VPN"); vpn.HandleOpened(); vpn.Capturing(); var never = new AdapterCounters("Bluetooth"); var idle = new AdapterCounters("Hyper-V"); idle.HandleOpened(); idle.Capturing(); idle.Counted(0, 0);
        var s = wifi.Streams; s.Segments = 96_210; s.Gaps = 31; s.Duplicates = 412; s.Frames = 412_876; s.Refused = 1; s.WaitingBytes = 1_460; s.WaitingSegments = 1; s.Resynced(ResyncReason.Lost); s.Resynced(ResyncReason.Lost); s.Resynced(ResyncReason.Unreadable);
        var lines = Diagnostics.Counters([wifi, idle, vpn, never], TimeSpan.FromSeconds(3.4)).ToArray();
        Check(lines.SequenceEqual([
            "Intel(R) Wi-Fi 6E: 182,311 captured, 4 dropped (Npcap), 96,214 read by Odyle, opened 1×",
            "VPN: not available captured, not available dropped (Npcap), 0 read by Odyle, opened 1×",
            "1 more adapters: nothing captured",
            "game data: 96,210 segments, 31 gaps, 412 duplicates, waiting now 1 segments (1,460 bytes)",
            "resyncs: 3 (lost 2, unreadable 1, conflicting 0, too much waiting 0), connections given up 0",
            "frames: 412,876 read, 1 refused, last one 3 s ago"]), "the counters:\n" + string.Join("\n", lines));
        Check(Diagnostics.Counters([], null).ToArray() is ["no adapter was opened", .., "frames: 0 read, 0 refused, last one never"], "a reader that never read");
        var report = Diagnostics.Report(DateTimeOffset.UnixEpoch, [], ["Game works: Its data comes in", @"from C:\Users\Player Name\x, account abcdefghij12345"], lines, [], []);
        Check(report.Contains("Where reading stops:") && report.Contains("  Game works: Its data comes in") && report.Contains("  frames: 412,876 read") && !report.Contains("Player Name") && !report.Contains("abcdefghij12345"), "steps and counters are masked like the rest: " + report);
        // A connection full of what must stay on the PC: names, addresses, payload. None of it is in what is counted.
        var counted = new AdapterCounters("Wi-Fi"); counted.HandleOpened(); counted.Capturing(); var streams = new GameStreams(_ => { }, (_, _) => { }, counted.Streams); var payload = Frame(Identity(0x1234_5678, "SecretHero"));
        streams.Feed(Flow, 1, 0x12, []); streams.Feed(Flow, 2, 0x18, payload); streams.Feed(Flow, 2, 0x18, payload);
        var text = Diagnostics.Report(DateTimeOffset.UnixEpoch, [], [], Diagnostics.Counters([counted], TimeSpan.Zero), [], []);
        Check(counted.Streams.Frames == 1 && counted.Streams.Duplicates == 1 && !text.Contains("SecretHero") && !text.Contains("10.0.0.2") && !text.Contains("203.0.113.5") && !text.Contains("50000") && !text.Contains(Convert.ToHexString(payload), StringComparison.OrdinalIgnoreCase), "no name, address, port or payload: " + text);
        Check(typeof(StreamCounters).GetProperties().All(p => p.PropertyType == typeof(long) || p.PropertyType == typeof(int)), "a connection's counters can hold nothing but numbers");
    }
}
