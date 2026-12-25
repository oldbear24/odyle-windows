using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// Compact mode's options and the locked position in the window (#127). What is listed and what a note says are the Core
// checks' (StripChecks).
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
    static void PositionLockScenario(MainWindow window)
    {
        var settings = Settings(window); var toggle = (CheckBox)settings.FindName("LockToggle"); var tray = TrayItem(window, "Lock"); bool Ticked() => (bool)tray.GetType().GetProperty("Checked")!.GetValue(tray)!;
        Check(toggle.IsChecked == false && !Ticked() && window.Drags(MouseButton.Left, MouseButtonState.Pressed) && Control<DockPanel>(window, "Header").ToolTip is null, "nothing is locked at first");
        Click(toggle); Check(Ticked() && !window.Drags(MouseButton.Left, MouseButtonState.Pressed) && PreferencesStore.Load().LockPosition && Control<DockPanel>(window, "Header").ToolTip as string == "Locked in its place · unlock it in the tray menu or in Settings", "locked in Settings, and the header says where to unlock it");
        Call(window, "SetCompact", true, false); Check(((string)Control<Border>(window, "CompactPanel").ToolTip).EndsWith("\nLocked in its place · unlock it in the tray menu or in Settings", StringComparison.Ordinal), "so does the strip"); Call(window, "SetCompact", false, false);
        // What makes the card larger still keeps it on its screen.
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(); window.Left = 100; window.Top = 700; Call(window, "Place", 300.0, 400.0, new ScreenArea(0, 0, 1900, 1000)); Check(window.Top == 600, "a locked card still stays on its screen: " + window.Top);
        tray.GetType().GetMethod("PerformClick")!.Invoke(tray, null); Check(window.Drags(MouseButton.Left, MouseButtonState.Pressed) && toggle.IsChecked == false && !PreferencesStore.Load().LockPosition && Control<DockPanel>(window, "Header").ToolTip is null, "the tray menu unlocks it");
    }

}
