using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// "Your characters" by the natural cap (#125) as the window shows and keeps it: the choice, the tray, a restart, a second
// passing, and the previews. What the rows say and their order are Roster's, in the Core checks.
static partial class ReaderChecks
{
    // One of your characters, its reading so many hours old.
    static Character Own(string id, string name, int natural, int items, double hours, int? cap = 840) =>
        new(id, "u", name, "Lumiel", "GLOBAL_EU", natural + items, true, true, Stamp(DateTimeOffset.UtcNow.AddHours(-hours)), "", "packet", new(natural, items), AnsweredCap: cap);
    static RosterRow[] Alts(MainWindow window) => Control<ItemsControl>(window, "AltList").Items.Cast<AltRow>().Select(r => r.Row).ToArray();
    static Label[] AltLabels(MainWindow window) => Visuals(Control<ItemsControl>(window, "AltList")).OfType<Label>().ToArray();
    static string AltNames(MainWindow window) => string.Join(" ", Alts(window).Select(r => r.Name));
    // The tray's rows as its menu opens. (WinForms items are read through reflection: the checks reference WPF only.)
    static string[] TrayRows(MainWindow window)
    {
        Call(window, "TrayMenuOpening"); var item = typeof(Tray).GetField("Characters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window.TrayIcon)!;
        return ((System.Collections.IEnumerable)item.GetType().GetProperty("DropDownItems")!.GetValue(item)!).Cast<object>().Select(row => (string)row.GetType().GetProperty("Text")!.GetValue(row)!).ToArray();
    }
    // A second passing as on a card that is on screen (the checks' window never is).
    static void TickShown(MainWindow window)
    {
        var flag = Enum.Parse(typeof(UIElement).Assembly.GetType("System.Windows.CoreFlags")!, "IsVisibleCache");
        void Visible(bool on) => typeof(UIElement).GetMethod("WriteFlag", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [flag, on]);
        Visible(true);
        try { Check(window.IsVisible, "the window counts as shown"); Call(window, "Tick"); } finally { Visible(false); }
    }
    // A press as the mouse and Space make it: the choice checks itself, then its click is raised.
    static void Press(MainWindow window, string choice) => typeof(System.Windows.Controls.Primitives.ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Control<RadioButton>(window, choice), null);
    static async Task CharactersByCapScenario(MainWindow window)
    {
        Character[] mine = [Own("c1", "TestHero", 300, 0, 0.1), Own("c2", "Rich", 100, 1900, 5), Own("c3", "Near", 800, 0, 1)];
        void Fill(MainWindow on)
        {
            on.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(on, "u"); Field("characters").SetValue(on, mine.ToArray()); Field("currentCharacterId").SetValue(on, "c1"); Call(on, "RenderHero");
        }
        Fill(window); RadioButton byOdyle = Control<RadioButton>(window, "AltByOdyle"), byCap = Control<RadioButton>(window, "AltByCap");
        Check(!Seen(window, "AltPanel"), "the choice waits with the list"); Click(window, "AltToggle");
        Check(Seen(window, "AltPanel") && byOdyle.IsChecked == true && byCap.IsChecked == false && AltNames(window) == "Rich Near TestHero", "opened, the highest Odyle is first: " + AltNames(window));
        Check(byOdyle.Focusable && byCap.Focusable && byCap.IsTabStop && KeyboardNavigation.GetAcceptsReturn(byCap) && (string)byCap.Content == "Natural cap soonest", "the keyboard reaches the choice, and Enter makes it as Space does");
        using (var hosted = Hosted(window))
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(byCap);
            Check(peer.GetName() == "Natural cap soonest" && peer.GetAutomationControlType() == AutomationControlType.RadioButton, "a screen reader hears a choice of two: " + peer.GetName());
            byCap.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); HostedCard.Settle();
            Check(byCap.IsChecked == true && byOdyle.IsChecked == false && AltNames(window) == "Near TestHero Rich", "chosen, the natural cap soonest is first: " + AltNames(window));
            var rows = AltLabels(window);
            Check(rows.Length == 3 && rows.All(l => !l.Focusable) && UIElementAutomationPeer.CreatePeerForElement(rows[0]).GetName() == Alts(window)[0].Line && Alts(window)[0].Line.StartsWith("Near · play first · ≈ pool full in ", StringComparison.Ordinal), "a row for screen readers: " + AutomationProperties.GetName(rows[0]));
            // A screen reader selects it without a click.
            ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(byOdyle).GetPattern(PatternInterface.SelectionItem)).Select();
            Check(byOdyle.IsChecked == true && AltNames(window) == "Rich Near TestHero" && !PreferencesStore.Load().CharactersByCap, "chosen by a screen reader, it sorts and is saved: " + AltNames(window));
            ((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).Select();
            Check(AltNames(window) == "Near TestHero Rich" && PreferencesStore.Load().CharactersByCap, "and back: " + AltNames(window));
            // What changes in a row changes in place, also when it moves: a tooltip on it stays open and a reader keeps its
            // place, and the rows beside it are left alone.
            HostedCard.Settle(); rows = AltLabels(window); var tips = 0; rows[2].DataContextChanged += (_, _) => tips++;
            Field("characters").SetValue(window, new[] { mine[0], mine[1], Own("c3", "Near", 40, 0, 1) }); Call(window, "RenderHero"); HostedCard.Settle(); var moved = AltLabels(window);
            Check(AltNames(window) == "TestHero Rich Near" && ReferenceEquals(moved[0], rows[1]) && ReferenceEquals(moved[1], rows[2]) && ReferenceEquals(moved[2], rows[0]) && tips == 0, "the rows are the same ones in their new order: " + AltNames(window));
            Check(AutomationProperties.GetName(moved[2]) == Alts(window)[2].Line && (string)moved[2].ToolTip == Alts(window)[2].Hint && Alts(window)[2].Odyle == "40" && Visuals(moved[2]).OfType<TextBlock>().Any(t => t.Text == Alts(window)[2].Time), "and say what is new: " + AutomationProperties.GetName(moved[2]));
            Field("characters").SetValue(window, new[] { mine[1] , mine[0] }); Call(window, "RenderHero"); HostedCard.Settle();
            Check(AltLabels(window).SequenceEqual([rows[1], rows[2]]), "one that is gone takes only its own row"); Field("characters").SetValue(window, mine.ToArray()); Call(window, "RenderHero");
        }
        Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)), "the tray lists the same rows in the same order: " + string.Join(" | ", TrayRows(window)));
        Check((string)Field("currentCharacterId").GetValue(window)! == "c1" && ((string)Field("heroTitle").GetValue(window)!).StartsWith("TestHero", StringComparison.Ordinal) && Control<TextBlock>(window, "ValueLabel").Text == "300", "the character on the card stays: " + Field("heroTitle").GetValue(window));
        // A second passing while the list shows, also with the reader stopped; closed or in compact mode it counts nothing.
        Field("characters").SetValue(window, new[] { mine[0], mine[1], Own("c3", "Near", 840, 0, 1) }); TickShown(window);
        Check(Alts(window)[0] is { Name: "Near", Time: "full" }, "a second passing brings the list up to date: " + Alts(window)[0].Time);
        Field("characters").SetValue(window, mine.ToArray()); Call(window, "SetCompact", true, false); TickShown(window);
        Check(Alts(window)[0].Time == "full", "in compact mode the list is not counted"); Call(window, "SetCompact", false, false);
        Check(Alts(window)[0].Time.StartsWith("≈ full in ", StringComparison.Ordinal), "and is up to date once the card is back"); Click(window, "AltToggle"); TickShown(window);
        Check(!Seen(window, "AltPanel") && Alts(window).Length == 0, "closed again, the choice goes with the list");
        // The next start has the choice, on the card and in the tray, and one click takes it back.
        Check(PreferencesStore.Load().CharactersByCap, "the choice is saved");
        var next = NewWindow();
        try
        {
            Fill(next); Check(TrayRows(next)[0].StartsWith("Near · ", StringComparison.Ordinal), "after a restart the tray has it before the list was ever opened"); Click(next, "AltToggle");
            Check(Control<RadioButton>(next, "AltByCap").IsChecked == true && AltNames(next) == "Near TestHero Rich", "after a restart the card has it: " + AltNames(next));
            Press(next, "AltByOdyle");
            Check(AltNames(next) == "Rich Near TestHero" && !PreferencesStore.Load().CharactersByCap && TrayRows(next)[0].StartsWith("Rich · ", StringComparison.Ordinal), "and back again: " + AltNames(next));
        }
        finally { next.Link.Api = null; await Retire(next); }
        // A file from before the choice keeps everything else; one with a setting this build does not know loads too, which
        // is how an older build reads the new file.
        File.WriteAllText(PreferencesStore.FilePath, """{"StayOnTop":true,"Language":"cs","SeenVersion":"1.9.0"}""");
        Check(PreferencesStore.Load() is { CharactersByCap: false, StayOnTop: true, Language: "cs", SeenVersion: "1.9.0" }, "an older preferences file");
        File.WriteAllText(PreferencesStore.FilePath, """{"StayOnTop":true,"CharactersByCap":true,"SomethingNewer":{"a":1}}""");
        Check(PreferencesStore.Load() is { CharactersByCap: true, StayOnTop: true }, "a newer one"); File.Delete(PreferencesStore.FilePath);
        Check(PreferencesStore.Load() is { CharactersByCap: false }, "and none");
        Check(JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(new Preferences(CharactersByCap: true))) == new Preferences(CharactersByCap: true), "what is saved is read back");
        window.Link.Api = null;
    }

    // The character being played goes by the live reading the card shows, which the server does not have yet; one whose
    // owner is not decided is nobody's.
    static void CharactersLiveScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("capture").SetValue(window, new PacketCapture());
        Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 800, 0, 1), Own("c2", "Next", 790, 0, 1) }); Field("currentCharacterId").SetValue(window, "c1");
        window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(40, OdyleDecoder.Version) { Base = 40, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow;
        try
        {
            Call(window, "RenderHero"); Click(window, "AltToggle");
            Check(Control<TextBlock>(window, "ValueLabel").Text == "40" && Alts(window) is [{ Name: "Next", First: true }, { Name: "TestHero", Odyle: "40", First: false, Level: CapLevel.None }] && Alts(window)[1].Rest.EndsWith(" · just now", StringComparison.Ordinal), "spent just now, it is no longer the one to play: " + string.Join(" | ", Alts(window).Select(r => r.Line)));
            Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)), "in the tray too");
            // Logging into the one marked keeps its mark, and so does its reading once saved, though both read it full anew.
            Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 830, 0, 30), Own("c2", "Next", 840, 0, 5) }); window.Attribution.OwnerKey = ""; Call(window, "RenderHero"); var before = Alts(window).Single(r => r.First).Name;
            window.Attribution.Latest = new PacketCandidate(840, OdyleDecoder.Version) { Base = 840, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow; window.Attribution.OwnerKey = "TestHero|2304"; Call(window, "RenderHero"); var login = Alts(window).Single(r => r.First).Name;
            Call(window, "UpdateCharacterInList", Own("c1", "TestHero", 840, 0, 0)); Call(window, "RenderHero");
            var after = Alts(window).Single(r => r.First).Name;
            Check(before == "TestHero" && login == before && after == before && TrayRows(window).Any(r => r.StartsWith("TestHero · play first", StringComparison.Ordinal)), $"the mark stays with the one logged into: {before}, {login}, {after}");
            Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 800, 0, 1), Own("c2", "Next", 790, 0, 1) });
            window.Attribution.OwnerKey = ""; Call(window, "RenderHero");
            Check(Alts(window) is [{ Name: "TestHero", Odyle: "800" }, _], "a reading nobody owns yet is not given to it: " + Alts(window)[0].Line);
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; }
    }
    // This PC keeps its last reading after the game closed. A newer one of the same character from another PC takes its place
    // on the card, in its row, in the tray and in what is sent again; an older one, or its own saved late, does not.
    static async Task CharactersElsewhereScenario(MainWindow window)
    {
        var server = new PairingServer(); window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.SessionId = "s0"; Field("accountId").SetValue(window, "u"); Field("capture").SetValue(window, new PacketCapture());
        Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1");
        window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(840, OdyleDecoder.Version) { Base = 840, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow.AddHours(-20);
        void Saved(int natural, double hours) { Field("characters").SetValue(window, new[] { Own("c1", "TestHero", natural, 0, hours), Own("c2", "Next", 200, 0, 1) }); Call(window, "RenderHero"); }
        string Card() => Control<TextBlock>(window, "ValueLabel").Text + " " + Control<TextBlock>(window, "AgeLabel").Text + (Control<TextBlock>(window, "RefillCountdown").Text == "full" ? " full" : "");
        try
        {
            Saved(700, 30); Click(window, "AltToggle");
            Check(Card() == "840  full" && Alts(window)[0] is { Name: "TestHero", Odyle: "840", First: true } && Call(window, "LiveHandover") is not null, "a newer reading here shows, also before it is saved: " + Card());
            Saved(40, 2);
            Check(Card() == "40 saved 2h ago" && Alts(window).Single(r => r.Name == "TestHero") is { Odyle: "40", First: false } && !Alts(window).Any(r => r.First), "spent on another PC since, the card and the row show that: " + Card() + " | " + string.Join(" | ", Alts(window).Select(r => r.Line)));
            Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)) && Call(window, "LiveHandover") is null, "the tray too, and no restart hands the old one over");
            await (Task)Call(window, "ReconnectAsync")!; Check(server.Reports == 0, "a new session does not send the old one over it: " + server.LastReport);
            Field("activeCharacterId").SetValue(window, "c1"); Saved(840, 2); Check(Card() == "840  full" && Alts(window)[0].First, "its own reading saved late is still live: " + Card());
            await (Task)Call(window, "ReconnectAsync")!; Check(server.Reports == 1, "and is sent again under a new session: " + server.Reports);
        }
        finally { ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); window.Link.SessionId = ""; window.Link.Api = null; }
    }
    // Near the bottom edge the list pushes the card up, and closed the card is back, whoever opened it (RestingPlace; the
    // window sizes itself to its content, so the content's own height is what it is placed with).
    static void CharactersPlaceScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("characters").SetValue(window, Enumerable.Range(0, 6).Select(i => Own("c" + i, "Alt " + i, 100 * i, 0, 1)).ToArray()); Field("currentCharacterId").SetValue(window, "c0"); Call(window, "RenderHero");
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(); var area = SystemParameters.WorkArea; var screen = new ScreenArea(area.Left, area.Top, area.Right, area.Bottom);
        double Fit() { var card = (FrameworkElement)window.Content; card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); card.UpdateLayout(); Call(window, "Place", MainWindow.CardWidth, card.DesiredSize.Height, screen); Call(window, "RememberPosition"); return card.DesiredSize.Height; }
        window.Left = area.Left + 40; var closed = Fit(); var low = Math.Floor(area.Bottom - closed); window.Top = low; Fit();
        Check(window.Top == low, "closed, the card fits at the bottom edge");
        Click(window, "AltToggle"); var open = Fit();
        Check(open > closed + 100 && window.Top == area.Bottom - open && PreferencesStore.Load().Top == low, $"opened by a click, the list pushes the card from {low} to {window.Top}");
        Click(window, "AltToggle"); Fit(); Check(window.Top == low, "closed, it is back: " + window.Top);
        try
        {
            Field("capture").SetValue(window, new PacketCapture()); window.Attribution.GameKey = "?"; Call(window, "RenderHero"); Fit();
            Check(Seen(window, "AltPanel") && window.Top < low, "opened by a character switch, it pushes it too: " + window.Top);
            window.Attribution.GameKey = "Alt 1|2304"; Call(window, "RenderHero"); Fit();
            Check(!Seen(window, "AltPanel") && window.Top == low && PreferencesStore.Load().Top == low, "once the game named the next one, it is back: " + window.Top);
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; }
    }

    // Previews for the owner's look: "--characters-screenshots <dir>". Made-up characters, some with long names.
    static async Task CharactersScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        Character[] mine =
        [
            Own("c1", "TestHero", 390, 0, 0.05), Own("c2", "Kaelina", 795, 40, 3.2), Own("c3", "Altie", 120, 1900, 7), Own("c4", "Bořivojka z Dolního Lumielu", 830, 2000, 30),
            Own("c5", "Elowen of the Silver Woods and Rivers", 805, 1200, 2.4), Own("c6", "Rin", 500, 260, 1.3, cap: null), Own("c7", "Dormouse", 210, 1450, 24 * 14), Own("c9", "Sleepy", 5, 300, 24 * 9), new("c8", "u", "Newcomer", "Lumiel", "GLOBAL_EU", 0, false, false, ""),
        ];
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); var tray = new List<string>();
            var window = NewWindow(); var inert = new PacketCapture();
            void Show(string name, Character[] own, bool open, bool byCap, bool paused = false)
            {
                Field("characters").SetValue(window, own); Field("altsOpened").SetValue(window, open); Field("clockRules").SetValue(window, ClockRules.Default with { Paused = paused });
                Control<RadioButton>(window, byCap ? "AltByCap" : "AltByOdyle").IsChecked = true; Call(window, "RenderHero");
                Snapshot(window, Path.Combine(directory, $"{language}-characters-{name}.png"));
                tray.Add($"[{name}]"); tray.AddRange(TrayRows(window)); tray.Add("");
                if (open) { tray.Add($"[{name}: tooltips]"); tray.AddRange(Alts(window).Select(r => r.Hint.Replace("\n", "\n    "))); tray.Add(""); }
            }
            try
            {
                window.Link.Endpoint = "https://party.example"; window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("accountName").SetValue(window, "Sample account"); Field("capture").SetValue(window, inert);
                Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1");
                window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 390, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow;
                Show("1-closed", mine, open: false, byCap: false);
                Show("2-highest-odyle", mine, open: true, byCap: false);
                Show("3-natural-cap-soonest", mine, open: true, byCap: true);
                Show("4-three-calm", [mine[0], mine[2], Own("c10", "Nyra", 240, 0, 9)], open: true, byCap: true);
                Show("5-more-than-fit", [.. mine, .. Enumerable.Range(0, 17).Select(i => Own("x" + i, "Extra " + (i + 1), 40 * i, 5 * i, i + 1))], open: true, byCap: true);
                Show("6-clock-paused", mine[..4], open: true, byCap: true, paused: true);
                File.WriteAllLines(Path.Combine(directory, $"{language}-tray.txt"), tray);
            }
            finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; await Retire(window); }
        }
        Localizer.Use("en");
    }
}
