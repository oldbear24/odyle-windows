using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// How readable the card, compact mode, Settings and What's new are (#16): the contrast of every text on what is under it,
// Windows' contrast themes, and the size of the card. The windows are laid out on a surface nobody sees and read as drawn,
// so a new text or colour is covered without being listed here.
static partial class ReaderChecks
{
    // ----- What is drawn -----
    sealed record Ink(string Text, Shade Color, Shade Back, bool Sign) { public double Contrast => Color.On(Back); }
    static Shade ShadeOf(Brush brush, double opacity) { var c = ((SolidColorBrush)brush).Color; return new(c.R, c.G, c.B, c.A / 255.0 * brush.Opacity * opacity); }
    // Lays a window's content out as its window would, up to so tall. What changed inside is laid out first: measured
    // only while its parent is arranged by hand, it would not tell the parent its new size.
    static Size Lay(Window window, double tallest = double.PositiveInfinity)
    {
        var root = (FrameworkElement)window.Content; root.Width = root.Height = double.NaN;
        for (double last = -1; Math.Abs(root.DesiredSize.Height - last) > 0.5;)
        {
            last = root.DesiredSize.Height; root.UpdateLayout(); HostedCard.Settle(); root.InvalidateMeasure(); root.Measure(new Size(double.IsNaN(window.Width) ? double.PositiveInfinity : window.Width, Math.Min(tallest, window.MaxHeight)));
            root.Arrange(new Rect(root.DesiredSize)); root.UpdateLayout();
        }
        return root.DesiredSize;
    }
    // Every text of a window laid out, with what is under it: the fills drawn before it that reach under its middle, over
    // under. pointed: with the pointer on everything, so each row and button wears its wash. A disabled control needs no
    // contrast (WCAG 1.4.3), and the card's controls are taken as pointed at: they are faint until then, which a text may not be.
    static List<Ink> Inks(Window window, Shade under, bool pointed)
    {
        var root = (Visual)window.Content; var fills = new List<(Rect At, Shade Color)>(); var inks = new List<Ink>();
        // Under everything, also under what a list has scrolled out of sight.
        fills.Add((new Rect(-10_000, -10_000, 20_000, 20_000), ShadeOf(window.Background, 1)));
        void Fill(FrameworkElement on, Brush? brush, double opacity) { if (brush is SolidColorBrush) fills.Add((on.TransformToAncestor(root).TransformBounds(new Rect(on.RenderSize)), ShadeOf(brush, opacity))); }
        void Walk(DependencyObject at, double opacity)
        {
            if (at is UIElement { Visibility: not Visibility.Visible } or UIElement { IsEnabled: false }) return;
            if (at is FrameworkElement element)
            {
                var own = element.Opacity;
                if (element is Border { Name: "Wash" }) own = pointed ? 1 : 0; else if (element is Border { Name: "Overlay" }) own = pointed ? 0.09 : 0;
                else if (element is DockPanel { Style: not null } && own == (double)Application.Current.Resources["HeaderRest"]) { Check(!Visuals(element).OfType<TextBlock>().Any(t => t.Text.Any(char.IsLetter) && !Translation.IsGlyph(t.Text)), "no words are faint with the card's controls"); own = 1; }
                opacity *= own; if (opacity == 0) return;
                if (element is Border border) Fill(element, border.Background, opacity); else if (element is Panel panel) Fill(element, panel.Background, opacity); else if (element is Shape shape) Fill(element, shape.Fill, opacity);
                if (element is TextBlock block && block.ActualWidth > 0)
                {
                    var box = block.TransformToAncestor(root).TransformBounds(new Rect(block.RenderSize)); var middle = new Point(box.Left + Math.Min(box.Width / 2, 12), box.Top + box.Height / 2);
                    var back = fills.Where(f => f.At.Contains(middle)).Aggregate(under, (below, f) => f.Color.Over(below));
                    foreach (var (text, brush) in block.Inlines.Count > 0 ? block.Inlines.OfType<Run>().Select(r => (r.Text, r.Foreground)) : [(block.Text, block.Foreground)])
                        if (!string.IsNullOrWhiteSpace(text)) inks.Add(new(text, ShadeOf(brush, opacity), back, Translation.IsGlyph(text)));
                }
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Walk(VisualTreeHelper.GetChild(at, i), opacity);
        }
        Walk(root, 1); return inks;
    }
    // Text needs 4.5 and a sign (a glyph without words) 3.
    static void Reads(string where, Window window, Shade under, int least)
    {
        foreach (var pointed in new[] { false, true })
        {
            var inks = Inks(window, under, pointed); var weak = inks.Where(i => i.Contrast < (i.Sign ? Shade.ReadableLarge : Shade.Readable)).Select(i => $"“{i.Text}” {i.Contrast:0.00}").Distinct().ToArray();
            Check(inks.Count >= least && weak.Length == 0, $"{where}{(pointed ? ", pointed at" : "")}: {inks.Count} texts, too weak: {string.Join(", ", weak)}");
        }
    }
    static readonly Shade black = new(0, 0, 0), white = new(255, 255, 255), dusk = new(0x19, 0x19, 0x19);
    // The card in every state it has a colour for, compact mode, Settings and What's new, each given to look.
    static void EveryState(MainWindow window, Action<string, Window, Shade, int> look)
    {
        void Card(string name, int least = 40) { Call(window, "RenderHero"); Lay(window); look("card, " + name, window, black, least); }
        void Set(string name, object? value) => Field(name).SetValue(window, value); void Show(string name, bool on = true) => Control<FrameworkElement>(window, name).Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        FillCard(window); OpenAll(window, tasks: true); Card("everything open", 90); Card("your order");
        foreach (var state in Enum.GetNames(typeof(MainWindow).GetNestedType("ReaderState", BindingFlags.NonPublic)!)) { Reader(window, state); if (state == "Problem") Show("NpcapLink"); Card("reader " + state); }
        Reader(window, "Live"); var game = window.Attribution; var keptAt = game.LatestAt;
        game.LatestAt = DateTimeOffset.UtcNow.AddMinutes(-2); Set("activeCharacterId", ""); Card("stale"); Set("publishFailure", (ServerFact.Unreachable, "Connection problem")); Card("not saved"); Set("publishFailure", null); game.LatestAt = keptAt; Set("activeCharacterId", "c1");
        foreach (var (natural, name) in new[] { (790, "nearly full"), (840, "full") }) { game.Latest = new PacketCandidate(natural + 70, OdyleDecoder.Version) { Base = natural, Bonus = 70 }; Card(name); Compact(name); }
        game.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 320, Bonus = 70 };
        foreach (var level in new[] { "info", "warning" }) { Call(window, "ShowAnnouncement", new Announcement("Maintenance on Thursday.", level)); Card("announcement, " + level); }
        Call(window, "ShowAnnouncement", new object[] { null! }); foreach (var bar in new[] { "UpdatedBar", "AutostartOffer", "ShareHintButton", "UpdateButton", "CapMismatchLabel", "RunChipNotice" }) Show(bar); Control<TextBlock>(window, "UpdatedText").Text = "Updated"; Call(window, "Status", "Something went wrong."); Lay(window); look("card, every bar", window, black, 50);
        foreach (var bar in new[] { "UpdatedBar", "AutostartOffer", "UpdateButton" }) Show(bar, false); Call(window, "Status", ""); Compact("in a party");
        // What compact mode can show and how (#127), its notes, and names hidden everywhere, with the operators' message waiting.
        void Strip(string name, StripOptions options, RoomSnapshot[] rooms, int least = 3)
        {
            ShowStrip(window, rooms, options); Lay(window); foreach (var (scene, over) in new[] { (white, "white"), (black, "black") }) look($"compact mode, {name}, over {over}", window, scene, least);
        }
        Strip("in a column", new(Column: true), StripRooms(longNames: true), 12); Strip("no known party", new(StripOptions.Party), StripRooms(inParty: false)); window.Link.NeedsReconnect = true; Strip("a server that is gone and nothing else", new(Cubes: false, Tick: false, Run: false, Stale: false), StripRooms(), 2); window.Link.NeedsReconnect = false;
        Call(window, "SetHideNames", true, true); Call(window, "SetDiscordStatus", true, false); Strip("names hidden", new(Column: true), StripRooms()); Call(window, "ShowAnnouncement", new Announcement("Kaelen looks after the server.", "warning")); ShowStrip(window, StripRooms(), compact: false); Card("names hidden, a message waiting", 20);
        var hiding = Settings(window); hiding.MaxHeight = double.PositiveInfinity; ((Expander)hiding.FindName("StripOptions")).IsExpanded = true; Call(window, "SetLocked", true, false); Lay(hiding); look("Settings, names hidden", hiding, black, 60);
        Call(window, "SetLocked", false, false); Call(window, "SetDiscordStatus", false, false); Call(window, "SetHideNames", false, true); Call(window, "ShowAnnouncement", new object[] { null! }); ShowStrip(window, StripRooms(), compact: false); FillCard(window); if (!Seen(window, "RunDetails")) OpenAll(window, tasks: true);
        // The saved value, offline and nothing paired.
        var api = window.Link.Api; Set("capture", null); game.Latest = null; Reader(window, "Stopped"); Card("saved"); Compact("saved"); window.Link.Api = null; window.Link.RetryAt = DateTimeOffset.UtcNow.AddSeconds(15); Card("offline", 20); Compact("offline"); window.Link.RetryAt = null; Card("not connected", 10); window.Link.Api = api;
        // The see-through background over a dark scene, at no opacity of its own; over anything, at 97 %.
        void See(int opacity, Shade scene, string name)
        {
            FillCard(window); window.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 2.55), 0x0F, 0x16, 0x13)); Lay(window);
            var weak = Inks(window, scene, pointed: false).Where(i => i.Contrast < (i.Sign ? Shade.ReadableLarge : Shade.Readable)).Select(i => $"“{i.Text}” {i.Contrast:0.00}").Distinct().ToArray(); Check(weak.Length == 0, $"see-through at {opacity} % over {name}: " + string.Join(", ", weak)); Call(window, "RenderBackdrop");
        }
        if (!Palette.Contrast) { See(0, dusk, "a dark scene"); See(97, white, "white"); }
        void Compact(string name)
        {
            Call(window, "SetCompact", true, false); Call(window, "RenderCompact"); Lay(window); foreach (var (scene, over) in new[] { (white, "white"), (black, "black") }) look($"compact mode, {name}, over {over}", window, scene, 3); Call(window, "SetCompact", false, false);
        }
        var settings = Settings(window); settings.MaxHeight = double.PositiveInfinity; Call(window, "FollowReader"); Call(window, "RenderSteps"); foreach (var note in new[] { "HotkeyProblemLabel", "AcrylicNoteLabel", "DiscordNoteLabel", "ServerNoticeLabel", "LanguageRestartPanel", "InstallUpdateButton", "RetryButton" }) ((UIElement)settings.FindName(note)).Visibility = Visibility.Visible;
        foreach (var note in new[] { "HotkeyProblemLabel", "AcrylicNoteLabel", "DiscordNoteLabel", "ServerNoticeLabel" }) ((TextBlock)settings.FindName(note)).Text = "A note.";
        foreach (var paired in new[] { true, false }) { Call(window, "ShowConnected", paired); ((Expander)settings.FindName("ServerOptions")).IsExpanded = true; Lay(settings); look(paired ? "Settings" : "Settings, not paired", settings, black, 50); }
        var news = new WhatsNewWindow(Changelog.Parse("# Changelog\n\n## 9.9.9 · 2026-12-25\n\n### New\n- **Bold** and plain.\n\n### Fixed\n- One.\n\n## 9.9.8 · 2026-12-24\n\n### Changed\n- Two.\n"), "9.9.9"); Lay(news); look("What's new", news, black, 12); news.Close();
        Call(window, "ShowConnected", true); FillCard(window);
    }
    // What stands in windows of their own or shows for a moment: tooltips, the lists dropping down, what is typed, a press.
    static void Elsewhere(MainWindow window, string where)
    {
        Shade Of(string key) => ShadeOf((Brush)window.FindResource(key), 1);
        void Pair(string ink, double wash, params string[] fills) { var back = fills.Aggregate(black, (below, key) => Of(key).Over(below)); if (wash > 0) back = (white with { Opacity = wash }).Over(back); var contrast = Of(ink).On(back); Check(contrast >= Shade.Readable, $"{where}: {ink} on {string.Join(" + ", fills)}{(wash > 0 ? $" washed {wash}" : "")}: {contrast:0.00}"); }
        Pair("Text", 0, "Bg", "Raised"); Pair("Text", 0, "Bg", "Field"); Pair("Muted", 0, "Bg", "Panel"); Pair("MintInk", 0.18, "Bg", "Mint"); Pair("TextSoft", 0.18, "Bg", "Raised"); Pair("LitInk", 0, "Bg", "MintFill");
        foreach (var item in new[] { "ItemHover", "ItemPicked" }) { Pair("Text", 0, "Bg", "Raised", item); Pair("Muted", 0, "Bg", "Raised", item); Pair("Mint", 0, "Bg", "Raised", item); }
        // Pressed, a quiet button's words turn into the usual text (Ghost); the coloured ones stay.
        foreach (var under in new[] { new[] { "Bg" }, ["Bg", "TileFill"], ["Bg", "PillLive"] }) { Pair("Text", 0.18, under); Pair("Mint", 0.18, under); }
    }
    static void ContrastTextScenario(MainWindow window)
    {
        EveryState(window, Reads); Elsewhere(window, "own colours"); Empty(window);
        var ghost = new Button { Style = (Style)window.FindResource("Ghost") }; typeof(ButtonBase).GetProperty("IsPressed")!.GetSetMethod(true)!.Invoke(ghost, [true]);
        Check(ReferenceEquals(((Style)window.FindResource("Ghost")).Triggers.OfType<Trigger>().Single().Property, ButtonBase.IsPressedProperty) && ((SolidColorBrush)ghost.Foreground).Color == ((SolidColorBrush)window.FindResource("Text")).Color, "a pressed quiet button is written in the usual text");
    }

    // ----- Contrast themes -----
    // Every colour drawn, whatever it is used for.
    static IEnumerable<(string Where, Color Color)> Colors(DependencyObject at)
    {
        if (at is UIElement { Visibility: not Visibility.Visible } or UIElement { Opacity: 0 } or FrameworkElement { ActualWidth: 0 } or FrameworkElement { ActualHeight: 0 }) yield break;
        var used = at switch
        {
            Border b => [("fill", b.Background), ("edge", b.BorderThickness == default ? null : b.BorderBrush)],
            Panel p => [("fill", p.Background)],
            Shape s => [("fill", s.Fill), ("line", s.StrokeThickness > 0 ? s.Stroke : null)],
            Ring r => [("ring", r.Fill), ("track", r.Track)],
            TextBlock t => t.Inlines.Count > 0 ? t.Inlines.OfType<Run>().Select(r => ("text " + r.Text, (Brush?)r.Foreground)).ToArray() : [("text " + t.Text, t.Foreground)],
            _ => Array.Empty<(string, Brush?)>(),
        };
        foreach (var (what, brush) in used) if (brush is SolidColorBrush { Color.A: > 0 } solid) yield return ($"{at.GetType().Name} {(at as FrameworkElement)?.Name} {what}", solid.Color);
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) foreach (var below in Colors(VisualTreeHelper.GetChild(at, i))) yield return below;
    }
    // Windows' message that its colours (or its screens, WM_DISPLAYCHANGE) changed, to the hidden window .NET keeps in this
    // process for such messages: the way it comes when the player switches a contrast theme. No other program hears of it.
    static void ColorsChanged(int message = 0x0015)
    {
        var events = typeof(Microsoft.Win32.SystemEvents); const BindingFlags hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        var listening = events.GetField("s_systemEvents", hidden)!.GetValue(null); Check(listening is not null, "something follows Windows' settings");
        if (listening is not null) SendMessage((IntPtr)events.GetField("_windowHandle", hidden)!.GetValue(listening)!, message, IntPtr.Zero, IntPtr.Zero);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    static async Task ContrastThemeScenario(MainWindow window)
    {
        Color Own(string key) => ((SolidColorBrush)window.FindResource(key)).Color; var own = new[] { "Bg", "Text", "Mint", "Faint", "ChipFill", "Amber", "LitInk" }.ToDictionary(k => k, Own);
        // As Windows says it, which it does for much else too: the window asks which theme is on and follows.
        ContrastTheme? on = null; Palette.OfWindows = () => on;
        async Task Wear(ContrastTheme? theme) { on = theme; ColorsChanged(); await Until(() => Palette.Theme == theme, 200); }
        // Switched while the card is open: the same elements, in the theme's colours only, and every text reads.
        FillCard(window); Lay(window);
        foreach (var (theme, name) in new[] { (nightTheme, "a dark theme"), (paperTheme, "a light theme") })
        {
            var before = Visuals((Visual)window.Content).ToArray(); await Wear(theme); Color[] worn = [.. new[] { theme.Window, theme.WindowText, theme.Highlight, theme.HighlightText, theme.Link }.Select(Palette.ColorOf)];
            Check(Visuals((Visual)window.Content).SequenceEqual(before) && Own("Bg") == worn[0] && Own("Text") == worn[1] && Own("Mint") == worn[2] && Own("MintInk") == worn[3] && Own("Bonus") == worn[4], name + " puts its colours under the same keys, in the open window");
            EveryState(window, (where, at, under, least) =>
            {
                Reads($"{name}, {where}", at, under, least);
                var strange = Colors((Visual)at.Content).Where(c => !worn.Contains(c.Color)).Select(c => $"{c.Where} {c.Color}").Distinct().ToArray(); Check(strange.Length == 0 && (at == window && where.StartsWith("compact", StringComparison.Ordinal) || ((SolidColorBrush)at.Background).Color == worn[0]), $"{name}, {where}: only the theme's colours: {string.Join(", ", strange)}");
            });
            Elsewhere(window, name); Lay(window);
        }
        // Told by more than the colour: the header's switches are filled while on; a stale player's dot is hollow; a ring's
        // track is thinner than what fills it; a warning and a pool near its cap have a sign.
        Call(window, "SetStayOnTop", true, false); Button pin = Control<Button>(window, "PinButton"), tasks = Control<Button>(window, "TasksButton"); Call(window, "SetTasksShown", false, false);
        Check(((SolidColorBrush)pin.Background).Color == Own("Mint") && ((SolidColorBrush)pin.Foreground).Color == Own("MintInk") && ((SolidColorBrush)tasks.Background).Color.A == 0, "a switched on control of the card is filled, one that is off is not"); Call(window, "SetStayOnTop", false, false);
        Call(window, "SetCompact", true, false); Call(window, "RenderCompact"); Lay(window);
        var dots = Visuals(Control<Border>(window, "CompactPanel")).OfType<Ellipse>().Where(e => e.DataContext is CompactMate).Select(e => (((CompactMate)e.DataContext).Name, Hollow: ((SolidColorBrush)e.Fill).Color == Own("Bg"), e.StrokeThickness, Line: ((SolidColorBrush)e.Stroke).Color)).ToArray();
        Check(dots.Length == 7 && dots.All(d => d.Hollow == (d.Name == "Kaelen") && d.StrokeThickness == 1 && d.Line == Own("Text")), "only a stale player's dot is hollow: " + string.Join(", ", dots));
        string Tick() => string.Concat(Control<TextBlock>(window, "CompactRefill").Inlines.OfType<Run>().Select(r => r.Text)); Check(Tick().StartsWith("+15 ", StringComparison.Ordinal), "a pool far from its cap has no sign: " + Tick());
        window.Attribution.Latest = new PacketCandidate(790, OdyleDecoder.Version) { Base = 790, Bonus = 0 }; Call(window, "RenderHero"); Check(Tick().StartsWith("⚠ +15 ", StringComparison.Ordinal), "one near its cap has one: " + Tick());
        window.Attribution.Latest = new PacketCandidate(840, OdyleDecoder.Version) { Base = 840, Bonus = 0 }; Call(window, "RenderHero"); Check(Tick() == "⚠ full" && Seen(window, "CompactRefill"), "and a full one: " + Tick()); Call(window, "SetCompact", false, false);
        Call(window, "ShowAnnouncement", new Announcement("Maintenance", "warning")); var bar = Control<TextBlock>(window, "AnnouncementText"); Check(bar.Text == "⚠ Maintenance", "a warning has a sign: " + bar.Text);
        double Track() { var pens = new List<double>(); void Look(DrawingGroup? group) { foreach (var part in group?.Children ?? []) if (part is DrawingGroup inner) Look(inner); else if (part is GeometryDrawing { Pen: { } pen }) pens.Add(pen.Thickness); } Look(VisualTreeHelper.GetDrawing(Control<Ring>(window, "EnergyTrack"))); return pens[0]; }
        Lay(window); Check(Track() == 1, "a ring's track is a hairline: " + Track());
        // The focus, and nothing of the game through the card: neither the blur nor the fading.
        Check((Thickness)Application.Current.FindResource("FocusLine") == new Thickness(3) && Control<Button>(window, "RunToggle").Template.FindName("Focus", Control<Button>(window, "RunToggle")) is Border { BorderThickness.Left: 3 }, "the keyboard's focus is a wide line");
        var handle = new WindowInteropHelper(window).EnsureHandle(); Field("gameInFront").SetValue(window, (Func<bool>)(() => true)); Call(window, "SetFadeInGame", true, false); Call(window, "SetAcrylic", true, 40, false); var note = (TextBlock)Settings(window).FindName("AcrylicNoteLabel");
        Check(Alpha(handle) == 255 && ((SolidColorBrush)window.Background).Color == Own("Bg") && note is { Visibility: Visibility.Visible } && note.Text.StartsWith("While a Windows contrast theme is on", StringComparison.Ordinal), $"the card stays solid ({window.Background}, {Alpha(handle)}), and Settings say why: {note.Text}");
        // The tray's dot stands on its own dark ring and keeps the usual colours.
        Call(window, "SetReaderState", Enum.Parse(typeof(MainWindow).GetNestedType("ReaderState", BindingFlags.NonPublic)!, "Live"), "Live"); Check(Palette.Usual((Brush)window.FindResource("Amber")) == own["Amber"], "the tray's colours stay");
        // Switched off again while it runs: everything as before.
        await Wear(null); Lay(window);
        Check(own.All(o => Own(o.Key) == o.Value) && bar.Text == "Maintenance" && Track() == 6 && Alpha(handle) == 153 && ((SolidColorBrush)window.Background).Color.A == 102 && note.Visibility == Visibility.Collapsed && (double)Application.Current.Resources["HeaderRest"] == 0.35, $"without the theme the card is as it was: {bar.Text}, {Track()}, {Alpha(handle)}, {window.Background}");
        Call(window, "SetFadeInGame", false, false); Call(window, "ShowAnnouncement", new object[] { null! }); Empty(window);
    }

    // What the tooltips of the ring, the first tile and compact mode's chip say reaches a screen reader with the number it
    // finds there: neither a ring nor a tile is anything to it.
    static void SpokenFactsScenario(MainWindow window)
    {
        FillCard(window); Lay(window); string Help(string name) => UIElementAutomationPeer.CreatePeerForElement(Control<TextBlock>(window, name)).GetHelpText();
        Check(Help("ValueLabel") == "natural 320 · items 70", "the ring's two numbers: " + Help("ValueLabel"));
        Check(Help("RefillCountdown").Length > 0 && Help("RefillCountdown") == Control<Border>(window, "NextTile").ToolTip as string && Help("RefillCountdown").Contains("full", StringComparison.Ordinal), "the clock's whole line: " + Help("RefillCountdown"));
        Call(window, "SetCompact", true, false); Call(window, "RenderCompact"); Check(Help("CompactValue") == "TestHero · Lumiel · Live · double-click for the full card\nIn your party in game\nIn your force in game", "whose chip it is: " + Help("CompactValue"));
        Call(window, "SetCompact", false, false);
        // The items of every list are called by what they show, never by the name of a type.
        var settings = Settings(window); OpenAll(window, tasks: true); Call(window, "FollowReader"); Call(window, "RenderSteps"); Call(window, "RenderRooms"); Lay(settings); Lay(window); Call(window, "SetCompact", true, false); Call(window, "RenderCompact"); Lay(window);
        void Hears(ItemsControl list, params string[] texts) { var heard = Heard(UIElementAutomationPeer.CreatePeerForElement(list)).ToArray(); Check(texts.All(heard.Contains) && !heard.Any(n => n.Contains("Odyle.Core.", StringComparison.Ordinal) || n.Contains("Odyle.Reader.", StringComparison.Ordinal) || n.Contains(" { ", StringComparison.Ordinal)), $"{list.Name}: " + string.Join(" | ", heard)); }
        Hears(Control<ItemsControl>(window, "CompactOwnPartyMates"), "Lumina · 180 · live from the game · In your party in game · In your force in game"); Hears(Control<ItemsControl>(window, "CompactMates"), "Kaelen · 235 · last value; their reader stopped reporting"); Call(window, "SetCompact", false, false); Lay(window);
        Hears(Control<ItemsControl>(window, "RunPlayers"), ((RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource)[1].Row.Spoken); Hears(Control<ItemsControl>(window, "TaskGroups"), "DAILY · 1 / 3", "Daily dungeon run", "WEEKLY · 1 / 2", "Guild boss");
        Hears((ItemsControl)settings.FindName("StepList"), window.Watch.Steps[0].Spoken); Hears((ItemsControl)settings.FindName("SharingList"), "Kaelina · Lumiel · Shared in The evening expedition");
        foreach (var (choice, text) in new[] { ("SizeInput", "115 %"), ("LanguageInput", "Čeština"), ("CompactHotkeyInput", "Off") }) { var items = ((ComboBox)settings.FindName(choice)).Items.Cast<object>().Select(i => new ListBoxItem { Content = i }).Select(i => UIElementAutomationPeer.CreatePeerForElement(i).GetName()).ToArray(); Check(items.Contains(text) && !items.Any(i => i.Contains('{')), $"{choice}: " + string.Join(" | ", items)); }
        Empty(window); Call(window, "RenderHero"); Check(Help("ValueLabel") == "" && Help("RefillCountdown") == "", "nothing once there is nothing: " + Help("ValueLabel") + Help("RefillCountdown"));
    }

    // Where the options of compact mode and hidden names (#127) meet a contrast theme: what only a colour says has its sign.
    static void ContrastStripScenario(MainWindow window)
    {
        FillCard(window); Palette.OfWindows = () => nightTheme; Call(window, "UseContrast", nightTheme); string Tick() => Seen(window, "CompactRefill") ? string.Concat(Control<TextBlock>(window, "CompactRefill").Inlines.OfType<Run>().Select(r => r.Text)) : ""; var settings = Settings(window);
        // The countdown turned off: the warning stays, the countdown goes.
        foreach (var (natural, on, off) in new[] { (320, "+15 ", ""), (790, "⚠ +15 ", "⚠ nearly full"), (840, "⚠ full", "⚠ full") }) foreach (var shows in new[] { true, false })
        {
            window.Attribution.Latest = new PacketCandidate(natural, OdyleDecoder.Version) { Base = natural, Bonus = 0 }; ShowStrip(window, StripRooms(), new(Tick: shows)); var wanted = shows ? on : off;
            Check(wanted.EndsWith(' ') ? Tick().StartsWith(wanted, StringComparison.Ordinal) : Tick() == wanted, $"{natural} of 840 with the countdown {(shows ? "on" : "off")}: “{Tick()}”");
        }
        Call(window, "UseContrast", new object[] { null! }); Check(Tick() == "", "in the usual colours nothing takes the countdown's place: " + Tick()); Call(window, "UseContrast", nightTheme);
        // A player who is not live, under each other too.
        window.Attribution.Latest = new PacketCandidate(320, OdyleDecoder.Version) { Base = 320, Bonus = 0 }; ShowStrip(window, StripRooms(), new(Column: true)); Lay(window);
        var dots = Visuals(Control<Border>(window, "CompactPanel")).OfType<Ellipse>().Where(e => e.DataContext is CompactMate).Select(e => (((CompactMate)e.DataContext).Name, Hollow: ((SolidColorBrush)e.Fill).Color == Palette.ColorOf(nightTheme.Window), Line: e.StrokeThickness == 1 ? (e.Stroke as SolidColorBrush)?.Color : null)).ToArray();
        Check(dots.Length == 5 && dots.All(d => d.Hollow == (d.Name == "Tor") && d.Line == Palette.ColorOf(nightTheme.WindowText)), "in a column a player who is not live has a hollow dot: " + string.Join(", ", dots));
        // The note at the switch for names, while the Discord status goes on naming the character; and the message that waits.
        var note = (TextBlock)settings.FindName("HideNamesNote"); Call(window, "SetHideNames", true, true); Check(note.Text.StartsWith("Odyle on this PC", StringComparison.Ordinal), "nothing to warn of: " + note.Text[..20]);
        Call(window, "SetDiscordStatus", true, false); Check(note.Text.StartsWith("⚠ Odyle on this PC", StringComparison.Ordinal), "the Discord status goes on naming the character: " + note.Text[..20]); Call(window, "RenderDiscordNote"); Check(!note.Text[2..].Contains('⚠'), "one sign, however often it is said");
        var text = Control<TextBlock>(window, "AnnouncementText"); Call(window, "ShowAnnouncement", new Announcement("Lumina looks after the server.", "warning")); Check(text.Text.StartsWith("⚠ Message from the server's operators", StringComparison.Ordinal), "the message that waits warns: " + text.Text);
        Call(window, "ShowAnnouncement_Click", window, new RoutedEventArgs()); Check(text.Text == "⚠ Player 1 looks after the server.", "and so does the one that is read, without the name: " + text.Text);
        Call(window, "UseContrast", new object[] { null! }); Check(text.Text == "Player 1 looks after the server." && note.Text.StartsWith("Odyle on this PC", StringComparison.Ordinal) && ReferenceEquals(note.Foreground, window.FindResource("Amber")), "in the usual colours the colour says it again: " + text.Text + " / " + note.Text[..20]);
        // The keyboard shows where it is on the folded part of Settings too.
        Check(((Expander)settings.FindName("StripOptions")).FocusVisualStyle == window.FindResource("FocusRing"), "the focus of what compact mode shows");
        // What a screen reader is told with the numbers and of the lists' items holds no name either.
        ShowStrip(window, StripRooms()); var chip = Control<TextBlock>(window, "CompactValue"); var told = AutomationProperties.GetHelpText(chip); string[] real = ["Borivojka", "Lumina", "Kaelen", "Severin", "Nyx", "Borin", "Bořek", "Evening expedition"];
        Check(told.StartsWith("Character 1 · Lumiel", StringComparison.Ordinal) && Texts((DependencyObject)window.Content).Contains(told) && !Texts((DependencyObject)window.Content).Concat(Texts(settings)).Any(t => real.Any(r => t.Contains(r, StringComparison.Ordinal))), "names hidden, the chip's help text: " + told);
        Call(window, "SetHideNames", false, true); Check(AutomationProperties.GetHelpText(chip).StartsWith("Borivojka · Lumiel", StringComparison.Ordinal) && Texts((DependencyObject)window.Content).Contains(AutomationProperties.GetHelpText(chip)), "and shown again: " + AutomationProperties.GetHelpText(chip));
        Call(window, "SetDiscordStatus", false, false); Call(window, "ShowAnnouncement", new object[] { null! }); Empty(window);
    }

    // ----- Size -----
    // Texts of a window laid out that something they are in cuts off, at the side or below. One that ends in an ellipsis
    // ends inside; what a list has scrolled away is not cut.
    static string[] Cut(object? content)
    {
        static IEnumerable<DependencyObject> Shows(DependencyObject at) { if (at is UIElement { Visibility: not Visibility.Visible }) yield break; yield return at; for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) foreach (var below in Shows(VisualTreeHelper.GetChild(at, i))) yield return below; }
        var cut = new List<string>();
        foreach (var block in Shows((Visual)content!).OfType<TextBlock>().Where(t => t.ActualWidth > 0 && !string.IsNullOrWhiteSpace(Shown(t))))
        {
            var below = true;
            for (DependencyObject at = block; at is not null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is ScrollContentPresenter) below = false;
                if (at is not FrameworkElement element || LayoutInformation.GetLayoutClip(element) is not { Bounds: var clip }) continue;
                var box = element == block ? new Rect(block.RenderSize) : block.TransformToAncestor(element).TransformBounds(new Rect(block.RenderSize));
                if (box.Right > clip.Right + 1 || box.Left < clip.Left - 1 || below && (box.Bottom > clip.Bottom + 1.5 || box.Top < clip.Top - 1.5)) { cut.Add($"“{Shown(block)}” in {element.GetType().Name} {element.Name}: {box} of {clip}"); break; }
            }
        }
        return [.. cut.Distinct()];
    }
    static void ReaderWordScenario(MainWindow window)
    {
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); FillCard(window); var said = new List<string>(); var word = Control<TextBlock>(window, "ReaderChipText");
            foreach (var state in Enum.GetNames(typeof(MainWindow).GetNestedType("ReaderState", BindingFlags.NonPublic)!))
            {
                Reader(window, state); Lay(window); var cut = Cut(window.Content); said.Add($"{word.Text} {word.FontSize}");
                Check(cut.Length == 0, $"{language}, {state}: nothing is cut off: " + string.Join("; ", cut));
            }
            Check(said.Contains(language == "cs" ? "Poslouchá 13" : "Listening 13") && said.All(s => double.Parse(s.Split(' ')[^1]) >= 11), $"{language}: the usual words keep their size, a long one stays readable: " + string.Join(", ", said));
        }
        Localizer.Use("en"); Empty(window);
    }
    static async Task SizeScenario(MainWindow window)
    {
        var settings = (SettingsWindow)Settings(window); var card = Control<Border>(window, "RootBorder"); double Drawn() => card.LayoutTransform.Value.M11;
        // The usual size unless chosen; chosen in Settings it applies at once, also to an open What's new, and is kept.
        Check(PreferencesStore.Load().Size == 100 && (int)settings.SizeInput.SelectedValue == 100 && settings.SizeInput.Items.Cast<SizeChoice>().Select(s => s.Name).SequenceEqual(["90 %", "100 %", "115 %", "130 %", "150 %"]) && Drawn() == 1 && settings.Width == 340 && settings.MaxHeight == 680, "the size is as it was until one is chosen");
        Call(window, "OpenWhatsNew"); var news = (WhatsNewWindow)Field("whatsNew").GetValue(window)!; 
        settings.SizeInput.SelectedValue = 150;
        Check((int)settings.SizeInput.SelectedValue == 150 && PreferencesStore.Load().Size == 150 && Drawn() == 1.5 && settings.Width == 510 && settings.RootBorder.LayoutTransform.Value.M11 == 1.5 && news is { Width: 570, Height: 840 } && news.RootBorder.LayoutTransform.Value.M11 == 1.5, $"150 % applies at once and is kept: {Drawn()}, {settings.Width}, {news.Width}x{news.Height}");
        var turn = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent }; settings.SizeInput.RaiseEvent(turn); Check(turn.Handled && (int)settings.SizeInput.SelectedValue == 150, "the wheel over the closed box chooses nothing");
        Lay(settings); settings.Scroller.ScrollToTop(); HostedCard.Settle(); for (var i = 0; i < 8; i++) settings.SizeInput.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -15) { RoutedEvent = UIElement.PreviewMouseWheelEvent }); HostedCard.Settle(); Check(settings.Scroller.ScrollableHeight > 100 && Math.Abs(settings.Scroller.VerticalOffset - 48) < 0.01, $"it scrolls Settings, every small turn of it: {settings.Scroller.VerticalOffset} of {settings.Scroller.ScrollableHeight}");
        news.Close(); Call(window, "OpenWhatsNew"); news = (WhatsNewWindow)Field("whatsNew").GetValue(window)!; Check(news is { Width: 570, Height: 840 } && news.RootBorder.LayoutTransform.Value.M11 == 1.5, $"What's new opened after that has the size too: {news.Width}x{news.Height}");
        // Scaled, letters stand by their true widths and edges on whole pixels.
        Check(new FrameworkElement[] { card, settings.RootBorder, news.RootBorder }.All(c => TextOptions.GetTextFormattingMode(c) == TextFormattingMode.Ideal && c.SnapsToDevicePixels), "sharp at 150 %");
        var tip = new ToolTip { Content = "Settings" }; tip.Measure(new Size(2000, 2000)); var large = tip.DesiredSize.Width; settings.SizeInput.SelectedValue = 100; tip = new ToolTip { Content = "Settings" }; tip.Measure(new Size(2000, 2000));
        Check(large > tip.DesiredSize.Width * 1.45 && tip.DesiredSize.Width > 20, $"tooltips follow: {large}, {tip.DesiredSize.Width}"); tip = new ToolTip { Content = string.Join(" ", Enumerable.Repeat("a long line", 60)) }; tip.Measure(new Size(5000, 2000)); Check(tip.DesiredSize is { Width: <= 910, Height: > 60 }, "a very long one has lines: " + tip.DesiredSize);
        Check(news is { Width: 380, Height: 560 } && Drawn() == 1 && PreferencesStore.Load().Size == 100 && TextOptions.GetTextFormattingMode(card) == TextFormattingMode.Display && !card.SnapsToDevicePixels, $"and back as it was: {news.Width}x{news.Height}"); news.Close();
        // The card may be as tall as the screen it is on has room for, on this PC's screen: its window gets its content as when
        // it shows, but is never shown.
        new WindowInteropHelper(window).EnsureHandle(); typeof(Window).GetMethod("SetRootVisual", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null); var area = SystemParameters.WorkArea;
        foreach (var percent in new[] { 150, 100 }) { settings.SizeInput.SelectedValue = percent; Check(card.MaxHeight == CardSize.Tallest(new ScreenArea(area.Left, area.Top, area.Right, area.Bottom), percent), $"at {percent} % the card is at most {card.MaxHeight} tall in an area of {area.Height}"); }
        // Preferences of an installed version, and a size no version offers.
        File.WriteAllText(PreferencesStore.FilePath, """{"StayOnTop":true,"AcrylicOpacity":55}"""); Check(PreferencesStore.Load() is { StayOnTop: true, AcrylicOpacity: 55, Size: 100 }, "an older file keeps the usual size");
        foreach (var (odd, step) in new[] { (100_000, 150), (int.MinValue, 90), (0, 90), (120, 115) }) { var other = new MainWindow(false, new Preferences(Size: odd)); Check(((Border)other.FindName("RootBorder")).LayoutTransform.Value.M11 == step / 100.0 && (int)((SettingsWindow)Settings(other)).SizeInput.SelectedValue == step, $"a size of {odd} starts at {step} %"); other.EndApp = (_, _) => { }; await Retire(other); }

    }
    // In every size no text is cut off, in the card, compact mode and the other windows. A language each, so that a slow PC
    // is done with one in time.
    static void SizeTextsEnglishScenario() => SizeTexts("en");
    static void SizeTextsCzechScenario() => SizeTexts("cs");
    static void SizeTexts(string language)
    {
        Localizer.Use(language); var own = NewWindow();
        foreach (var percent in CardSize.Steps)
        {
            Call(own, "SetSize", percent, false); FillCard(own); if (!Seen(own, "RunDetails")) OpenAll(own, tasks: true);
            var size = Lay(own); var cut = Cut(own.Content); Check(cut.Length == 0 && Math.Abs(size.Width - 550 * percent / 100.0) < 1.5, $"{language}, {percent} %: the card is {size}, cut off: {string.Join("; ", cut)}");
            Call(own, "SetCompact", true, false); Call(own, "RenderCompact"); size = Lay(own); cut = Cut(own.Content); Check(cut.Length == 0 && Math.Abs(size.Width - 300 * percent / 100.0) < 1.5, $"{language}, {percent} %: compact mode is {size}, cut off: {string.Join("; ", cut)}"); Call(own, "SetCompact", false, false);
            Call(own, "FollowReader"); Call(own, "RenderSteps"); Call(own, "RenderRooms"); var its = Settings(own); its.MaxHeight = double.PositiveInfinity; Lay(its); cut = Cut(its.Content); Check(cut.Length == 0, $"{language}, {percent} %: Settings, cut off: {string.Join("; ", cut)}");
            // What compact mode can show (#127), with the longest names, and with names hidden and a contrast theme's signs;
            // in the usual size and at both ends.
            if (percent is not (90 or 100 or 150)) continue;
            foreach (var (hidden, theme) in new[] { (false, null), (true, nightTheme) })
            {
                Call(own, "SetHideNames", hidden, true); Call(own, "SetDiscordStatus", hidden, false); Call(own, "UseContrast", new object[] { theme! }); own.Attribution.Latest = new PacketCandidate(2840, OdyleDecoder.Version) { Base = 790, Bonus = 2050 };
                foreach (var options in new StripOptions[] { new(Column: true), new(Tick: false), new(StripOptions.Party) })
                {
                    ShowStrip(own, StripRooms(inParty: options.Players != StripOptions.Party, longNames: true), options); size = Lay(own); cut = Cut(own.Content); Check(cut.Length == 0 && Math.Abs(size.Width - 300 * percent / 100.0) < 1.5, $"{language}, {percent} %, names hidden {hidden}, theme {theme is not null}: {options} is {size}, cut off: {string.Join("; ", cut)}");
                }
                Call(own, "ShowAnnouncement", new Announcement("Kaelen looks after the server.", "warning")); ShowStrip(own, StripRooms(longNames: true), compact: false); Lay(own); cut = Cut(own.Content); Check(cut.Length == 0, $"{language}, {percent} %, names hidden {hidden}, theme {theme is not null}: the card, cut off: {string.Join("; ", cut)}"); Call(own, "ShowAnnouncement", new object[] { null! });
                ((Expander)its.FindName("StripOptions")).IsExpanded = true; Lay(its); cut = Cut(its.Content); Check(cut.Length == 0, $"{language}, {percent} %, names hidden {hidden}, theme {theme is not null}: Settings with what compact mode shows, cut off: {string.Join("; ", cut)}");
            }
            Call(own, "UseContrast", new object[] { null! }); Call(own, "SetHideNames", false, true); Call(own, "SetDiscordStatus", false, false);
        }
        Empty(own); _ = Retire(own); Localizer.Use("en");
    }
    // A key as the keyboard sends it: to what has the focus, then on up, and at last to WPF's own moving along the controls.
    static void Send(HwndSource source, Key key) { InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent }); HostedCard.Settle(); }
    // The arrows reach the controls above and the footer below the middle of the card as if it did not scroll: with nothing to
    // scroll always, else at its ends.
    static void CardKeysScenario(MainWindow window)
    {
        FillCard(window); Call(window, "Status", "The server did not answer in time."); using var hosted = new HostedCard(window); hosted.Source.SizeToContent = SizeToContent.WidthAndHeight; HostedCard.Settle(); var scroll = Control<ScrollViewer>(window, "CardScroll");
        bool InHeader() => Keyboard.FocusedElement is Button b && b.Content is string c && Translation.IsGlyph(c) && !scroll.IsAncestorOf(b);
        void On(string name) { var button = Control<Button>(window, name); button.Focus(); Check(button.IsKeyboardFocused, "the keyboard is on " + name); }
        Check(scroll.ScrollableHeight == 0, "nothing to scroll: " + scroll.ScrollableHeight);
        On("ReaderChip"); Send(hosted.Source, Key.Up); Check(InHeader(), "Up from the reader's tile reaches the header: " + Keyboard.FocusedElement);
        var last = MateButtons(window)[^1]; last.Focus(); var list = (ScrollViewer)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(Control<ItemsControl>(window, "PartyList")))); list.MaxHeight = double.PositiveInfinity; HostedCard.Settle();
        foreach (var key in new[] { Key.PageUp, Key.PageDown, Key.Home, Key.End, Key.Up, Key.Down, Key.Left, Key.Right }) { var press = new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent }; Control<TextBlock>(window, "ValueLabel").RaiseEvent(press); Check(!press.Handled, key + " goes on where nothing scrolls"); }
        // On a card that scrolls: it moves, and at each end the key goes on.
        Control<Border>(window, "RootBorder").MaxHeight = 360; HostedCard.Settle(); Check(scroll.ScrollableHeight > 100, "now it scrolls: " + scroll.ScrollableHeight);
        On("ReaderChip"); scroll.ScrollToTop(); HostedCard.Settle(); Send(hosted.Source, Key.Up); Check(InHeader() && scroll.VerticalOffset == 0, "at its top Up reaches the header all the same: " + Keyboard.FocusedElement);
        scroll.Focus(); Send(hosted.Source, Key.Down); Check(scroll.VerticalOffset is > 10 and < 20 && scroll.IsKeyboardFocused, "Down moves it by a line: " + scroll.VerticalOffset);
        Send(hosted.Source, Key.PageDown); Check(scroll.VerticalOffset > 100, "Page Down by a page: " + scroll.VerticalOffset); scroll.ScrollToEnd(); HostedCard.Settle(); var end = scroll.VerticalOffset;
        Send(hosted.Source, Key.Down); Check(scroll.VerticalOffset == end && Keyboard.FocusedElement is Button { Content: "Quit" }, "at its bottom Down goes on to the footer: " + Keyboard.FocusedElement);
        Empty(window);
    }

    // The window counts as shown while run runs, and is told so as when Windows shows it: its handle and content are there, but
    // it is never shown.
    static void AsShown(Window window, Action run)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic; new WindowInteropHelper(window).EnsureHandle(); if (PresentationSource.FromVisual(window) is null) typeof(Window).GetMethod("SetRootVisual", hidden)!.Invoke(window, null);
        var flag = Enum.Parse(typeof(UIElement).Assembly.GetType("System.Windows.CoreFlags")!, "IsVisibleCache"); var tell = typeof(DependencyObject).GetMethod("NotifyPropertyChange", hidden)!;
        // With the property's metadata, as WPF itself says it: they carry on to IsVisibleChanged.
        var change = typeof(DependencyPropertyChangedEventArgs).GetConstructor(hidden, [typeof(DependencyProperty), typeof(PropertyMetadata), typeof(object), typeof(object)])!; var metadata = UIElement.IsVisibleProperty.GetMetadata(typeof(UIElement));
        void Visible(bool on) { typeof(UIElement).GetMethod("WriteFlag", hidden)!.Invoke(window, [flag, on]); tell.Invoke(window, [change.Invoke([UIElement.IsVisibleProperty, metadata, !on, on])]); }
        Visible(true); try { Check(window.IsVisible, "the window counts as shown"); run(); HostedCard.Settle(); } finally { Visible(false); }
    }
    // What the windows do when Windows tells them something: a move, being shown, new colours. Taken out, each of these fails.
    static async Task WindowsWiringScenario(MainWindow window)
    {
        var area = SystemParameters.WorkArea; var screen = new ScreenArea(area.Left, area.Top, area.Right, area.Bottom); var card = Control<Border>(window, "RootBorder"); var settings = (SettingsWindow)Settings(window);
        void Shown() => AsShown(window, () => { });
        new WindowInteropHelper(window).EnsureHandle(); new WindowInteropHelper(settings).EnsureHandle();
        // Shown where the player left it, beside the screen, the card stays there; after a size chosen while it was in the tray it
        // is brought back onto its screen. (The nearest one: this PC may have several.)
        ScreenArea Its(Window of) => (ScreenArea)typeof(MainWindow).GetMethod("AreaOf", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [of])!;
        window.Left = area.Left + 40; window.Top = area.Bottom + 5000; Shown(); Check(window.Top == area.Bottom + 5000, "shown again the card stays where it is: " + window.Top);
        settings.SizeInput.SelectedValue = 130; Shown(); Check(window.Top <= Its(window).Bottom && window.Left == area.Left + 40, $"a size chosen while the card was hidden brings it onto its screen: {window.Top} of {Its(window)}"); settings.SizeInput.SelectedValue = 100; window.Top = area.Top + 40;
        // A move, perhaps to another screen: a moment later the card is as tall as that one allows. Being shown and new
        // settings of Windows ask again too.
        card.MaxHeight = 1; var rests = (DispatcherTimer)Field("positionTimer").GetValue(window)!; var usual = rests.Interval; rests.Interval = TimeSpan.FromMilliseconds(1); rests.Start(); await Until(() => card.MaxHeight == CardSize.Tallest(screen, 100), 200); rests.Interval = usual; Check(card.MaxHeight > 1, "after a move the card fits its screen: " + card.MaxHeight);
        card.MaxHeight = 1; Shown(); Check(card.MaxHeight == CardSize.Tallest(screen, 100), "and once it shows: " + card.MaxHeight);
        foreach (var message in new[] { 0x0015, 0x007E }) { card.MaxHeight = 1; ColorsChanged(message); await Until(() => card.MaxHeight == CardSize.Tallest(screen, 100), 200); }
        // Settings, shown over a card at the edge.
        foreach (var (left, top) in new[] { (20_000.0, 20_000.0), (-20_000.0, -20_000.0) })
        {
            settings.MaxHeight = 1; settings.Left = left; settings.Top = top; AsShown(settings, () => { }); var its = Its(settings); Check(settings.Left >= its.Left && settings.Left <= its.Right && settings.Top >= its.Top && settings.Top <= its.Bottom, $"Settings from {left}, {top} are on their screen: {settings.Left}, {settings.Top} in {its}");
            Check(settings.MaxHeight == Math.Min(680, its.Bottom - its.Top), "and no taller than it: " + settings.MaxHeight);
        }
    }
    // Windows has a contrast theme on when Odyle starts.
    static async Task ThemeAtStartScenario()
    {
        Palette.OfWindows = () => nightTheme; var window = NewWindow();
        Check(Palette.Theme == nightTheme && ((SolidColorBrush)window.Background).Color == Palette.ColorOf(nightTheme.Window), "started with a contrast theme on, the app wears it: " + window.Background); await Retire(window);
    }
    // The pictures of the other modes show all of the card: a text that became longer since the last one too.
    static void PictureHelperScenario(MainWindow window)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(PreferencesStore.FilePath)!, "picture.png"); var text = Control<TextBlock>(window, "ReadingLabel"); var root = (FrameworkElement)window.Content; var scroll = Control<ScrollViewer>(window, "CardScroll"); FillCard(window); text.Visibility = Visibility.Visible;
        // One picture after another, as the picture modes draw them, also with as many lines as the one before and with another
        // text laid out in between.
        int[] sentences = [1, 3, 4, 12, 12, 11, 3, 4, 1, 1, 4, 3]; void Say(int i) => text.Text = string.Join(" ", Enumerable.Repeat(i % 2 == 0 ? "Several lines of text." : "Some words on several lines.", sentences[i])) + " " + i;
        var drawn = sentences.Select((_, i) => { text.Text = "Short."; root.UpdateLayout(); Say(i); Snapshot(window, path); return (root.ActualHeight, scroll.ScrollableHeight, Cut(root).Length); }).ToArray();
        for (var i = 0; i < sentences.Length; i++) { Say(i); var needs = Lay(window).Height; Check(Math.Abs(drawn[i].ActualHeight - Math.Ceiling(needs)) < 1.5 && drawn[i].ScrollableHeight == 0 && drawn[i].Length == 0, $"picture {i} is {drawn[i]} and needs {needs}"); }
        Empty(window);
    }
    // How much of a window's width takes hold of its tallest scrollbar, left of its resizing edge.
    static double Grip(FrameworkElement root, double edge = 0)
    {
        var thumb = Visuals(root).OfType<ScrollBar>().Where(b => b.Visibility == Visibility.Visible && b.ActualHeight > 0).OrderByDescending(b => b.ActualHeight).SelectMany(Visuals).OfType<Thumb>().First(); var at = thumb.TransformToAncestor(root).TransformBounds(new Rect(thumb.RenderSize));
        return Enumerable.Range(0, (int)(4 * (root.ActualWidth - edge))).Count(x => VisualTreeHelper.HitTest(root, new Point(x / 4.0, at.Top + at.Height / 2))?.VisualHit is Visual hit && hit.IsDescendantOf(thumb)) / 4.0;
    }
    // Everything open at the largest size on a 1920x1080 screen with its taskbar: the card ends with the screen, its controls
    // stay, and every control and the last row can be reached with the wheel and the keyboard.
    static void TallCardScenario(MainWindow window)
    {
        FillCard(window); OpenAll(window, tasks: true); Call(window, "Status", "The server did not answer in time."); Call(window, "SetSize", 150, false); var screen = new ScreenArea(0, 0, 1920, 1032);
        Control<Border>(window, "RootBorder").MaxHeight = CardSize.Tallest(screen, 150); new WindowInteropHelper(window).EnsureHandle();
        using var hosted = new HostedCard(window); var card = Control<Border>(window, "RootBorder"); hosted.Source.SizeToContent = SizeToContent.WidthAndHeight; HostedCard.Settle();
        ScrollViewer scroll = Control<ScrollViewer>(window, "CardScroll"), party = (ScrollViewer)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(Control<ItemsControl>(window, "PartyList"))));
        Rect At(FrameworkElement element) => element.TransformToAncestor(card).TransformBounds(new Rect(element.RenderSize));
        bool Inside(FrameworkElement element) { var at = At(element); return at.Top >= -1 && at.Bottom <= card.ActualHeight + 1 && at.Left >= -1 && at.Right <= card.ActualWidth + 1; }
        Check(card.DesiredSize.Height <= 1032.5 && card.DesiredSize.Width < 1920 && scroll.ScrollableHeight > 100, $"the card is {card.DesiredSize}, and {scroll.ScrollableHeight:0} of it scrolls");
        Check(Inside(Control<Button>(window, "HideButton")) && Inside(Control<Border>(window, "Footer")) && Inside(Control<TextBlock>(window, "TasksHint")) && Cut(card).Length == 0, "its controls, its footer and the checklist's note stay in sight: " + string.Join("; ", Cut(card)));
        Check(At((FrameworkElement)VisualTreeHelper.GetParent(Control<ItemsControl>(window, "TaskGroups"))).Top < 60, "the checklist starts under its heading, however tall the card is");
        // The scrollbar takes the margin, so nothing in the card moves aside for it.
        Check(At(Control<Grid>(window, "RefillBox")) is { Left: 14 } tiles && Math.Abs(tiles.Width - 282) < 1, "the card's content keeps its width: " + At(Control<Grid>(window, "RefillBox")));
        Check(scroll.Template.FindName("PART_VerticalScrollBar", scroll) is ScrollBar { IsVisible: true } bar && At(bar) is { Left: >= 14 + 282, Right: <= 310, Width: >= 8 } && bar.Maximum == scroll.ScrollableHeight, "its bar stands in the margin");
        // Every bar is as thin as the style says: Windows' own least width made those of the lists almost twice as wide.
        var settings = Settings(window); settings.MaxHeight = 400; Lay(settings, 400); var bars = Visuals(card).Concat(Visuals((Visual)settings.Content)).OfType<ScrollBar>().Where(b => b.Visibility == Visibility.Visible && b.ActualHeight > 0).Select(b => $"{(b.TemplatedParent as FrameworkElement)?.Name} {b.ActualWidth}").ToArray();
        Check(bars.Length >= 3 && bars.All(b => b.EndsWith(" 10", StringComparison.Ordinal)), "how wide the bars are: " + string.Join(", ", bars));
        // And all of that width takes hold of it, also in What's new, whose outermost pixels resize the window instead.
        var news = new WhatsNewWindow(Changelog.Parse(WhatsNewWindow.Embedded()), "1.0.0"); Lay(news, 500); var edge = WindowChrome.GetWindowChrome(news).ResizeBorderThickness.Right; var shortest = Visuals((Visual)news.Content).OfType<ScrollBar>().SelectMany(Visuals).OfType<Thumb>().Max(t => LayoutInformation.GetLayoutSlot(t).Height);
        double[] grips = [Grip(card), Grip((FrameworkElement)settings.Content), Grip((FrameworkElement)news.Content, edge)]; news.Close();
        Check(edge > 0 && grips.All(g => g >= 9.5), "how much of the bars can be grabbed on the card, in Settings and in What's new: " + string.Join(", ", grips)); Check(shortest >= 28, "the bar of a long list is more than a dot: " + shortest);
        var all = Visuals(card).OfType<Control>().Where(c => c is (ButtonBase and not RepeatButton) or ComboBox && c.IsVisible && c.TemplatedParent is not System.Windows.Controls.Control).ToArray();
        var lost = all.Where(c => { c.BringIntoView(); HostedCard.Settle(); return !Inside(c); }).Select(c => $"{c.GetType().Name} {c.Name} {(c as ContentControl)?.Content} {At(c)}").ToArray();
        Check(all.Length > 25 && lost.Length == 0, $"the keyboard brings each of {all.Length} controls into sight: " + string.Join("; ", lost));
        // No text draws the box of a sign its font does not have. (An empty run in the font of the icons drew two, after the
        // details of every opened player.)
        static IEnumerable<ushort> Glyphs(Drawing? part) => part switch { DrawingGroup group => group.Children.SelectMany(Glyphs), GlyphRunDrawing { GlyphRun: { } run } => run.GlyphIndices, _ => [] };
        var boxed = Visuals(card).OfType<TextBlock>().Where(t => Glyphs(VisualTreeHelper.GetDrawing(t)).Contains((ushort)0)).Select(Shown).ToArray(); Check(boxed.Length == 0, "drawn with a box: " + string.Join("; ", boxed));
        // The wheel: over the card it scrolls it; over a list it scrolls the list, and at the list's end the card.
        void Wheel(UIElement over, int delta) { foreach (var kind in new[] { UIElement.PreviewMouseWheelEvent, UIElement.MouseWheelEvent }) { var turn = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = kind }; over.RaiseEvent(turn); if (turn.Handled) break; } HostedCard.Settle(); }
        scroll.ScrollToTop(); party.ScrollToTop(); HostedCard.Settle(); Wheel(Control<TextBlock>(window, "ValueLabel"), -120); Check(scroll.VerticalOffset is > 40 and < 60, "a turn of the wheel: " + scroll.VerticalOffset);
        var row = MateButton(window, "l1")!; var from = scroll.VerticalOffset; Wheel(row, -120); Check(party.VerticalOffset > 0 && scroll.VerticalOffset == from, $"over the party list it moves the list: {party.VerticalOffset}, {scroll.VerticalOffset}");
        party.ScrollToEnd(); HostedCard.Settle(); Wheel(row, -120); Check(scroll.VerticalOffset > from, "at its end the card: " + scroll.VerticalOffset); Wheel(Control<ComboBox>(window, "RunBringInput"), -120 * 40);
        var last = Visuals(party).OfType<Button>().Last(); Check(Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) < 1 && Inside(last), "to the last row: " + At(last));
        Check(scroll.Focusable && AutomationProperties.GetName(scroll) == "Card", "the keyboard scrolls it too");
        // Small turns that come before one layout, as from a touchpad, all count; and they go from a list to the card, down and
        // up, at the turn that finds the list at its end, though neither has moved yet.
        void Turned(UIElement over, params int[] deltas) { foreach (var delta in deltas) { var turn = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent }; over.RaiseEvent(turn); Check(turn.Handled, "a small turn is taken"); } HostedCard.Settle(); }
        void Turns(UIElement over, int times, int delta) => Turned(over, [.. Enumerable.Repeat(delta, times)]);
        void From(double card, double list) { scroll.ScrollToVerticalOffset(card); party.ScrollToVerticalOffset(list); HostedCard.Settle(); }
        void Stands(string what, double card, double list) => Check(Math.Abs(scroll.VerticalOffset - card) < 0.01 && Math.Abs(party.VerticalOffset - list) < 0.01, $"{what}: the card at {scroll.VerticalOffset}, wanted {card}; the list at {party.VerticalOffset}, wanted {list}");
        var value = Control<TextBlock>(window, "ValueLabel"); var rowThere = MateButton(window, "l1")!; double end = party.ScrollableHeight, bottom = scroll.ScrollableHeight; Check(end > 40 && bottom > 200, $"room to scroll: {end}, {bottom}");
        From(0, 0); Turns(value, 8, -15); Stands("eight small turns down", 48, 0); Turns(value, 4, 15); Stands("four up", 24, 0); Turns(value, 1, -15); Stands("one more after they arrived", 30, 0);
        From(20, 0); Turned(value, 60, 60, 60, -15); Stands("no further than the top, and back from there with the next turn", 6, 0); From(bottom - 20, 0); Turned(value, -60, -60, -60, 15); Stands("nor than the bottom", bottom - 6, 0);
        From(20, 0); Turned(value, -60, 60); Stands("down and up again is where it was", 20, 0); Turns(value, 1, -15); Stands("and goes on from there", 26, 0);
        From(20, end - 20); Turns(rowThere, 4, -60); Stands("the list to its end with the first turn, the card with the others", 20 + 72, end); From(100, 10); Turns(rowThere, 3, 60); Stands("and up", 100 - 48, 0);
        // Something in the card closes while it is scrolled down: what is under the pointer moves, so the second press of a
        // double-click falls on nothing, as when the card itself moves. The player's own scrolling takes no press away.
        var moved = Field("movedUnder"); bool Taken() => Ignored(Control<Button>(window, "AltToggle"), Environment.TickCount); moved.SetValue(window, new MovedUnder());
        scroll.ScrollToTop(); HostedCard.Settle(); scroll.ScrollToEnd(); HostedCard.Settle(); Check(scroll.VerticalOffset > 100 && !Taken(), "scrolled by the player, the card takes every press");
        from = scroll.VerticalOffset; Call(window, "AltToggle_Click", window, new RoutedEventArgs()); HostedCard.Settle(); Check(scroll.VerticalOffset < from && Taken(), $"your characters close, the content moves from {from} to {scroll.VerticalOffset}, and the next press falls on nothing");
        Call(window, "AltToggle_Click", window, new RoutedEventArgs()); HostedCard.Settle(); scroll.ScrollToEnd(); HostedCard.Settle(); moved.SetValue(window, new MovedUnder());
        // A list dropping down is as large as the box it drops from, its text laid out for that.
        var bring = Control<ComboBox>(window, "RunBringInput"); bring.IsDropDownOpen = true; HostedCard.Settle(); var list = (FrameworkElement)((Popup)bring.Template.FindName("PART_Popup", bring)).Child;
        Check(Math.Abs(list.TransformToAncestor(PresentationSource.FromVisual(list).RootVisual).TransformBounds(new Rect(0, 0, 100, 10)).Width - 150) < 0.5 && TextOptions.GetTextFormattingMode(list) == TextFormattingMode.Ideal, "the open list has the size too: " + TextOptions.GetTextFormattingMode(list)); var stay = scroll.VerticalOffset; Wheel(list, 120); Check(scroll.VerticalOffset == stay, "and keeps the wheel"); bring.IsDropDownOpen = false;
        // At the usual size it needs no more than its content, and nothing scrolls.
        Call(window, "RunToggle_Click", window, new RoutedEventArgs()); Call(window, "AltToggle_Click", window, new RoutedEventArgs()); Call(window, "SetSize", 100, false); card.MaxHeight = CardSize.Tallest(screen, 100); HostedCard.Settle();
        Check(scroll.ScrollableHeight == 0 && !scroll.Focusable && scroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed && card.ActualHeight < 760, $"a card that fits is only as tall as its content: {card.ActualHeight}");
        Empty(window);
    }
}
