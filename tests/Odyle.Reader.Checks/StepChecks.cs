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
        await Until(() => server.Reports > 0, 200); w.Capture.CountersOf("wifi").Description = "Wi-Fi"; w.Capture.CountersOf("wifi").HandleOpened();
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
        Call(window, "RenderSteps"); rows = list.Items.Cast<StepRow>().ToArray(); Check(rows[1].Text.Contains(" · last worked at ") && rows[1].HelpVisibility == Visibility.Visible && ReferenceEquals(rows[1].Ink, window.FindResource("Rose")) && rows[3].Text.StartsWith("825 Odyle at ", StringComparison.Ordinal), "the list says since when and what helps: " + rows[1].Text + " / " + rows[3].Text);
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
        window.Link.NeedsReconnect = false; await w.Play(90); ClearNotice(window); window.Link.NeedsReconnect = true; await w.Play(299);
        w.Time += TimeSpan.FromSeconds(3); TickShown(window); await w.Play(60); Check(Notice(window) is null, "nor when the card on the screen shows it: " + Notice(window));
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
        w.GameProcess = true; await w.Play(295); Check(Notice(window) is null, "the game just started: " + Notice(window));
        await w.Play(30); Check(Notice(window) is { Title: "Odyle cannot read the game" } told && told.Text.StartsWith("Npcap is not installed · since ", StringComparison.Ordinal) && told.Text.EndsWith("\nInstall Npcap; reading then starts by itself.", StringComparison.Ordinal), "five minutes of the game without it: " + Notice(window));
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
            foreach (var picture in new[] { "fine", "no-game", "no-server", "unchanged", "no-npcap", "silent" })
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
