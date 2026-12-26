using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// Compact mode's options, the locked position and hidden names in the window (#127). What is listed, what a note says and
// what a name turns into are the Core checks' (StripChecks, NameMaskChecks).
static partial class ReaderChecks
{
    static string[] StripNames(MainWindow window) => new[] { "CompactOwnPartyMates", "CompactOwnForceMates", "CompactMates" }.SelectMany(n => Flat(Control<ItemsControl>(window, n).ItemsSource)).Select(m => m.Name).ToArray();
    static IEnumerable<CompactMate> Flat(object? rows) => rows is not object[] list ? [] : list.SelectMany(r => r is MateBand band ? Flat(band.Items) : [(CompactMate)r]);
    static void Click(CheckBox box) { box.IsChecked = box.IsChecked != true; box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }

    static void StripOptionsScenario(MainWindow window)
    {
        var settings = Settings(window); var inert = new PacketCapture(); StripReads(window, inert);
        CheckBox Toggle(string name) => (CheckBox)settings.FindName(name); ComboBox players = (ComboBox)settings.FindName("StripPlayersInput"), layout = (ComboBox)settings.FindName("StripLayoutInput");
        bool Seen(string name) => Control<FrameworkElement>(window, name).Visibility == Visibility.Visible;
        try
        {
            // Nothing chosen: everything shows as before there was a choice, and nothing is saved.
            ShowStrip(window, StripRooms());
            Check(StripNames(window).SequenceEqual(["Lumina", "Kaelen", "Nyx", "Borin", "Tor"]) && Seen("CompactCubes") && Seen("CompactRefill") && Seen("CompactClock") && !Seen("CompactNote") && PreferencesStore.Load().Strip is null, "without a choice the strip is as before: " + string.Join(" ", StripNames(window)));
            Check((string)players.SelectedValue == "" && players.Items.Cast<LanguageChoice>().Select(c => c.Name).SequenceEqual(["Everyone in my rooms", "My party in the game", "Evening expedition", "Sunday raids"]) && (string)layout.SelectedValue == "row"
                && new[] { "StripCubesToggle", "StripTickToggle", "StripRunToggle", "StripStaleToggle" }.All(n => Toggle(n).IsChecked == true) && !((Expander)settings.FindName("StripOptions")).IsExpanded, "Settings offer everyone, your party and each room, folded away: " + string.Join(", ", players.Items.Cast<LanguageChoice>()));
            // The keyboard opens them, and reaches every choice from there.
            var folded = (Expander)settings.FindName("StripOptions"); var content = (FrameworkElement)settings.Content; settings.Content = null; using (var surface = new HwndSource(new HwndSourceParameters("strip check") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 340, Height = 1800 }) { RootVisual = content })
            {
                HostedCard.Settle(); Check(folded.Focusable && folded.IsTabStop, "Tab reaches the folded options"); folded.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, surface, 0, Key.Space) { RoutedEvent = Keyboard.KeyDownEvent }); HostedCard.Settle();
                Check(folded.IsExpanded && new FrameworkElement[] { players, layout, Toggle("StripCubesToggle"), Toggle("StripStaleToggle") }.All(c => c is { ActualHeight: > 10, Focusable: true }), "and Space opens them"); folded.IsExpanded = false; surface.RootVisual = null;
            }
            settings.Content = content;
            // Each switch, at once and remembered.
            Click(Toggle("StripCubesToggle")); Check(!Seen("CompactCubes") && Control<TextBlock>(window, "CompactRun").Inlines.Count == 2 && PreferencesStore.Load().Strip == new StripOptions(Cubes: false), "without cubes");
            Click(Toggle("StripTickToggle")); Check(!Seen("CompactRefill") && PreferencesStore.Load().Strip is { Tick: false }, "without the countdown");
            Click(Toggle("StripRunToggle")); Check(!Seen("CompactClock") && PreferencesStore.Load().Strip is { Run: false }, "without the run");
            Click(Toggle("StripStaleToggle")); Check(!StripNames(window).Contains("Tor") && StripNames(window).Length == 4 && PreferencesStore.Load().Strip is { Stale: false }, "without the players who are not live");
            Check(Control<FrameworkElement>(window, "CompactWords").Visibility == Visibility.Collapsed, "nothing under the value leaves no gap");
            // What is wrong still shows: the word of a value that is not live, the server, and what the steps of reading say.
            Field("activeCharacterId").SetValue(window, ""); window.Attribution.LatestAt = DateTimeOffset.UtcNow.AddMinutes(-1); Call(window, "RenderHero"); Check(Seen("CompactState") && Control<TextBlock>(window, "CompactState").Text == "stale" && Seen("CompactWords"), "a value that is not live says so");
            window.Link.NeedsReconnect = true; Call(window, "RenderCompact"); Check(Seen("CompactNote") && Control<TextBlock>(window, "CompactNote").Text == "Server unavailable · reconnecting.", "and so does a server that is gone"); window.Link.NeedsReconnect = false;
            Field("capture").SetValue(window, null); Npcap.Probe = () => false; Call(window, "ShowNpcapProblem", new object[] { null! }); Call(window, "FollowReader"); Call(window, "RenderCompact");
            Check(Control<TextBlock>(window, "CompactNote") is { Visibility: Visibility.Visible, Text: "Npcap is not installed", ToolTip: "Install Npcap; reading then starts by itself." }, "and a reader that cannot read: " + Control<TextBlock>(window, "CompactNote").Text);
            ((DispatcherTimer)Field("npcapTimer").GetValue(window)!).Stop(); Field("capture").SetValue(window, inert); Conn(window).AdapterOutdated = true; Call(window, "FollowReader"); Call(window, "RenderCompact");
            Check(Control<TextBlock>(window, "CompactNote").Text == "The server takes no readings from this version of Odyle", "and an update that is needed: " + Control<TextBlock>(window, "CompactNote").Text);
            Conn(window).AdapterOutdated = false; Call(window, "FollowReader"); Call(window, "RenderCompact"); Check(!Seen("CompactNote"), "and all is quiet once it works");
            // Whose players: a room, your party, a room you left.
            players.SelectedValue = "r2"; Check(StripNames(window).SequenceEqual(["Borin"]) && PreferencesStore.Load().Strip?.Players == "r2", "one room: " + string.Join(" ", StripNames(window)));
            ShowStrip(window, StripRooms()[..1], PreferencesStore.Load().Strip); Check(StripNames(window).Length == 3 && (string)players.SelectedValue == "" && players.Items.Count == 3, "a room that is gone is everyone again, in Settings too");
            Click(Toggle("StripStaleToggle")); Check(PreferencesStore.Load().Strip is { Players: "r2", Stale: true }, "another choice does not forget it");
            ShowStrip(window, StripRooms(), PreferencesStore.Load().Strip); Check(StripNames(window).SequenceEqual(["Borin"]) && (string)players.SelectedValue == "r2", "back in the room it is chosen again");
            players.SelectedValue = StripOptions.Party; Check(StripNames(window).SequenceEqual(["Lumina", "Kaelen"]), "your party: " + string.Join(" ", StripNames(window)));
            ShowStrip(window, StripRooms(inParty: false), PreferencesStore.Load().Strip); Check(StripNames(window).Length == 0 && Control<TextBlock>(window, "CompactNote").Text == "Odyle knows of no party of yours in the game." && Control<TextBlock>(window, "CompactNote").ToolTip is string help && help.Contains("What compact mode shows"), "no known party says so: " + Control<TextBlock>(window, "CompactNote").Text);
            players.SelectedValue = "";
            // Under each other: every chip on a line of its own, as wide as the others, inside the strip.
            var shell = (FrameworkElement)window.Content; double[] Lines()
            {
                ShowStrip(window, StripRooms(longNames: true), PreferencesStore.Load().Strip); HostedCard.Settle(); shell.Width = CompactStrip.Width; shell.Measure(new Size(CompactStrip.Width, double.PositiveInfinity)); shell.Arrange(new Rect(shell.DesiredSize)); shell.UpdateLayout();
                var chips = Visuals(Control<Border>(window, "CompactPanel")).OfType<PillBorder>().Where(p => p.DataContext is CompactMate).ToArray();
                Check(chips.Length == 5 && chips.All(c => c.TranslatePoint(new Point(c.ActualWidth, 0), shell).X <= CompactStrip.Width), "no chip reaches past the strip: " + string.Join(" ", chips.Select(c => c.ActualWidth.ToString("0"))));
                return chips.Select(c => c.TranslatePoint(new Point(0, 0), shell).Y).Distinct().ToArray();
            }
            Check(Lines().Length < 5, "side by side"); layout.SelectedValue = "column"; Check(Lines().Length == 5 && PreferencesStore.Load().Strip is { Column: true }, "under each other"); shell.Width = double.NaN;
            // Another start of Odyle.
            var again = new MainWindow(false); again.EndApp = (_, _) => { }; Check(((CheckBox)Settings(again).FindName("StripCubesToggle")).IsChecked == false && (string)((ComboBox)Settings(again).FindName("StripLayoutInput")).SelectedValue == "column", $"the next start keeps the choices: {((CheckBox)Settings(again).FindName("StripCubesToggle")).IsChecked} {((ComboBox)Settings(again).FindName("StripLayoutInput")).SelectedValue} {PreferencesStore.Load().Strip}"); _ = Retire(again);
        }
        finally { ((DispatcherTimer)Field("npcapTimer").GetValue(window)!).Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; window.Link.Api = null; }
    }
    // A preferences file of an installed version, and one with values nobody offers.
    static void StripPreferencesScenario()
    {
        Preferences Read(string json) { File.WriteAllText(PreferencesStore.FilePath, json); return PreferencesStore.Load(); }
        Check(Read("""{"StayOnTop":true,"CompactMode":true,"CompactHotkey":"Ctrl+Alt+K"}""") is { StayOnTop: true, CompactHotkey: "Ctrl+Alt+K", Strip: null, LockPosition: false, HideNames: false }, "a file from before the options loads, and changes nothing");
        Check(Read("""{"CompactMode":true,"Strip":{"Players":null}}""").Strip is { Column: false, Cubes: true, Tick: true, Run: true, Stale: true } part && part.Whose([new("r1", "A", 40, "", true)]) == "", "what a file leaves out is as before");
        Check(Read("""{"CompactMode":true,"Strip":{"Players":"nobody's","Column":true},"HideNames":true,"LockPosition":true}""") is { CompactMode: true, HideNames: true, LockPosition: true, Strip.Column: true }, "a room nobody knows breaks nothing");
        var window = new MainWindow(false); window.EndApp = (_, _) => { };
        Check((string)((ComboBox)Settings(window).FindName("StripPlayersInput")).SelectedValue == "" && window.Names.On && ((CheckBox)Settings(window).FindName("HideNamesToggle")).IsChecked == true && ((CheckBox)Settings(window).FindName("LockToggle")).IsChecked == true, "the window starts with it"); _ = Retire(window);
    }
    static void PositionLockScenario(MainWindow window)
    {
        // What a press on the header or the strip does, without moving anything.
        var moved = 0; Field("dragWindow").SetValue(window, () => { moved++; }); bool Drags() { var before = moved; return window.Drag(MouseButton.Left, MouseButtonState.Pressed) && moved == before + 1; }
        Check(!window.Drag(MouseButton.Right, MouseButtonState.Pressed) && !window.Drag(MouseButton.Left, MouseButtonState.Released) && moved == 0, "only the left button held down drags");
        var settings = Settings(window); var toggle = (CheckBox)settings.FindName("LockToggle"); var tray = TrayItem(window, "Lock"); bool Ticked() => (bool)tray.GetType().GetProperty("Checked")!.GetValue(tray)!;
        Check(toggle.IsChecked == false && !Ticked() && Drags() && Control<DockPanel>(window, "Header").ToolTip is null, "nothing is locked at first");
        Click(toggle); Check(Ticked() && !Drags() && PreferencesStore.Load().LockPosition && Control<DockPanel>(window, "Header").ToolTip as string == "Locked in its place · unlock it in the tray menu or in Settings", "locked in Settings, and the header says where to unlock it"); Check(!window.Drag(MouseButton.Left, MouseButtonState.Pressed) && moved == 1, "a locked card is not dragged: " + moved);
        Call(window, "SetCompact", true, false); Check(((string)Control<Border>(window, "CompactPanel").ToolTip).EndsWith("\nLocked in its place · unlock it in the tray menu or in Settings", StringComparison.Ordinal), "so does the strip"); Call(window, "SetCompact", false, false);
        // What makes the card larger still keeps it on its screen.
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(); window.Left = 100; window.Top = 700; Call(window, "Place", 300.0, 400.0, new ScreenArea(0, 0, 1900, 1000)); Check(window.Top == 600, "a locked card still stays on its screen: " + window.Top);
        tray.GetType().GetMethod("PerformClick")!.Invoke(tray, null); Check(Drags() && toggle.IsChecked == false && !PreferencesStore.Load().LockPosition && Control<DockPanel>(window, "Header").ToolTip is null, "the tray menu unlocks it");
    }

    // ----- Hidden names -----
    // Made up so that none of them is part of anything Odyle says.
    static readonly string[] secrets = ["Qvorimund", "Qvorinka", "Zlatobýl", "Zlatomíra", "Xerxibal", "Xerxilda", "Wuzmorda", "Wuzmordin", "Fjordulf", "Yggdraun", "Trpajzl", "Ubrmalt"];
    static string? Leak(IEnumerable<string> texts) => texts.FirstOrDefault(t => secrets.Any(s => t.Contains(s, StringComparison.OrdinalIgnoreCase)));
    // Every text of a window: what is written, tooltips, what a screen reader is told and the items of lists.
    static IEnumerable<string> Texts(DependencyObject root)
    {
        foreach (var at in Visuals(root).Concat(Tree(root)).Distinct())
        {
            if (at is Window titled) yield return titled.Title;
            if (at is TextBlock block) { yield return block.Text; yield return Shown(block); }
            if (at is System.Windows.Documents.Run run) yield return run.Text;
            if (at is ContentControl { Content: string content }) yield return content;
            if (at is HeaderedContentControl { Header: string header }) yield return header;
            if (at is TextBox box) yield return box.Text;
            if (at is ItemsControl list) foreach (var item in list.Items) yield return item is LanguageChoice or RunCharacter ? item.ToString()! : item is DependencyObject ? "" : item.ToString() ?? "";
            if (at is FrameworkElement element)
            {
                yield return element.ToolTip switch { string tip => tip, TextBlock tip => tip.Text + Shown(tip), _ => "" };
                yield return AutomationProperties.GetName(element); yield return AutomationProperties.GetHelpText(element);
            }
        }
    }
    static RoomSnapshot[] SecretRooms()
    {
        GameGroup ours = new("p1", "f1");
        RoomMember One(string user, string name, params Character[] characters) => new("m" + user, user, "reporter", name, characters, true);
        var you = One("u", "Qvorimund", Player("c1", "u", "Qvorinka", 390, job: "Chanter") with { GameGroup = ours }, Player("c2", "u", "Zlatomíra", 250, "saved", "Cleric"));
        return
        [
            new(new Room("r1", "Zlatobýl", 40, "owner", true, ["c1", "c2"]), [you, One("a", "Xerxibal", Player("a1", "a", "Xerxilda", 180) with { GameGroup = ours, Location = new Place(1110, 1, 2, 3, At: Stamp(DateTimeOffset.UtcNow.AddMinutes(-2))) }, Player("a2", "a", "Wuzmorda", 90, "stale")), One("b", "Wuzmordin", Player("b1", "b", "Wuzmordin", 60)), One("d", "Trpajzl", Player("d1", "d", "Trpajzl", 0, "unread"))],
                Stamp(DateTimeOffset.UtcNow), [new PlannedRun("run9", "Fire Temple", Stamp(DateTimeOffset.UtcNow.AddMinutes(14.5)), "Fjordulf brings Xerxilda", "a", ["u", "a", "b", "d"], ["b"], new() { ["u"] = "c2" }, [])], [new("Fire Temple", 80, false, 5)], roles),
            new(new Room("r2", "Fjordulf", 40, "reporter", true, ["c1"]), [you], Stamp(DateTimeOffset.UtcNow)),
        ];
    }
    static string TrayTip(MainWindow window) { var icon = typeof(Tray).GetField("icon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window.TrayIcon)!; return (string)icon.GetType().GetProperty("Text")!.GetValue(icon)!; }
    // The moment of the switch: everything is on screen with names, and after the click nothing is drawn again by the check.
    // What says a name in a line of its own (a refusal of the server, the reader's line) is there too.
    static void HiddenNamesSwitchScenario(MainWindow window)
    {
        var settings = Settings(window); var toggle = (CheckBox)settings.FindName("HideNamesToggle"); var inert = new PacketCapture();
        try
        {
            foreach (var compact in new[] { false, true })
            {
                StripReads(window, inert); var game = window.Attribution; game.GameName = "Qvorinka"; game.GameKey = game.DetectedKey = game.OwnerKey = "Qvorinka|2304"; game.ConnectionNamed = game.ConnectionRead = true; Field("accountName").SetValue(window, "Qvorimund");
                inert.Looked = new(2, Connected: true); Call(window, "FollowReader"); inert.CountersOf("wifi").Streams.Segments++; inert.CountersOf("wifi").Streams.Frames++;
                ((HashSet<string>)Field("openMates").GetValue(window)!).UnionWith(["a1", "a2", "b1"]); Field("altsOpened").SetValue(window, true); ShowStrip(window, SecretRooms(), compact: compact); Call(window, "ShowConnected", true); Call(window, "ShowAccount", "Qvorimund");
                Field("checklist").SetValue(window, new AccountTasks([new("t1", "u", "Give Xerxilda the key", "daily"), new("t2", "u", "Boss", "weekly", Character: "c1", CharacterName: "Qvorinka")], new(), Loaded: true)); Call(window, "RenderTasks"); Control<Border>(window, "TasksPanel").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                if (!compact) { Field("openRun").SetValue(window, "run9"); Field("runCountedAt").SetValue(window, default(DateTimeOffset)); Call(window, "RenderRunChip"); }
                const string refusal = "Xerxilda is not yours."; Field("publishFailure").SetValue(window, (ServerFact.Refused, refusal)); Call(window, "SetReaderState", Enum.Parse(typeof(MainWindow).GetNestedType("ReaderState", System.Reflection.BindingFlags.NonPublic)!, "Problem"), "The server refused the reading: " + refusal);
                Call(window, "Status", "Could not update the task: " + refusal); Call(window, "ShowAnnouncement", new Announcement("Yggdraun looks after the server.", "info")); Call(window, "RenderHero"); Call(window, "FollowReader"); Call(window, "RenderSteps");
                using (var hosted = Hosted(window))
                {
                    HostedCard.Settle(); string[] All() { HostedCard.Settle(); return [.. Texts(hosted.Source.RootVisual), .. Texts(settings), window.TaskbarItemInfo?.Description ?? "", TrayTip(window)]; }
                    if (compact) { var help = AutomationProperties.GetHelpText(Control<TextBlock>(window, "CompactValue")); Check(Leak([help]) is not null && All().Contains(help), "the sweep reads what a screen reader is told with the chip's number: " + help); }
                    var before = All().Count(t => Leak([t]) is not null); Click(toggle); var after = All(); Check(before > (compact ? 20 : 40) && Leak(after) is null, $"{(compact ? "the strip" : "the card")} at the moment of the switch, {before} texts with a name before: {Leak(after)?.ReplaceLineEndings(" / ")}");
                    if (!compact) Check(Control<TextBlock>(window, "ReadingLabel").Text == "Player 1 is not yours." && Control<TextBlock>(window, "PacketStateLabel").Text == "The server refused the reading: Player 1 is not yours." && ((string)Control<Button>(window, "ReaderChip").ToolTip).Contains("Player 1 is not yours", StringComparison.Ordinal), "the lines go on, masked: " + Control<TextBlock>(window, "ReadingLabel").Text + " / " + Control<Button>(window, "ReaderChip").ToolTip);
                    // Off and on again: nobody new was heard meanwhile, and the titles are masked all the same.
                    string Titles() => string.Join(" | ", ((TaskGroup[])Control<ItemsControl>(window, "TaskGroups").ItemsSource).SelectMany(g => g.Tasks).Select(t => t.Title));
                    Click(toggle); var shown = Titles(); Click(toggle); Check(shown == "Give Xerxilda the key | Boss" && Titles() == "Give Player 1 the key | Boss" && Leak(All()) is null, "switched off and on once more: " + shown + " / " + Titles() + Leak(All())?.ReplaceLineEndings(" / "));
                    Click(toggle); var back = All().Count(t => Leak([t]) is not null); Check(back > before / 2, $"switched off again, {back} texts name somebody");
                }
                // A character the server refuses: the step in Settings says its words.
                Field("publishFailure").SetValue(window, null); game.DetectedKey = ""; Conn(window).CharacterRefused = (game.GameKey, refusal); Call(window, "FollowReader"); Call(window, "RenderSteps"); Check(window.Watch.Steps[2].Text.Contains(refusal.TrimEnd('.'), StringComparison.Ordinal), "a refused character: " + window.Watch.Steps[2].Text);
                Click(toggle); Check(window.Watch.Steps[2].Text == "The server refused this character: Player 1 is not yours" && ((string)Control<Button>(window, "ReaderChip").ToolTip).Contains("Player 1", StringComparison.Ordinal), "and masked at once: " + window.Watch.Steps[2].Text);
                // The reader's last states in the copied report, said while names showed.
                var report = (string)Call(window, "DiagnosticsReport")!; var states = report[report.IndexOf("Last reader states:", StringComparison.Ordinal)..report.IndexOf("Log, last", StringComparison.Ordinal)]; Check(Leak([report]) is null && states.Contains("Problem · The server refused the reading: Player 1 is not yours.", StringComparison.Ordinal), "the reader's last states: " + states);
                Conn(window).CharacterRefused = null; Click(toggle); Call(window, "ShowAnnouncement", new object[] { null! });
            }
            // A start without the server: no account yet, and the game's character is read all the same.
            StripReads(window, inert); window.Link.Api = null; window.Link.RetryAt = DateTimeOffset.UtcNow.AddSeconds(15); Field("accountName").SetValue(window, ""); var played = window.Attribution; played.GameName = "Qvorinka"; played.GameKey = played.OwnerKey = "Qvorinka|2304"; Call(window, "RenderHero");
            var title = Shown(Control<TextBlock>(window, "HeroTitle")); Click(toggle); Check(title == "Qvorinka · offline" && Shown(Control<TextBlock>(window, "HeroTitle")) == "Character 1 · offline", "offline at the moment of the switch: " + title + " / " + Shown(Control<TextBlock>(window, "HeroTitle")));
            Click(toggle); window.Link.RetryAt = null; window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountName").SetValue(window, "Qvorimund");
            // An account without a character yet is what the tray's icon says.
            Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; Field("characters").SetValue(window, Array.Empty<Character>()); Field("currentCharacterId").SetValue(window, ""); Call(window, "RenderHero");
            Check(TrayTip(window) == "Odyle · Qvorimund", "the account on the tray's icon: " + TrayTip(window)); Click(toggle); Check(TrayTip(window) == "Odyle", "hidden: " + TrayTip(window));
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; window.Link.Api = null; }
    }
    // Answers like a server whose rooms take a while (Rooms) and one of whose rooms cannot be read (Broken): the checklist is
    // there before them. A ticked task comes back done.
    sealed class SlowRooms : HttpMessageHandler
    {
        static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);
        public TaskCompletionSource Rooms = new(); public RoomSnapshot[] Held = SecretRooms(); public string Broken = "", Ticked = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var route = request.RequestUri!.AbsolutePath; if (route.StartsWith("/api/odyle/snapshot/", StringComparison.Ordinal)) await Rooms.Task.WaitAsync(token);
            if (route == "/api/realtime" || Broken.Length > 0 && route.EndsWith("/snapshot/" + Broken, StringComparison.Ordinal)) return Json(HttpStatusCode.ServiceUnavailable, "{}");
            if (route == "/api/odyle/task") Ticked = await request.Content!.ReadAsStringAsync(token);
            return Json(HttpStatusCode.OK, route switch
            {
                "/api/odyle/session" => """{"sessionId":"s","sequence":0}""",
                "/api/collections/characters/records" => JsonSerializer.Serialize(new { items = Held[0].Members.First(m => m.User == "u").Characters }, web),
                "/api/odyle/rooms" => JsonSerializer.Serialize(new { rooms = Held.Select(s => s.Room), odylePerCube = 40 }, web),
                "/api/odyle/tasks" or "/api/odyle/task" => JsonSerializer.Serialize(new { tasks = new[] { new UserTask("t1", "u", "Give Xerxilda the key", "daily"), new UserTask("t2", "u", "Boss with Ubrmalt", "daily", Ticked.Contains("t2", StringComparison.Ordinal) ? Stamp(DateTimeOffset.UtcNow) : "") }, resets = new TaskResets(DateTimeOffset.UtcNow.AddHours(1).Hour), serverNow = DateTimeOffset.UtcNow.ToString("O") }, web),
                _ when route.StartsWith("/api/odyle/snapshot/", StringComparison.Ordinal) => JsonSerializer.Serialize(Held.First(s => route.EndsWith("/" + s.Room.Id, StringComparison.Ordinal)), web),
                _ => "{}",
            });
        }
    }
    // A start with names hidden and the checklist open: its titles wait for the rooms, which say whom to hide, and are said
    // again when somebody new is heard. A room that cannot be read takes no task away, only its title.
    static async Task HiddenNamesStartScenario(MainWindow window)
    {
        Npcap.Probe = () => false; var server = new SlowRooms { Broken = "r2" }; window.Names.On = true; Field("preferences").SetValue(window, ((Preferences)Field("preferences").GetValue(window)!) with { ShowTasks = true });
        TaskGroup[] Lists() => (TaskGroup[])Control<ItemsControl>(window, "TaskGroups").ItemsSource; string Titles() => string.Join(" | ", Lists().SelectMany(g => g.Tasks).Select(t => t.Title)); string Hint() => Control<TextBlock>(window, "TasksHint").Text;
        async Task Connect() { window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.Endpoint = "http://127.0.0.1:8090"; Field("connection").SetValue(window, new ConnectionState()); await (Task)Call(window, "ConnectAsync", new AuthResponse("token", new User("u", "Qvorimund")))!; await (Task)Call(window, "RefreshTasksAsync")!; }
        Task Refresh() => (Task)Call(window, "RefreshPartyAsync", new object[] { null! })!;
        try
        {
            window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Reminders.Settings = NotificationSettings.Default; ClearNotice(window);
            // The window shows and asks for the checklist before anybody said which rooms there are, and then before they are read.
            await (Task)Call(window, "RefreshTasksAsync")!; Check(((AccountTasks)Field("checklist").GetValue(window)!).Loaded && Lists().Length == 0 && Hint() == "Loading your checklist…", "before the rooms are listed the tasks wait, without a list that says there are none: " + Titles() + Hint());
            await Connect(); Call(window, "TickTasks"); await (Task)Call(window, "TaskRemindersAsync")!; Check(((Room[])Field("rooms").GetValue(window)!).Length == 2 && Lists().Length == 0 && Hint() == "Loading your checklist…" && Notice(window) is null, "the rooms are listed, but not read: " + Titles() + Notice(window));
            // The first fetch ended, but one of the rooms could not be read: the tasks are there without their titles, also to be ticked.
            server.Rooms.SetResult(); await Until(() => Titles().Length > 0, 200); Check(Titles() == "Task 1 | Task 2" && Hint().StartsWith("Tick a task", StringComparison.Ordinal), "a room that cannot be read takes no task away: " + Titles() + " / " + Hint());
            await (Task)Call(window, "TaskRemindersAsync")!; Check(Notice(window)?.Text == "Still open: Task 1, Task 2", "nor their reminder: " + Notice(window));
            await (Task)Call(window, "ToggleTaskAsync", Lists()[0].Tasks[1], true)!; Check(server.Ticked.Contains("\"t2\"", StringComparison.Ordinal) && Lists()[0].Tasks[1] is { Title: "Task 2", Done: true }, "ticked, it is the right one: " + server.Ticked);
            server.Broken = ""; await Refresh(); Check(Titles() == "Give Player 1 the key | Boss with Ubrmalt", "once every room is read the titles say whom Odyle knows: " + Titles());
            // Somebody a call to a run names, while the server's pause says who paused it: news without a refresh.
            Call(window, "ShowAnnouncement", new Announcement("Yggdraun checks the patch.", "info")); Call(window, "ShowAnnouncement_Click", window, new RoutedEventArgs()); Field("readerPaused").SetValue(window, true); Call(window, "RenderHero"); string Reason() => Control<TextBlock>(window, "ReadingLabel").Text; var said = Reason();
            async Task News(string topic, string json) => await (Task)Call(window, "OnNewsAsync", topic, RealtimeNews.Parse(JsonDocument.Parse(json).RootElement.Clone()))!;
            await News(RealtimeTopics.Own + "u", """{"invites":[{"runId":"x","roomId":"r1","room":"Zlatobýl","dungeon":"Fire Temple","startsAt":"","by":"Yggdraun"}]}"""); await News(RealtimeTopics.Presence + "r1", $$$"""{"seen":{"a1":"{{{Stamp(DateTimeOffset.UtcNow)}}}"}}""");
            Check(said == "Paused by the server · Yggdraun checks the patch." && Reason() == "Paused by the server · Player 4 checks the patch.", "the pause's reason once its name is heard: " + said + " / " + Reason()); Field("readerPaused").SetValue(window, false);
            // Somebody Odyle had not heard of joins the room: the titles and the message the player opened are said again.
            Call(window, "ShowAnnouncement", new Announcement("Ubrmalt looks after the server.", "info")); Call(window, "ShowAnnouncement_Click", window, new RoutedEventArgs()); var text = Control<TextBlock>(window, "AnnouncementText"); Check(text.Text.StartsWith("Ubrmalt", StringComparison.Ordinal), "a name Odyle never heard: " + text.Text);
            server.Held[0] = server.Held[0] with { Members = [.. server.Held[0].Members, new RoomMember("m9", "n", "reporter", "Ubrmalt", [])] }; await (Task)Call(window, "OnNewsAsync", RealtimeTopics.Room + "r1", new RealtimeNews(true, false, [], new Dictionary<string, string>()))!;
            Check(Titles() == "Give Player 1 the key | Boss with Player 5" && text.Text == "Player 5 looks after the server.", "a player who joins later: " + Titles() + " / " + text.Text);
            // A room just joined that cannot be read yet: the list stays, without titles, until it is.
            server.Held = [.. server.Held, new RoomSnapshot(new Room("r3", "Trpajzl", 40, "reporter", true), [], Stamp(DateTimeOffset.UtcNow))]; server.Broken = "r3"; await Refresh(); var joined = Titles(); server.Broken = ""; await Refresh();
            Check(joined == "Task 1 | Task 2" && Titles().StartsWith("Give Player 1", StringComparison.Ordinal), "a room just joined: " + joined + " / " + Titles());
            // Switched on while the rooms of a start are still read and the list is on screen: it does not go.
            await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!; Call(window, "SetHideNames", false, true); server.Rooms = new(); await Connect(); var open = Titles(); Call(window, "SetHideNames", true, true); Check(open.StartsWith("Give Xerxilda", StringComparison.Ordinal) && Titles() == "Task 1 | Task 2", "a list on screen stays: " + open + " / " + Titles());
            server.Rooms.SetResult(); await Until(() => Titles().StartsWith("Give Player 1", StringComparison.Ordinal), 200);
        }
        finally { await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!; window.Link.Heartbeat.Stop(); ((DispatcherTimer)Field("npcapTimer").GetValue(window)!).Stop(); }
    }
    static async Task HiddenNamesScenario(MainWindow window)
    {
        var settings = Settings(window); var server = new FakeServer { Refusal = null }; var inert = new PacketCapture(); StripReads(window, inert);
        window.Attribution.GameName = "Qvorinka"; window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "Qvorinka|2304"; Field("accountName").SetValue(window, "Qvorimund"); Field("maps").SetValue(window, new[] { new GameMap(1110, "Altgard") });
        window.Reminders.Settings = NotificationSettings.Default with { Kinds = new(Cap: true) }; var heard = new List<string>();
        void Told(string what) { if (window.LastNotice is { } notice) heard.Add(notice.Title + "\n" + notice.Text); else Fail("nothing was told of " + what); window.LastNotice = null; }
        // The game's data comes in, so the steps of reading name the character too.
        inert.Looked = new(2, Connected: true); window.Attribution.ConnectionNamed = window.Attribution.ConnectionRead = true; Call(window, "FollowReader"); inert.CountersOf("wifi").Streams.Segments++; inert.CountersOf("wifi").Streams.Frames++; Call(window, "FollowReader");
        async Task News(string json) => await (Task)Call(window, "OnNewsAsync", RealtimeTopics.Own + "u", RealtimeNews.Parse(JsonDocument.Parse(json).RootElement.Clone()))!;
        IEnumerable<string> Tray()
        {
            Call(window, "TrayMenuOpening"); yield return TrayTip(window);
            foreach (var item in new[] { TrayItem(window, "Status"), TrayItem(window, "Reader") }) yield return item.ToString()!;
            foreach (var item in (System.Collections.IEnumerable)TrayItem(window, "Characters").GetType().GetProperty("DropDownItems")!.GetValue(TrayItem(window, "Characters"))!) yield return item.ToString()!;
        }
        // Every state the names come out in, with everything opened that opens.
        IEnumerable<(string Where, string[] Texts)> Everywhere()
        {
            foreach (var compact in new[] { false, true })
            {
                ((HashSet<string>)Field("openMates").GetValue(window)!).UnionWith(["a1", "a2", "b1"]); Field("altsOpened").SetValue(window, true); ShowStrip(window, SecretRooms(), compact: compact); Call(window, "ShowConnected", true);
                // Your characters as read since the rooms were, which the run then counts with, and the checklist beside the card.
                Field("characters").SetValue(window, ((Character[])Field("characters").GetValue(window)!).Select(c => c with { LastReadingAt = Stamp(DateTimeOffset.UtcNow) }).ToArray()); Control<Border>(window, "TasksPanel").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                Field("checklist").SetValue(window, new AccountTasks([new("t1", "u", "Give Xerxilda the key", "daily"), new("t2", "u", "Boss", "weekly", Character: "c1", CharacterName: "Qvorinka")], new(), Loaded: true, Problem: null)); Call(window, "RenderTasks");
                if (!compact) { Field("openRun").SetValue(window, "run9"); Field("runCountedAt").SetValue(window, default(DateTimeOffset)); Call(window, "RenderRunChip"); }
                using var hosted = Hosted(window); HostedCard.Settle(); yield return (compact ? "strip" : "card", [.. Texts(hosted.Source.RootVisual), window.TaskbarItemInfo?.Description ?? ""]);
                foreach (var name in compact ? new[] { "CompactOwnPartyMates", "CompactMates" } : ["PartyList", "AltList", "RunPlayers", "TaskGroups"]) yield return (name + " as a screen reader hears it", [.. Heard(UIElementAutomationPeer.CreatePeerForElement(Control<ItemsControl>(window, name)))]);
            }
            Call(window, "SetCompact", false, false); Call(window, "FollowReader"); Call(window, "RenderSteps"); yield return ("Settings", [.. Texts(settings), .. settings.FindName("SharingList") is ItemsControl sharing ? sharing.Items.Cast<object>().Select(i => i.ToString()!) : []]);
            yield return ("the tray", [.. Tray()]);
        }
        void Sweep(string when, bool hidden) { foreach (var (where, texts) in Everywhere()) Check(Leak(texts) is null == hidden, $"{when}, {where}: {(!hidden ? "" : Leak(texts)?.ReplaceLineEndings(" / "))}{(hidden ? "" : "no name shows, so the sweep finds nothing")}"); }
        try
        {
            Call(window, "ShowAccount", "Qvorimund"); Field("preferences").SetValue(window, ((Preferences)Field("preferences").GetValue(window)!) with { DiscordStatus = true });
            Sweep("shown", hidden: false);
            var toggle = (CheckBox)settings.FindName("HideNamesToggle"); Click(toggle); Check(PreferencesStore.Load().HideNames && window.Names.On, "one switch, remembered"); Sweep("hidden", hidden: true);
            // A player keeps the name in the mask whatever the order, and when the switch went off and on.
            ShowStrip(window, SecretRooms()); var names = StripNames(window); Check(names.SequenceEqual(["Player 1", "Player 2", "Player 1 (2)"]), "the strip tells the players apart: " + string.Join(", ", names));
            var other = SecretRooms(); other[0] = other[0] with { Members = [.. other[0].Members.Reverse()] }; Click(toggle); Click(toggle); ShowStrip(window, other); Check(StripNames(window).Order().SequenceEqual(names.Order()), "in another order they are the same: " + string.Join(", ", StripNames(window)));
            Check(Shown(Control<TextBlock>(window, "HeroTitle")) == "Character 1 · Lumiel" && ((TextBlock)settings.FindName("AccountDetail")).Text == "Signed in via Discord.", "your own character and account: " + Shown(Control<TextBlock>(window, "HeroTitle")));
            Check(ReferenceEquals(((TextBlock)settings.FindName("HideNamesNote")).Foreground, window.FindResource("Amber")) && ((TextBlock)settings.FindName("HideNamesNote")).Text.Contains("Discord status (it shows your character's name, portrait and armory link)"), "Settings say what it does not reach, in amber while the Discord status is on");
            Check(window.Watch.Steps[2].Text == "Character 1", "the steps of reading: " + window.Watch.Steps[2].Text);
            // Titles and lines for a character that is not saved, is read offline or has no Odyle yet, and the questions Odyle asks.
            string Title() { Call(window, "RenderHero"); return Control<TextBlock>(window, "HeroTitle") is var title ? Shown(title) : ""; }
            window.Attribution.DetectedKey = ""; var unsaved = Title(); window.Attribution.DetectedKey = "Qvorinka|2304"; var paired = window.Link.Api; window.Link.Api = null; window.Link.RetryAt = DateTimeOffset.UtcNow.AddSeconds(15); var offline = Title(); window.Link.Api = paired; window.Link.RetryAt = null;
            var reading = window.Attribution.Latest; window.Attribution.Latest = null; window.Attribution.OdyleMissingKey = "Qvorinka|2304"; Call(window, "RenderHero"); var none = Control<TextBlock>(window, "ReadingLabel").Text; window.Attribution.Latest = reading; window.Attribution.OdyleMissingKey = ""; Call(window, "RenderHero");
            Check((unsaved, offline, none) == ("Character 1 · not saved", "Character 1 · offline", "No Odyle on Character 1 yet · it may unlock at level 22."), "the card's own lines: " + (unsaved, offline, none));
            var asked = new[] { (string)Call(window, "QuitQuestion", "Qvorinka")!, (string)Call(window, "PairQuestion", "party.example")! }; Check(Leak(asked) is null && asked[0].StartsWith("Quit Odyle? It stops reading Character 1,", StringComparison.Ordinal) && asked[1].EndsWith("This replaces this PC's current pairing.", StringComparison.Ordinal), "the questions: " + string.Join(" / ", asked));
            Field("gamePresent").SetValue(window, true); Check(((DiscordActivity?)Call(window, "PresenceNow"))?.Details == "Qvorinka · 390 Odyle", "and that is so: Discord goes on with the character: " + ((DiscordActivity?)Call(window, "PresenceNow"))?.Details);
            // Every notification that names somebody or holds words somebody wrote.
            Call(window, "SetCompact", false, false); ClearNotice(window); Call(window, "CheckReminders"); Told("a planned run");
            var waited = SecretRooms(); waited[0] = waited[0] with { Runs = [waited[0].Runs![0] with { Waiting = ["u"] }] }; Call(window, "TellSeats", waited, SecretRooms()); Told("a place");
            var at = Stamp(DateTimeOffset.UtcNow.AddMinutes(5));
            foreach (var (what, json) in new[]
            {
                ("a call", $$"""{"invites":[{"runId":"x","roomId":"r1","room":"Zlatobýl","dungeon":"Fire Temple","startsAt":"{{at}}","by":"Xerxibal","now":true}]}"""), ("an invitation of a stranger", $$"""{"invites":[{"runId":"y","roomId":"r9","room":"Trpajzl","dungeon":"Fire Temple","startsAt":"{{at}}","by":"Yggdraun"}]}"""),
                ("a ready party", """{"partyReady":[{"runId":"x","roomId":"r1","room":"Zlatobýl","dungeon":"Fire Temple","of":5}]}"""), ("the cap", """{"capAlerts":[{"characterId":"c2","characterName":"Zlatomíra","state":"full","base":840,"cap":840,"settled":true,"tick":15}]}"""),
                ("enough", """{"affordAlerts":[{"characterId":"c2","characterName":"Zlatomíra","value":90,"dungeons":[{"name":"Fire Temple","cost":80}]}]}"""), ("short", $$"""{"shortAlerts":[{"runId":"x","roomId":"r1","room":"Zlatobýl","dungeon":"Fire Temple","startsAt":"{{at}}","characterId":"c1","characterName":"Qvorinka","cost":80,"expected":60,"missing":20}]}"""),
                ("entries", $$"""{"entryAlerts":[{"server":"Lumiel","region":"GLOBAL_EU","resetAt":"{{at}}","entries":[{"name":"ludra","left":2,"characterId":"c1","characterName":"Qvorinka"}]}]}"""), ("the operators' warning", """{"announcement":{"text":"Yggdraun looks after the server.","level":"warning"}}"""),
            }) { await News(json); Told(what); }
            Field("checklist").SetValue(window, new AccountTasks([new("t1", "u", "Give Xerxilda the key", "daily")], new(DateTimeOffset.UtcNow.AddHours(1).Hour), Loaded: true, FetchedAt: DateTimeOffset.UtcNow)); await (Task)Call(window, "TaskRemindersAsync")!; Told("open tasks");
            Check(Leak(heard) is null && heard.Count == 11 && heard[0].Contains("Room 1") && !heard[0].Contains("brings"), "no notification names anybody, and a run's note is left out: " + Leak(heard) + " / " + string.Join(" / ", heard).ReplaceLineEndings(" "));
            Check(heard[2].StartsWith("Player 1 calls the party to Fire Temple\nRoom 1", StringComparison.Ordinal), "somebody known by the name alone is the same player: " + heard[2]);
            // The operators' message: hidden until asked for, then without the names Odyle knows, and hidden again with the next.
            var bar = Control<Border>(window, "AnnouncementBar"); var text = Control<TextBlock>(window, "AnnouncementText"); var show = Control<Button>(window, "AnnouncementShow");
            Check(bar.Visibility == Visibility.Visible && text.Text == "Message from the server's operators · it may name somebody, so it waits here." && show.Visibility == Visibility.Visible, "the message waits: " + text.Text);
            using (var hosted = Hosted(window)) { HostedCard.Settle(); Check(text.ActualHeight > 25 && show.TranslatePoint(new Point(0, show.ActualHeight), bar).Y <= bar.ActualHeight && show.TranslatePoint(new Point(0, 0), bar).Y >= 0, $"it fits the card with its button: {text.ActualHeight:0} in {bar.ActualHeight:0}"); }
            Call(window, "ShowAnnouncement", new Announcement("Xerxilda's room is closed.", "info")); show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Check(text.Text == "Player 1's room is closed." && show.Visibility == Visibility.Collapsed, "asked for, it is read: " + text.Text);
            Field("readerPaused").SetValue(window, true); Call(window, "ShowAnnouncement", new Announcement("Yggdraun checks the patch.", "info")); Call(window, "RenderHero");
            Check(bar.Visibility == Visibility.Visible && Control<TextBlock>(window, "ReadingLabel").Text == "Paused by the server · reading resumes by itself when the operators allow it again.", "a pause does not say why, but offers it: " + Control<TextBlock>(window, "ReadingLabel").Text);
            Field("readerPaused").SetValue(window, false); Call(window, "ShowAnnouncement", new object[] { null! });
            // Lines that say a name: a character no server is known for, a server's own words, and one that was there before the switch.
            Click(toggle); Call(window, "Status", "Detected Qvorinka, but its server (9999) is not supported yet. Its Odyle is not saved."); Click(toggle); Check(Control<TextBlock>(window, "StatusLabel").Text.StartsWith("Detected Character 1, but", StringComparison.Ordinal), "a line from before the switch: " + Control<TextBlock>(window, "StatusLabel").Text);
            Call(window, "Status", "");
            window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.SessionId = "s"; server.CharacterRefusal = "Yggdraun plays Fjordulf already."; window.Attribution.DetectedKey = "";
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Trpajzl", 2304, "Lumiel", "GLOBAL_EU"))!; Call(window, "FollowReader"); Call(window, "RenderSteps");
            var refused = Texts((DependencyObject)window.Content).Concat(Texts(settings)).ToArray(); Check(Leak(refused) is null && Control<TextBlock>(window, "StatusLabel").Text == "Could not save the detected character: Server returned 400.", "words of the server Odyle does not know: " + Leak(refused) + " " + Control<TextBlock>(window, "StatusLabel").Text);
            // The log while they are hidden, and the copied report with lines from before, also of an earlier run.
            Log.Info("Decoder: own character Ubrmalt, server 2304 (Lumiel, GLOBAL_EU), class 25."); Log.Info("Notification: Ubrmalt caps soon"); Log.Info("Announcement from the server: Ubrmalt\nlooks after Ubrmalt."); Log.Info("Took over Ubrmalt (390 Odyle) from before the restart."); Log.Info("Xerxildina místnost");
            var report = (string)Call(window, "DiagnosticsReport")!; Check(Leak([report]) is null && report.Contains("Decoder: own character [name], server 2304") && report.Contains("Notification: [left out, names are hidden]"), "the copied report: " + Leak(report.Split('\n')));
            // A player called as a word of the log: what the report takes out of it for everybody goes first.
            var called = SecretRooms(); called[0] = called[0] with { Members = [called[0].Members[0], called[0].Members[1] with { DisplayName = "User" }, called[0].Members[2] with { DisplayName = "Account" }] }; ShowStrip(window, called, compact: false);
            Log.Info(@"The Start with Windows entry now points at C:\Users\somebody\AppData\Local\Odyle\Odyle.exe."); Log.Info("Connected to https://party.example as account abcdefghijklmno on device \"DESKTOP-CHECK\"."); Call(window, "SetReaderState", Enum.Parse(typeof(MainWindow).GetNestedType("ReaderState", System.Reflection.BindingFlags.NonPublic)!, "Problem"), @"C:\Users\somebody\x");
            report = (string)Call(window, "DiagnosticsReport")!; Check(!report.Contains("somebody") && !report.Contains("abcdefghijklmno") && !report.Contains("DESKTOP-CHECK") && Leak([report]) is null, "players called User and Account leave no personal data in the report: " + string.Join(" / ", report.Split('\n').Where(l => l.Contains("somebody") || l.Contains("party.example"))));
            Click(toggle); Check(((string)Call(window, "DiagnosticsReport")!).Contains("own character Ubrmalt") && Shown(Control<TextBlock>(window, "HeroTitle")).StartsWith("Qvorinka", StringComparison.Ordinal), "switched off, the names are back");
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; window.Link.Api = null; window.Link.SessionId = ""; ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop(); }
    }
}
