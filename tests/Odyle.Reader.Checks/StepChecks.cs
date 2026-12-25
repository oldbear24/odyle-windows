using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// Where reading stops in the window (#130): what the steps read from the app's own state, the list in Settings, the
// reader tile's tooltip, the one warning in the tray, and the report. The rules themselves are WatchChecks'. The seconds
// are the checks' own, no capture runs, and the game's process is what the check says.
static partial class ReaderChecks
{
    sealed class Watching : IDisposable
    {
        public readonly MainWindow Window; public PacketCapture? Capture; public bool GameProcess, Sends = true; public TimeSpan Time = TimeSpan.FromDays(3);
        public Watching(MainWindow window) { Window = window; Moments.Source = () => Time; Field("gameRunning").SetValue(window, () => GameProcess); }
        // The capture as it reports: so many interfaces read, the game connected or not.
        public void Found(int capturing = 2, bool connected = true, bool broken = false, bool adapterDown = false, MissingConnection? missing = null) => Capture!.Looked = new(capturing, broken, adapterDown, connected, missing);
        public async Task Play(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Time += TimeSpan.FromSeconds(1);
                if (Capture is { Looked.Connected: true } running && Sends) { var streams = running.CountersOf("wifi").Streams; streams.Segments += 2; streams.Frames += 3; }
                Call(Window, "FollowReader");
                if ((bool)Field("gameSought").GetValue(Window)!) await Until(() => !(bool)Field("gameSought").GetValue(Window)!, 100);
            }
        }
        public string Tile => (string)Control<Button>(Window, "ReaderChip").ToolTip;
        public string Failing => Window.Watch.Failing?.Text ?? "";
        public void Dispose()
        {
            Moments.Source = Moments.SinceStart; Window.Link.Heartbeat.Stop(); ((DispatcherTimer)Field("npcapTimer").GetValue(Window)!).Stop(); ((DispatcherTimer)Field("publishDelay").GetValue(Window)!).Stop();
            Field("capture").SetValue(Window, null); Window.Attribution.Reset(); Window.Attribution.Latest = null; Field("activeCharacterId").SetValue(Window, ""); Window.Link.Api = null; Window.Link.SessionId = ""; Window.Link.NeedsReconnect = false; Window.Link.RetryAt = null; Window.Link.Attempt = 0;
        }
    }
    // A paired window whose reader reads Newcomer; its heartbeat runs, but the checks end before it beats.
    static async Task<Watching> Watched(MainWindow window, FakeServer server)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.SessionId = "s"; window.Link.StartHeartbeat(DateTimeOffset.UtcNow); Field("accountId").SetValue(window, "u");
        window.Reminders.Settings = NotificationSettings.Default;
        var w = new Watching(window) { Capture = await StartInertReader(window) }; w.Found();
        await Raise(w.Capture, "Status", CaptureStatus.Listening, "up"); await Raise(w.Capture, "Candidate", Loaded(825)); await Raise(w.Capture, "IdentityObserved", new GameIdentity(50, "Newcomer", 2304, "Lumiel", "GLOBAL_EU"));
        await Until(() => server.Reports > 0, 200); w.Capture.CountersOf("wifi").Description = "Wi-Fi"; w.Capture.CountersOf("wifi").HandleOpened(); w.Capture.CountersOf("wifi").Capturing();
        return w;
    }
    static string StepsOf(MainWindow window) => string.Join(" / ", window.Watch.Steps.Select(s => s.State.ToString()));
    const string AllWork = "Works / Works / Works / Works / Works / Waits";
    static async Task ReadingStepsScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var settings = Settings(window); var list = (ItemsControl)settings.FindName("StepList");
        // The realtime connection is the one step this window has none of.
        await w.Play(30); Check(StepsOf(window) == AllWork && w.Failing == "", "everything works: " + StepsOf(window) + " " + w.Failing);
        Check(w.Tile == "Live · click to stop the reader", "the tile says what it did before: " + w.Tile);
        await w.Play(60); Check(w.Tile == "Live updates: Not connected; changes come every 15 seconds. Odyle reconnects by itself. · click to stop the reader" && Notice(window) is null, "live updates that stay away are named, nobody is warned: " + w.Tile);
        // Idle play: Odyle that has not moved since the last spend, hours ago, is fine.
        window.Attribution.ChangedAt = DateTimeOffset.UtcNow.AddHours(-3); await w.Play(1); Call(window, "RenderSteps"); var rows = list.Items.Cast<StepRow>().ToArray();
        Check(rows.Length == 6 && rows[3].Text.StartsWith("825 Odyle · no change since ", StringComparison.Ordinal) && rows[3].Text.EndsWith(", the reader works", StringComparison.Ordinal) && ReferenceEquals(rows[3].Dot, window.FindResource("Mint")) && rows[3].Help == "", "unchanged is not broken: " + rows[3].Text);
        Check(rows[2].Text == "Newcomer" && rows[0].Text == "Reads 2 network adapters" && rows[4].Text == "Answers" && ReferenceEquals(rows[5].Dot, window.FindResource("Rose")), "the other steps: " + string.Join(" / ", rows.Select(r => r.Text)));
        // A teleport repeats the value: it has still not changed.
        await Raise(w.Capture!, "Candidate", Loaded(825)); await Raise(w.Capture!, "IdentityObserved", new GameIdentity(50, "Newcomer", 2304, "Lumiel", "GLOBAL_EU")); await w.Play(1); Check(window.Watch.Steps[3].Text == rows[3].Text, "said again after a teleport it is still unchanged: " + window.Watch.Steps[3].Text);
        // The same rows stay as they are, so a screen reader keeps its place, and it hears each as one.
        var before = list.ItemsSource; await w.Play(5); Call(window, "RenderSteps"); Check(ReferenceEquals(before, list.ItemsSource), "a second that changes nothing keeps the rows");
        // On a message-only surface, as the card is hosted elsewhere (HostedCard): never on the screen.
        var content = (FrameworkElement)settings.Content; settings.Content = null; using (var surface = new HwndSource(new HwndSourceParameters("steps check") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 340, Height = 900 }) { RootVisual = content })
        {
            content.UpdateLayout(); HostedCard.Settle(); var labels = Visuals(list).OfType<Label>().ToArray();
            Check(labels.Length == 6 && labels.All(l => !l.Focusable && UIElementAutomationPeer.CreatePeerForElement(l) is { } peer && peer.IsControlElement()) && UIElementAutomationPeer.CreatePeerForElement(labels[0]).GetName() == "Network reading: Reads 2 network adapters.", "a screen reader hears a step as one: " + string.Join(" / ", labels.Select(l => UIElementAutomationPeer.CreatePeerForElement(l).GetName())));
            surface.RootVisual = null;
        }
        settings.Content = content;
        // Six hours of a quiet evening.
        ClearNotice(window); await w.Play(3600); Check(Notice(window) is null, "an idle hour is told nothing: " + Notice(window));
        // The game's data stops.
        w.Sends = false; await w.Play(60); Check(w.Tile.StartsWith("Nothing comes from the game. If the game lost its connection, log in again. · click", StringComparison.Ordinal), "data that stops: " + w.Tile);
        Call(window, "RenderSteps"); rows = list.Items.Cast<StepRow>().ToArray(); Check(rows[1].Text.Contains(" · last worked ") && rows[1].HelpVisibility == Visibility.Visible && ReferenceEquals(rows[1].Ink, window.FindResource("Rose")) && rows[3].Text.StartsWith("825 Odyle at ", StringComparison.Ordinal), "the list says since when and what helps: " + rows[1].Text + " / " + rows[3].Text);
        w.Sends = true; await w.Play(2); Check(w.Failing.StartsWith("Not connected", StringComparison.Ordinal), "and comes back: " + w.Failing);
        // What the attribution knows: a character never named, one on a server this build does not know.
        window.Attribution.Loaded(w.Time); await Raise(w.Capture!, "Candidate", Loaded(810)); await w.Play(125); Check(w.Failing == "The game does not say which character you play", "a character the game does not name: " + w.Failing);
        // Two games.
        w.Capture!.TwoClients = true; await w.Play(1); Check(w.Failing == "Two games are running", "two games: " + w.Failing); w.Capture.TwoClients = false;
        // The adapter the game uses, and all of them.
        w.Found(1, adapterDown: true); await w.Play(1); Check(w.Failing == "The network adapter the game uses cannot be read", "the game's adapter: " + w.Failing);
        w.Found(0, connected: false, broken: true); await w.Play(1); Check(w.Failing == "No network adapter can be read", "every adapter: " + w.Failing);
        w.Found(2, connected: false, missing: new(true, "ExitLag")); await w.Play(1); Check(w.Failing == "The game's connection runs through ExitLag", "a proxy: " + w.Failing);
        w.Found(2, connected: false); await w.Play(1); Check(window.Watch.Interrupted is null, "a closed game: " + w.Failing);
        // Stopped by hand, paused, and not paired.
        await (Task)Call(window, "StopReaderAsync")!; w.Capture = null; await w.Play(1); Check(window.Watch.Steps[0] is { State: StepState.Off, Text: "The reader is stopped" } && w.Tile.EndsWith("click to start the reader", StringComparison.Ordinal), "stopped by hand: " + window.Watch.Steps[0].Text);
        Field("readerPaused").SetValue(window, true); await w.Play(1); Check(window.Watch.Steps[0].Text == "Paused by the server's operators", "paused: " + window.Watch.Steps[0].Text); Field("readerPaused").SetValue(window, false);
        window.Link.Heartbeat.Stop(); window.Link.Api = null; await w.Play(1); Check(window.Watch.Steps[0].Text == "Off until Odyle is paired" && window.Watch.Steps[4].Text == "Not paired" && w.Failing == "", "not paired: " + window.Watch.Steps[0].Text);
    }
    // The warning: once, after five minutes of an interruption, only while the game runs and nothing on screen shows it.
    static async Task InterruptionScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server);
        await w.Play(5); ClearNotice(window);
        window.Link.NeedsReconnect = true; await w.Play(295); Check(Notice(window) is null && w.Failing == "The server does not answer", "a server that does not answer is not told at once: " + Notice(window));
        await w.Play(10); Check(Notice(window) is { Title: "Your Odyle is not being saved" } told && told.Text.StartsWith("The server does not answer · since ", StringComparison.Ordinal) && told.Text.EndsWith("\nCheck your internet connection. Odyle keeps trying, and your pairing stays.", StringComparison.Ordinal), "after five minutes it is: " + Notice(window));
        ClearNotice(window); await w.Play(900); Check(Notice(window) is null, "once: " + Notice(window));
        window.Link.NeedsReconnect = false; await w.Play(90); window.Link.NeedsReconnect = true; await w.Play(310); Check(Notice(window) is not null, "the next one after a recovery is told again");
        // Quiet hours all day, the tray off, a window on the screen.
        async Task<bool> Tells(NotificationSettings settings) { window.Link.NeedsReconnect = false; window.Reminders.Settings = settings; await w.Play(90); ClearNotice(window); window.Link.NeedsReconnect = true; await w.Play(310); return Notice(window) is not null; }
        var hour = DateTimeOffset.UtcNow; string At(int hours) => hour.AddHours(hours).ToString("HH:mm");
        Check(!await Tells(NotificationSettings.Default with { Quiet = new(At(-2), At(2), "UTC") }) && !await Tells(NotificationSettings.Default with { Channels = new(Tray: false) }), "not in quiet hours, nor with the tray off");
        Check(await Tells(NotificationSettings.Default with { Quiet = new(At(2), At(4), "UTC") }), "but outside them");
        // A card behind the game is on the screen too, but the player does not see it; one in front only holds the warning back.
        window.Link.NeedsReconnect = false; await w.Play(90); ClearNotice(window); window.Link.NeedsReconnect = true; await w.Play(299); w.Time += TimeSpan.FromSeconds(3); TickShown(window);
        Check(Notice(window) is not null, "a card that is open behind the game does not stand for it");
        var front = true; Field("cardInFront").SetValue(window, () => front); Check(!await Tells(NotificationSettings.Default), "nothing while the card is in front: " + Notice(window));
        front = false; await w.Play(1); Check(Notice(window) is not null, "back in the game with the problem still there, it comes");
        // A character switch closes the game's connection for a moment; the game goes on, and so do the five minutes.
        window.Link.NeedsReconnect = false; await w.Play(90); ClearNotice(window); w.GameProcess = true; window.Link.NeedsReconnect = true;
        for (var i = 0; i < 3; i++) { await w.Play(80); w.Found(2, connected: false); await w.Play(3); w.Found(); }
        Check(Notice(window) is null, "not yet: " + Notice(window)); await w.Play(60); Check(Notice(window) is not null, "character switches do not start the five minutes over"); w.GameProcess = false;
        // The account's choice outlives a start without the server.
        window.Reminders.Settings = NotificationSettings.Default with { Channels = new(Tray: false), Quiet = new("22:00", "08:00", "Europe/Prague") }; var kept = PreferencesStore.Load();
        Check(kept.TrayAllowed == false && kept.QuietHours == new QuietHours("22:00", "08:00", "Europe/Prague"), "the tray channel and the quiet hours are kept on this PC");
        TrayReminders Started(Preferences with) => new(() => with, _ => { }, (_, _) => { }); var night = new DateTimeOffset(2026, 12, 25, 23, 0, 0, TimeSpan.Zero);
        Check(Started(kept).Interruption(night) == (false, true) && Started(kept with { TrayAllowed = true }).Interruption(night.AddHours(12)) == (true, false) && Started(new()).Interruption(night) == (false, false), "a start without the server goes by them, and tells nothing before it ever heard them");
        window.Reminders.Settings = NotificationSettings.Default;
        // A game closed in the middle, and a reader stopped by hand.
        window.Link.NeedsReconnect = false; await w.Play(90); ClearNotice(window); window.Link.NeedsReconnect = true; await w.Play(200); w.Found(2, connected: false); w.GameProcess = false; await w.Play(600);
        Check(Notice(window) is null, "a closed game ends it: " + Notice(window)); w.Found(); await w.Play(200); Check(Notice(window) is null, "and the time starts over with the next: " + Notice(window)); await w.Play(110); Check(Notice(window) is not null, "five minutes of it are told");
        window.Link.NeedsReconnect = false; await w.Play(90); ClearNotice(window); window.Link.NeedsReconnect = true; await w.Play(200); await (Task)Call(window, "StopReaderAsync")!; w.Capture = null; w.GameProcess = true; await w.Play(600);
        Check(Notice(window) is null, "a reader stopped by hand is no interruption: " + Notice(window));
        // Asleep for a night in the middle of one.
        window.Link.NeedsReconnect = false; w.Capture = await StartInertReader(window); w.Found(); await w.Play(90); window.Link.NeedsReconnect = true; await w.Play(30); w.Time += TimeSpan.FromHours(8); await w.Play(200);
        Check(Notice(window) is null, "a night asleep does not count: " + Notice(window)); await w.Play(110); Check(Notice(window) is not null, "what lasts five minutes after waking up does");
        Check(File.ReadAllText(Log.FilePath).Contains("Reading has been interrupted for a while: The server does not answer"), "the log says it too");
    }
    // Without a capture only the game's process says that it runs; Npcap missing in the tray no longer tells before that.
    static async Task InterruptionWithoutNpcapScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, new FakeServer()); window.Link.StartHeartbeat(DateTimeOffset.UtcNow); window.Reminders.Settings = NotificationSettings.Default;
        using var w = new Watching(window); Npcap.Probe = () => false; await (Task)Call(window, "StartReaderAsync")!; await w.Play(900);
        Check(Notice(window) is null && w.Tile == "Npcap is not installed. Install Npcap; reading then starts by itself. · click to start the reader", "without the game a missing Npcap waits on the card: " + Notice(window) + w.Tile);
        w.GameProcess = true; await w.Play(58); Check(Notice(window) is null, "the game just started: " + Notice(window));
        await w.Play(15); Check(Notice(window) is { Title: "Odyle cannot read the game" } told && told.Text.StartsWith("Npcap is not installed · since ", StringComparison.Ordinal) && told.Text.EndsWith("\nInstall Npcap; reading then starts by itself.", StringComparison.Ordinal), "a minute of the game without it: " + Notice(window));
        ClearNotice(window); Npcap.Probe = () => true; Npcap.Restricted = () => true; Call(window, "ShowNpcapProblem", new InvalidOperationException("No Npcap capture interfaces available.")); await w.Play(400);
        Check(Notice(window) is null && w.Failing == "Npcap lets only administrators read", "another trouble with it is the same interruption: " + w.Failing); Npcap.Restricted = () => false;
        Call(window, "ShowNpcapProblem", new InvalidOperationException("No Npcap capture interfaces available.")); await w.Play(1); Check(w.Failing == "Npcap shows no network adapter", "no adapter: " + w.Failing);
        Call(window, "ShowNpcapProblem", new DllNotFoundException("Npcap could not load. Check its installation and CPU architecture.")); await w.Play(1); Check(w.Failing == "Npcap does not work", "a library that does not load: " + w.Failing);
    }
    // The server through the app's own requests: a timeout, a rejected adapter, a refusal, and back.
    static async Task ServerStepScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var updates = window.Updates; await w.Play(2);
        ReaderStep Step() => window.Watch.Steps[(int)StepKind.Server];
        async Task Report(int total) { await Raise(w.Capture!, "Candidate", Changed(total)); ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop(); Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MinValue); await (Task)Call(window, "PublishLatestAsync")!; await w.Play(1); }
        window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, new Unanswering()); await Report(810);
        Check(Step() is { State: StepState.Fails, Text: "The server does not answer" } && Control<TextBlock>(window, "StateText").Text == "Not saved", "a server that times out: " + Step().Text);
        window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); server.Refusal = PartyApi.AdapterRefused; await Report(795);
        Check(Step() is { State: StepState.Fails, Text: "The server takes no readings from this version of Odyle", Help: "Odyle needs an update and looks for one every hour." }, "a rejected adapter: " + Step().Text);
        await w.Play(310); Check(Notice(window) is { Title: "Your Odyle is not being saved" } told && told.Text.StartsWith("The server takes no readings from this version of Odyle", StringComparison.Ordinal), "is told once it lasts: " + Notice(window));
        // The update that ends it was announced: one notice for one problem.
        Conn(window).AdapterOutdated = false; Field("publishFailure").SetValue(window, null); window.Link.NeedsReconnect = false; await w.Play(90); Check(Step().State == StepState.Works, "all is well in between: " + Step().Text); Conn(window).AdapterOutdated = true; await w.Play(60); ClearNotice(window); Call(window, "NotifyReady", new StagedUpdate(new Version(99, 0, 0), "", "")); Check(Notice(window) is { Title: "Odyle 99.0.0 is ready" }, "the update is ready");
        ClearNotice(window); await w.Play(600); Check(Notice(window) is null, "which stands for the warning: " + Notice(window));
        Conn(window).AdapterOutdated = false; server.Refusal = "Outdated reading."; await Report(780); Check(Step().Text == "The server refused the reading: Outdated reading", "a refusal: " + Step().Text);
        // The heartbeat after a timeout starts a new session.
        server.Refusal = null; window.Link.NeedsReconnect = false; await Report(765); Check(Step().State == StepState.Works, "saved again: " + Step().Text);
        // Paired, but the server never answered since the start.
        window.Link.Drop(); window.Link.RetryAt = DateTimeOffset.UtcNow.AddMinutes(1); window.Link.Attempt = 3; await w.Play(1); Check(Step().Text == "The server does not answer", "offline from the start: " + Step().Text);
        window.Link.RetryProblem = "busy"; await w.Play(1); Check(Step().State == StepState.Waits, "busy at the start: " + Step().Text); window.Link.RetryProblem = "";
        // Disconnected by hand while it was tried again.
        window.Link.Forget(); await w.Play(1); Check(Step().Text == "Not paired", "an account given up is not paired: " + Step().Text);
    }
    // Everything is read, and the server does not take the character: nothing is saved, and no green step says so.
    static async Task CharacterStepScenario(MainWindow window)
    {
        const string Full = "You can keep up to 30 characters. Delete one you no longer play under My rooms & characters.";
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var publishDelay = (DispatcherTimer)Field("publishDelay").GetValue(window)!; await w.Play(2);
        ReaderStep Step(StepKind kind = StepKind.Character) => window.Watch.Steps[(int)kind];
        async Task Switch(ulong id, string name, bool reading = true) { await Raise(w.Capture!, "CharacterChanged", id); if (reading) await Raise(w.Capture!, "Candidate", Loaded(500)); await Raise(w.Capture!, "IdentityObserved", new GameIdentity(id, name, 2304, "Lumiel", "GLOBAL_EU")); await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); publishDelay.Stop(); await w.Play(1); }
        server.CharacterRefusal = Full; await Switch(51, "Extra");
        Check(Step() is { State: StepState.Fails, Help: "Odyle tries again after a teleport, a channel change or a login." } && Step().Text == "The server refused this character: " + Full.TrimEnd('.') && window.Watch.Steps[(int)StepKind.Server].State == StepState.Works, "a 31st character: " + Step().Text);
        await w.Play(310); Check(Notice(window) is { Title: "Your Odyle is not being saved" } told && told.Text.StartsWith("The server refused this character: You can keep up to 30", StringComparison.Ordinal), "is told: " + Notice(window));
        // The reader line, which the tray's menu and the report show, gives the server's reason too.
        window.Attribution.OwnerKey = window.Attribution.GameKey; Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MinValue); await (Task)Call(window, "PublishLatestAsync")!; Call(window, "TrayMenuOpening");
        Check(Control<TextBlock>(window, "PacketStateLabel").Text == "The server refused this character: " + Full.TrimEnd('.') && ((string)TrayItem(window, "Status").GetType().GetProperty("Text")!.GetValue(TrayItem(window, "Status"))!).StartsWith("The server refused this character: You can keep", StringComparison.Ordinal) && ((string)Call(window, "DiagnosticsReport")!).Contains("Listening · The server refused this character: You can keep"), "the reader line says why: " + Control<TextBlock>(window, "PacketStateLabel").Text);
        var known = window.Attribution.Named!.Value; window.Attribution.Named = (known.Capture, known.Identity with { ServerId = 2399 }); await (Task)Call(window, "PublishLatestAsync")!; Check(Control<TextBlock>(window, "PacketStateLabel").Text == "This character's server is not supported, so it is not saved.", "a server the app does not know keeps its line: " + Control<TextBlock>(window, "PacketStateLabel").Text); window.Attribution.Named = known;
        server.CharacterRefusal = null; await Switch(52, "Newcomer"); Check(Step().State == StepState.Works, "another one it takes: " + Step().Line);
        server.CharacterRefusal = "Something went wrong."; server.CharacterStatus = HttpStatusCode.InternalServerError; await Switch(53, "Later"); Check(Step().State == StepState.Waits, "one failure may be an outage: " + Step().Text);
        await (Task)Call(window, "PulseAsync")!; await Until(() => Conn(window).Unsaved.Length > 0, 100); await w.Play(1); Check(Step().Text == "The server has not saved this character" && Step(StepKind.Server).State == StepState.Works, "a server that answers and does not save it: " + Step().Text);
        window.Attribution.OwnerKey = window.Attribution.GameKey; await (Task)Call(window, "PublishLatestAsync")!; Check(Control<TextBlock>(window, "PacketStateLabel").Text == "The server has not saved this character", "and the reader line: " + Control<TextBlock>(window, "PacketStateLabel").Text);
        server.CharacterRefusal = null; Field("pendingIdentity").SetValue(window, null); await Switch(54, "Newcomer");
        // The refusal of a reading that is not sent any more: the character played now has none.
        server.Refusal = "Outdated reading."; Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MinValue); await Raise(w.Capture!, "Candidate", Changed(490)); await (Task)Call(window, "PublishLatestAsync")!; await w.Play(1); Check(Step(StepKind.Server).Text.StartsWith("The server refused the reading", StringComparison.Ordinal), "a refused reading: " + Step(StepKind.Server).Text);
        await Switch(55, "Newcomer", reading: false); Check(window.Attribution.Latest is null && Step(StepKind.Server).State == StepState.Works, "goes with its reading: " + Step(StepKind.Server).Text);
        // An error of the server is not the player's internet.
        foreach (var (error, text) in new (Exception, string)[] { (new HttpRequestException("Something went wrong.", null, HttpStatusCode.BadGateway), "The server has a problem"), (new HttpRequestException("No such host is known."), "The server does not answer"), (new TaskCanceledException(), "The server does not answer") })
        {
            window.Link.Failed(error); await w.Play(1); Check(Step(StepKind.Server).Text == text, error.Message + ": " + Step(StepKind.Server).Text);
        }
        window.Link.ScheduleRetry(new HttpRequestException("Something went wrong.", null, HttpStatusCode.ServiceUnavailable), DateTimeOffset.UtcNow); window.Link.Drop(); await w.Play(1); Check(Step(StepKind.Server).Text == "The server has a problem", "also at the start: " + Step(StepKind.Server).Text); window.Link.StopRetrying();
    }
    // The server or the internet is down before, during and after a character switch: the server is what does not work, never
    // the character, which only waits for it; once it is back the character is saved.
    static async Task OutageStepScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var publishDelay = (DispatcherTimer)Field("publishDelay").GetValue(window)!; var id = 60UL; await w.Play(2);
        ReaderStep Step(StepKind kind) => window.Watch.Steps[(int)kind];
        async Task Settle() { await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); publishDelay.Stop(); await w.Play(1); }
        async Task Beat() { await (Task)Call(window, "PulseAsync")!; await Settle(); }
        async Task Switch() { id++; await Raise(w.Capture!, "CharacterChanged", id); await Raise(w.Capture!, "Candidate", Loaded(500)); await Raise(w.Capture!, "IdentityObserved", new GameIdentity(id, "Other" + (char)('a' + (int)(id - 60)), 2304, "Lumiel", "GLOBAL_EU")); await Settle(); }
        foreach (var (status, text, help) in new (HttpStatusCode?, string, string)[] { (null, "The server does not answer", "Check your internet connection. Odyle keeps trying, and your pairing stays."), (HttpStatusCode.BadGateway, "The server has a problem", "Odyle keeps trying.") })
        {
            void Named(string when) => Check(w.Failing == text && Step(StepKind.Character).State == StepState.Waits && Step(StepKind.Character).Text.StartsWith("Other", StringComparison.Ordinal) && w.Tile.StartsWith(text + ". " + help, StringComparison.Ordinal), $"{when} ({status}): {w.Failing} / {Step(StepKind.Character).Text} / {w.Tile}");
            async Task Told(string when) { ClearNotice(window); await w.Play(310); Check(Notice(window) is { } told && told.Text.StartsWith(text + " · since ", StringComparison.Ordinal) && told.Text.EndsWith("\n" + help, StringComparison.Ordinal), $"the warning, {when} ({status}): {Notice(window)}"); }
            async Task Back(string when) { server.Down = false; await Beat(); await Until(() => window.Attribution.Playing, 100); await Settle(); Check(Step(StepKind.Character).State == StepState.Works && Step(StepKind.Server).State == StepState.Works, $"the server is back, {when} ({status}): {StepsOf(window)}"); await w.Play(90); }
            server.DownStatus = status;
            // Before the switch.
            server.Down = true; await Beat(); await Switch(); Named("down before the switch"); await Beat(); Named("and tried again"); await Told("down before the switch"); await Back("down before the switch");
            // With the switch: until a heartbeat says so nothing fails, least of all the character.
            server.Down = true; await Switch(); Check(Step(StepKind.Character).State == StepState.Waits && window.Watch.Interrupted is null, $"the first failure ({status}): {w.Failing}"); await Beat(); Named("down with the switch"); await Told("down with the switch"); await Back("down with the switch");
            // After it, and after the server did not save the character for a reason of its own.
            server.CharacterRefusal = "Something went wrong."; server.CharacterStatus = HttpStatusCode.InternalServerError; await Switch(); await Beat(); await Until(() => Conn(window).Unsaved.Length > 0, 100); await w.Play(1); Check(w.Failing == "The server has not saved this character", "a server that works and does not save: " + w.Failing);
            server.Down = true; await Beat(); Named("down after the switch"); await Told("down after the switch"); server.Down = false; await (Task)Call(window, "ReconnectAsync")!; await w.Play(1); Check(Step(StepKind.Character).State == StepState.Waits && window.Watch.Interrupted is null, "after an outage it is asked for anew first: " + w.Failing); server.CharacterRefusal = null; await Back("down after the switch");
        }
    }
    // A game patch that leaves the frames whole: a login that names nobody, and logins that name everybody without Odyle.
    static async Task PatchStepScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var publishDelay = (DispatcherTimer)Field("publishDelay").GetValue(window)!; await w.Play(2);
        ReaderStep Step(StepKind kind) => window.Watch.Steps[(int)kind];
        async Task Login() { await Raise(w.Capture!, "Status", CaptureStatus.Waiting, "closed"); w.Found(2, connected: false); await w.Play(2); await Raise(w.Capture!, "Status", CaptureStatus.Listening, "up"); w.Found(); await w.Play(1); }
        async Task Load(bool named = true) { await Raise(w.Capture!, "LocationObserved", new GameLocation(1110, 1, 2, 3, 0, GameLocation.Load)); await w.Play(5); if (named) { await Raise(w.Capture!, "IdentityObserved", new GameIdentity(50, "Newcomer", 2304, "Lumiel", "GLOBAL_EU")); await w.Play(5); } publishDelay.Stop(); }
        var unread = new OdyleSnapshotObservation(515, null, [], false);
        // Nobody is named, with the value of the last run still on the card, and without any.
        foreach (var old in new[] { true, false })
        {
            if (!old) window.Attribution.Latest = null;
            await Login(); await Load(named: false); Check(Step(StepKind.Character).Text == "The game is loading", "a loading screen: " + Step(StepKind.Character).Text);
            await w.Play(110); Check(Step(StepKind.Character).State == StepState.Waits, "for two minutes: " + Step(StepKind.Character).Text); await w.Play(10);
            Check(Step(StepKind.Character) is { State: StepState.Fails, Text: "The game does not say which character you play" } && Step(StepKind.Reading).State == StepState.Waits, $"then it is not loading any more ({old}): " + Step(StepKind.Character).Text);
        }
        // Everybody is named, no snapshot comes.
        await Login(); await Load(); await Load(); Check(Step(StepKind.Reading) is { State: StepState.Waits, Text: "None yet" }, "two names: " + Step(StepKind.Reading).Text);
        await Load(); Check(Step(StepKind.Reading) is { State: StepState.Fails, Text: "The game does not say how much Odyle you have" } && Step(StepKind.Character).State == StepState.Works, "three without a snapshot: " + Step(StepKind.Reading).Text);
        await Raise(w.Capture!, "Candidate", Changed(480)); await Raise(w.Capture!, "IdentityObserved", new GameIdentity(50, "Newcomer", 2304, "Lumiel", "GLOBAL_EU")); await w.Play(1); Check(Step(StepKind.Reading).State == StepState.Works, "a change of Odyle is a reading: " + Step(StepKind.Reading).Text);
        // The value stays on the card through the next login, which brings none.
        await Login(); await Load(); Check(Step(StepKind.Reading).State == StepState.Waits && Step(StepKind.Reading).Text.StartsWith("480 Odyle at ", StringComparison.Ordinal), "the old value: " + Step(StepKind.Reading).Text); await Load(); await Load(); Check(Step(StepKind.Reading).State == StepState.Fails, "does not hide it: " + Step(StepKind.Reading).Text);
        // A snapshot without Odyle in it: a character that had some, and one that may be too low for it.
        await Login(); await Raise(w.Capture!, "SnapshotObserved", unread); await Load(); await Load(); await Load(); Check(Step(StepKind.Reading).State == StepState.Fails, "one that had Odyle: " + Step(StepKind.Reading).Text);
        Field("characters").SetValue(window, ((Character[])Field("characters").GetValue(window)!).Select(c => c with { Confirmed = false }).ToArray()); await w.Play(1); Check(Step(StepKind.Reading) is { State: StepState.Waits, Text: "The game's data holds no Odyle for this character" }, "one that never had: " + Step(StepKind.Reading).Text);
        // Joined in the middle, packets lost, asleep: the login's snapshot may have passed then.
        foreach (var (what, passed) in new (string, Func<Task>)[] { ("joined in the middle", () => Raise(w.Capture!, "Status", CaptureStatus.Midstream, "mid")), ("lost packets", () => Raise(w.Capture!, "Status", CaptureStatus.Resyncing, "lost")),
            ("asleep", async () => { Call(window, "Resumed", window, new Microsoft.Win32.PowerModeChangedEventArgs(Microsoft.Win32.PowerModes.Resume)); await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); }) })
        {
            await Login(); await passed(); for (var i = 0; i < 6; i++) await Load(); Check(Step(StepKind.Reading).State == StepState.Waits && window.Watch.Interrupted is null, what + ": " + Step(StepKind.Reading).Text);
        }
        // One of the game's connections given up while another goes on.
        w.Capture!.CountersOf("other").Streams.GivenUp = 1; await w.Play(1); Check(Step(StepKind.Game) is { State: StepState.Fails, Text: "Part of the game's data cannot be read" }, "a connection given up: " + Step(StepKind.Game).Text);
    }
    sealed class Unanswering : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 12 seconds elapsing.");
    }
    // Copy diagnostics: the steps and the counters, without anything that belongs to nobody else.
    static async Task ReportScenario(MainWindow window)
    {
        Check(((string)Call(window, "DiagnosticsReport")!).ReplaceLineEndings("\n").Contains("(kept on this PC only):\n  the reader has not run\n"), "a reader that has not run has no counters");
        var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); var wifi = w.Capture!.CountersOf("wifi"); wifi.Counted(1234, 5); wifi.Packets = 678;
        // Teammates and PvP opponents the reader heard of, and a connection's address, stay out.
        Call(window, "OnTeammates", w.Capture, new[] { "SecretMate" });
        new GameStreams(_ => { }, (_, _) => { }, wifi.Streams).Feed(new("192.0.2.77", 51515, "203.0.113.99", 13328), 1, 0x18, Encoding.UTF8.GetBytes("SecretPayload"));
        await w.Play(3); var report = (string)Call(window, "DiagnosticsReport")!;
        Check(report.Contains("Where reading stops:") && report.Contains("  Capture works: Reads 2 network adapters") && report.Contains("  Character works: Newcomer") && report.Contains("  Server works: Answers"), "the steps are in the report: " + report);
        Check(report.Contains("  Wi-Fi: 1,234 captured, 5 dropped (Npcap), 678 read by Odyle, opened 1×") && report.Contains("game data: 7 segments") && report.Contains("frames: 9 read, 0 refused, last one 0 s ago"), "and the counters: " + report);
        Check(new[] { "SecretMate", "SecretPayload", "192.0.2.77", "203.0.113.99", "51515", Environment.UserName + "\\", "token" }.All(secret => !report.Contains(secret, StringComparison.OrdinalIgnoreCase)), "nothing of other players, addresses or packets is: " + report);
        Check(!File.ReadAllText(Log.FilePath).Contains("dropped (Npcap)"), "the counters are never written to the log");
        // After the reader stopped they are still there.
        await (Task)Call(window, "StopReaderAsync")!; w.Capture = null; Check(((string)Call(window, "DiagnosticsReport")!).Contains("1,234 captured"), "a stopped reader keeps its last counters");
    }
    // Settings → Troubleshooting as the player sees it: everything fine, no game, no server, unchanged but fine.
    static async Task StepsScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var language in new[] { "en", "cs" })
            foreach (var picture in new[] { "fine", "no-game", "no-server", "unchanged", "no-npcap", "silent", "refused-character" })
            {
                Localizer.Use(language, null, System.Globalization.CultureInfo.GetCultureInfo(language == "cs" ? "cs-CZ" : "en-GB")); var window = NewWindow(); var probe = Npcap.Probe; Npcap.Probe = () => true;
                try
                {
                    var server = new FakeServer { Refusal = null }; using var w = await Watched(window, server); window.Attribution.GameName = "TestHero"; Field("realtime").SetValue(window, Listening(window.Link.Api!));
                    await w.Play(5);
                    if (picture == "no-game") { w.Found(2, connected: false); w.Sends = false; }
                    if (picture == "no-server") { window.Link.NeedsReconnect = true; Field("realtime").SetValue(window, null); }
                    if (picture == "unchanged") window.Attribution.ChangedAt = DateTime.Today.AddHours(DateTime.Now.Hour >= 15 ? 14.09 : 0.09);
                    if (picture == "silent") w.Sends = false;
                    if (picture == "refused-character")
                    {
                        server.CharacterRefusal = "You can keep up to 30 characters. Delete one you no longer play under My rooms & characters."; await Raise(w.Capture!, "CharacterChanged", 51UL); await Raise(w.Capture!, "Candidate", Loaded(500));
                        await Raise(w.Capture!, "IdentityObserved", new GameIdentity(51, "TestHero", 2304, "Lumiel", "GLOBAL_EU")); await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    }
                    if (picture == "no-npcap") { await (Task)Call(window, "StopReaderAsync")!; w.Capture = null; Call(window, "ShowNpcapProblem", new object[] { null! }); }
                    await w.Play(30); Call(window, "RenderSteps"); File.WriteAllText(Path.Combine(directory, $"{language}-{picture}-tooltip.txt"), w.Tile);
                    // Only the section: what stands above and below it in Settings is left out.
                    var settings = Settings(window); settings.MaxHeight = double.PositiveInfinity; var body = (StackPanel)settings.FindName("Body"); var at = body.Children.OfType<TextBlock>().First(t => t.Text == Localizer.T("TROUBLESHOOTING")); var from = body.Children.IndexOf(at);
                    for (var i = 0; i < body.Children.Count; i++) if (i != from && i != from + 1) body.Children[i].Visibility = Visibility.Collapsed;
                    Snapshot(settings, Path.Combine(directory, $"{language}-{picture}.png"), (int)settings.Width);
                    Field("realtime").SetValue(window, null);
                }
                finally { Npcap.Probe = probe; await Retire(window); }
            }
        Localizer.Use("en");
    }
    // A realtime client that says it is connected, without a connection.
    static RealtimeClient Listening(PartyApi api) { var client = new RealtimeClient(api, new FakeServer()); typeof(RealtimeClient).GetProperty("IsConnected")!.SetValue(client, true); return client; }
}
