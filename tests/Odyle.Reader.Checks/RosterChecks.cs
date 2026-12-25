using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Odyle.Core;
using Odyle.Reader;

// "Your characters" by the natural cap (#125) as the window shows and keeps it: the choice, the tray, a restart, a second
// passing, and the previews. What the rows say and their order are Roster's, in the Core checks.
static partial class ReaderChecks
{
    // One of your characters, its reading so many hours old.
    static Character Own(string id, string name, int natural, int items, double hours, int? cap = 840) =>
        new(id, "u", name, "Lumiel", "GLOBAL_EU", natural + items, true, true, Stamp(DateTimeOffset.UtcNow.AddHours(-hours)), "", "packet", new(natural, items), AnsweredCap: cap);
    static RosterRow[] Alts(MainWindow window) => (Control<ItemsControl>(window, "AltList").ItemsSource?.Cast<object>() ?? []).Select(r => (RosterRow)r.GetType().GetProperty("Row")!.GetValue(r)!).ToArray();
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
            var rows = Visuals(Control<ItemsControl>(window, "AltList")).OfType<Label>().ToArray();
            Check(rows.Length == 3 && rows.All(l => !l.Focusable) && UIElementAutomationPeer.CreatePeerForElement(rows[0]).GetName() == Alts(window)[0].Line && Alts(window)[0].Line.StartsWith("Near · play first · ≈ full in ", StringComparison.Ordinal), "a row for screen readers: " + AutomationProperties.GetName(rows[0]));
        }
        Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)), "the tray lists the same rows in the same order: " + string.Join(" | ", TrayRows(window)));
        Check((string)Field("currentCharacterId").GetValue(window)! == "c1" && ((string)Field("heroTitle").GetValue(window)!).StartsWith("TestHero", StringComparison.Ordinal) && Control<TextBlock>(window, "ValueLabel").Text == "300", "the character on the card stays: " + Field("heroTitle").GetValue(window));
        // A second passing while the list shows, also with the reader stopped; closed or in compact mode it counts nothing.
        Field("characters").SetValue(window, new[] { mine[0], mine[1], Own("c3", "Near", 840, 0, 1) }); TickShown(window);
        Check(Alts(window)[0] is { Name: "Near", Time: "full" }, "a second passing brings the list up to date: " + Alts(window)[0].Time);
        var source = Control<ItemsControl>(window, "AltList").ItemsSource; Field("characters").SetValue(window, mine.ToArray()); Call(window, "SetCompact", true, false); TickShown(window);
        Check(ReferenceEquals(source, Control<ItemsControl>(window, "AltList").ItemsSource), "in compact mode the list is not counted"); Call(window, "SetCompact", false, false);
        Check(Alts(window)[0].Time.StartsWith("≈ full in ", StringComparison.Ordinal), "and is up to date once the card is back"); Click(window, "AltToggle"); TickShown(window);
        Check(!Seen(window, "AltPanel") && Control<ItemsControl>(window, "AltList").ItemsSource is null, "closed again, the choice goes with the list");
        // The next start has the choice, on the card and in the tray, and one click takes it back.
        Check(PreferencesStore.Load().CharactersByCap, "the choice is saved");
        var next = NewWindow();
        try
        {
            Fill(next); Check(TrayRows(next)[0].StartsWith("Near · ", StringComparison.Ordinal), "after a restart the tray has it before the list was ever opened"); Click(next, "AltToggle");
            Check(Control<RadioButton>(next, "AltByCap").IsChecked == true && AltNames(next) == "Near TestHero Rich", "after a restart the card has it: " + AltNames(next));
            ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(Control<RadioButton>(next, "AltByOdyle"))).Select();
            Control<RadioButton>(next, "AltByOdyle").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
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

    // Previews for the owner's look: "--characters-screenshots <dir>". Made-up characters, some with long names.
    static async Task CharactersScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        Character[] mine =
        [
            Own("c1", "TestHero", 390, 0, 0.05), Own("c2", "Kaelina", 795, 40, 3.2), Own("c3", "Altie", 120, 1900, 7), Own("c4", "Bořivojka z Dolního Lumielu", 830, 2000, 30),
            Own("c5", "Elowen of the Silver Woods and Rivers", 805, 1200, 2.4), Own("c6", "Rin", 500, 260, 1.3, cap: null), Own("c7", "Dormouse", 210, 1450, 24 * 12), new("c8", "u", "Newcomer", "Lumiel", "GLOBAL_EU", 0, false, false, ""),
        ];
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); var tray = new List<string>();
            var window = NewWindow(); var inert = new PacketCapture();
            void Show(string name, Character[] own, bool open, bool byCap, bool paused = false)
            {
                Field("characters").SetValue(window, own); Field("altsOpened").SetValue(window, open); Field("clockRules").SetValue(window, ClockRules.Default with { Paused = paused });
                Call(window, "AltOrder_Click", Control<RadioButton>(window, byCap ? "AltByCap" : "AltByOdyle"), new RoutedEventArgs()); Call(window, "RenderHero");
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
                Show("4-three-calm", [mine[0], mine[2], Own("c9", "Nyra", 240, 0, 9)], open: true, byCap: true);
                Show("5-more-than-fit", [.. mine, .. Enumerable.Range(0, 17).Select(i => Own("x" + i, "Extra " + (i + 1), 40 * i, 5 * i, i + 1))], open: true, byCap: true);
                Show("6-clock-paused", mine[..4], open: true, byCap: true, paused: true);
                File.WriteAllLines(Path.Combine(directory, $"{language}-tray.txt"), tray);
            }
            finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; await Retire(window); }
        }
        Localizer.Use("en");
    }
}
