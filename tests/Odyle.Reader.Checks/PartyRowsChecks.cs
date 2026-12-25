using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Odyle.Core;
using Odyle.Reader;

// The party list keeps its rows while what they say changes (RowList, #128): each row's element, and with it a tooltip
// open on it, stays the same character's through a changed reading, another order, a frame that comes or goes
// and a player who leaves; and whatever changed, the list looks as one drawn from nothing.
static partial class ReaderChecks
{
    static PartyRoom[] PartyRooms(MainWindow window) => (PartyRoom[])Control<RowList>(window, "PartyList").Rows!;
    static Button[] MateButtons(MainWindow window) => Visuals(Control<RowList>(window, "PartyList")).OfType<Button>().ToArray();
    static Button? MateButton(MainWindow window, string id) => Array.Find(MateButtons(window), b => (string)b.Tag == id);
    // Everything the list draws, in its order: the texts and their colours, each row's tooltip and name, the rings and the frames.
    static string Drawn(MainWindow window) => string.Join("\n", Visuals(Control<RowList>(window, "PartyList")).Select(v => v switch
    {
        TextBlock text => $"text {Shown(text)} {text.Foreground} {text.Visibility} " + string.Join(" ", text.Inlines.OfType<Run>().Select(r => r.Foreground)),
        Button row => $"row {row.Tag} {row.ToolTip} {System.Windows.Automation.AutomationProperties.GetName(row)}",
        Ring ring => $"ring {ring.Value:0.00} {ring.Fill}",
        Border { DataContext: MateBand band } frame when ReferenceEquals(frame.Background, band.Fill) => $"frame {band.Label} {band.Count} {frame.BorderBrush} {frame.Background}",
        StackPanel panel => $"panel {panel.Visibility}",
        _ => "",
    }).Where(line => line.Length > 0));
    static Border FrameOf(DependencyObject row) { for (var at = VisualTreeHelper.GetParent(row); ; at = VisualTreeHelper.GetParent(at)) if (at is Border { DataContext: MateBand band } frame && ReferenceEquals(frame.Background, band.Fill)) return frame; }
    static Border[] Frames(MainWindow window) => Visuals(Control<RowList>(window, "PartyList")).OfType<Border>().Where(b => b.DataContext is MateBand band && ReferenceEquals(b.Background, band.Fill)).ToArray();
    // The names of an element and of all below it, as a screen reader walks them.
    static IEnumerable<string> Heard(AutomationPeer at) { at.ResetChildrenCache(); yield return at.GetName(); foreach (var child in at.GetChildren() ?? []) foreach (var name in Heard(child)) yield return name; }
    static async Task PartyRowsScenario(MainWindow window)
    {
        var fresh = NewWindow(); var now = DateTimeOffset.UtcNow;
        // A player's character as a room lists it; group: "" none, "p1" a party, "p1 f" a party of a force, " f" the force alone.
        static RoomMember Mate(string id, int value, string group = "", string seen = "", int? level = null) => new("m" + id, "u" + id, "reporter", "Player" + id, [new(id, "u" + id, "Hero" + id, "Lumiel", "GLOBAL_EU", value, true, true, Stamp(DateTimeOffset.UtcNow.AddMinutes(-9)), seen.Length > 0 ? seen : Stamp(DateTimeOffset.UtcNow), "packet", new(value, 0), AnsweredCap: 840, Level: level ?? 0,
            GameGroup: group.Length == 0 ? null : new(group.Split(' ')[0] is { Length: > 0 } party ? party : null, group.EndsWith(" f", StringComparison.Ordinal) ? "f" : null))]);
        static RoomSnapshot Hold(string room, params RoomMember[] members) => new(new Room(room, "Room " + room, 40, "owner", true, ["c1"]), [new("me", "u", "owner", "Sample account", [new("c1", "u", "TestHero", "Lumiel", "GLOBAL_EU", 390, true, true, Stamp(DateTimeOffset.UtcNow), Stamp(DateTimeOffset.UtcNow), "packet", GameGroup: new("p1", "f"))]), .. members], Stamp(DateTimeOffset.UtcNow));
        void Draw(MainWindow on, RoomSnapshot[] rooms) { Field("rooms").SetValue(on, rooms.Select(r => r.Room).ToArray()); Field("snapshots").SetValue(on, rooms); Call(on, "RenderParty"); HostedCard.Settle(); }
        void Render(params RoomSnapshot[] rooms) => Draw(window, rooms);
        foreach (var on in new[] { window, fresh }) { on.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(on, "u"); }
        using var hosted = new HostedCard(window); using var beside = new HostedCard(fresh);
        try
        {
            // Another Odyle that keeps the order: the row is the same element with the new number.
            Render(Hold("r1", Mate("a", 400), Mate("b", 300), Mate("c", 200)));
            Button a = MateButton(window, "a")!, b = MateButton(window, "b")!, c = MateButton(window, "c")!; string Says(Button row) => string.Join(" ", Visuals(row).OfType<TextBlock>().Select(Shown));
            Check(MateButtons(window).SequenceEqual([a, b, c]) && Says(b).Contains("300", StringComparison.Ordinal), "three players, the most Odyle first: " + Says(b));
            Render(Hold("r1", Mate("a", 400), Mate("b", 315), Mate("c", 200)));
            Check(MateButtons(window).SequenceEqual([a, b, c]) && Says(b).Contains("315", StringComparison.Ordinal) && Says(a).Contains("400", StringComparison.Ordinal), "a changed reading changes its row and keeps every one: " + Says(b));
            // Another order: the rows move, each still its character's.
            Render(Hold("r1", Mate("a", 40), Mate("b", 315), Mate("c", 200)));
            Check(MateButtons(window).SequenceEqual([b, c, a]) && (string)a.Tag == "a" && ((string)a.ToolTip).Contains("Playera", StringComparison.Ordinal), "one who spent moves behind the others with its own row");
            // Someone joins in between and someone leaves: the others stay as they are.
            Render(Hold("r1", Mate("a", 40), Mate("b", 315), Mate("d", 250)));
            Check(MateButtons(window) is [var first, var second, var third] && first == b && (string)second.Tag == "d" && third == a, "one who joins gets a row and one who leaves takes only his own");
            // A row opened by a click opens in place.
            Call(window, "Mate_Click", b, new RoutedEventArgs()); HostedCard.Settle();
            Check(MateButton(window, "b") == b && Says(b).Contains("35/40 to the next cube", StringComparison.Ordinal) && Visuals(b).OfType<StackPanel>().Count(p => p.Visibility == Visibility.Visible) == 2, "a click opens the details in the same row: " + Says(b));
            Call(window, "Mate_Click", b, new RoutedEventArgs());
            // The game put them in a party: a frame around them, and the one outside it keeps its row.
            Render(Hold("r1", Mate("a", 40), Mate("b", 315, "p1 f"), Mate("d", 250, "p1 f")));
            Check(PartyRooms(window) is [{ Shown: [MateBand, PartyMate { Key: "a" }] }] && MateButton(window, "a") == a, "a party gets its frame and the player outside it keeps the row");
            var framed = MateButton(window, "d")!; Render(Hold("r1", Mate("a", 40), Mate("b", 315, "p1 f"), Mate("d", 235, "p1 f")));
            Check(MateButton(window, "d") == framed && Says(framed).Contains("235", StringComparison.Ordinal), "a changed reading inside a frame keeps the frame's rows too");
            // Two parties, yours on top: the other one losing its frame leaves yours and its rows alone.
            Render(Hold("r1", Mate("a", 400, "p1"), Mate("b", 300, "p1"), Mate("c", 200, "p3"), Mate("d", 100, "p3"))); Button[] ours = [MateButton(window, "a")!, MateButton(window, "b")!]; var bands = Frames(window);
            Check(bands.Length == 2 && ReferenceEquals(bands[0], FrameOf(ours[0])) && ReferenceEquals(bands[1], FrameOf(MateButton(window, "c")!)), "two parties, two frames");
            Render(Hold("r1", Mate("a", 400, "p1"), Mate("b", 300, "p1"), Mate("c", 200, "p3")));
            Check(MateButtons(window).Length == 3 && MateButton(window, "a") == ours[0] && MateButton(window, "b") == ours[1] && Frames(window).SequenceEqual([bands[0]]), "a player leaving the party below takes that frame and rebuilds nothing of yours");
            // The one on top goes: the other one's frame stays its own.
            Render(Hold("r1", Mate("b", 300, "p2"), Mate("c", 200, "p2"), Mate("d", 100, "p3"), Mate("e", 90, "p3"))); bands = Frames(window); var lower = MateButton(window, "d");
            Render(Hold("r1", Mate("b", 300), Mate("d", 100, "p3"), Mate("e", 90, "p3")));
            Check(Frames(window).SequenceEqual([bands[1]]) && MateButton(window, "d") == lower, "nor does the party above when it goes");
            // Two rooms of the same name are two rooms.
            var twin = Hold("r2", Mate("d", 100)); twin = twin with { Room = twin.Room with { Name = "Room r1" } }; Render(Hold("r1", Mate("b", 300)), twin); var above = MateButton(window, "b"); Render(Hold("r1", Mate("b", 300)));
            Check(MateButtons(window).SequenceEqual([above]), "a room that goes leaves the one of the same name alone");
            // What a screen reader hears of the lists' items: the room, the frame and the players, not a type's name.
            Render(Hold("r1", Mate("a", 400, "p1"), Mate("b", 300, "p1"), Mate("c", 200))); var heard = Heard(UIElementAutomationPeer.CreatePeerForElement(Control<RowList>(window, "PartyList"))).ToArray();
            Check(new[] { "Room r1", "In your party in game · 3 players", "Heroa", "Herob", "Heroc" }.All(name => heard.Contains(name)) && !heard.Any(name => name.Contains("Odyle.", StringComparison.Ordinal)), "a screen reader hears the rooms, frames and players: " + string.Join(" | ", heard));
            // Clicked with the mouse, a row has no outline afterwards; with the keyboard it keeps both the keyboard and the outline.
            // (In the app the window is at the root and takes the keyboard; here it is the hosted card.)
            var root = (FrameworkElement)hosted.Source.RootVisual; root.Focusable = true; var opened = MateButton(window, "a")!; double Outline(Button row) => ((Border)row.Template.FindName("Focus", row)).Opacity;
            void Up(Button row, MouseButton button = MouseButton.Left) => row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = Mouse.MouseUpEvent });
            // The mouse's own press needs a pointer over the row: the row is told it is pressed instead.
            opened.Focus(); typeof(ButtonBase).GetProperty("IsPressed")!.SetValue(opened, true); Check(opened.IsKeyboardFocused && Outline(opened) == 0.8, "a row that is pressed has the keyboard"); Up(opened); HostedCard.Settle();
            Check(MateButton(window, "a") == opened && Says(opened).Contains("to the next cube", StringComparison.Ordinal) && Visuals(opened).OfType<StackPanel>().Count(p => p.Visibility == Visibility.Visible) == 2, "the mouse opens it");
            Check(window.Focusable && !opened.IsKeyboardFocused && Outline(opened) == 0 && Keyboard.FocusedElement == root, "and leaves no outline on it: " + Outline(opened) + " " + Keyboard.FocusedElement);
            opened.Focus(); opened.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); HostedCard.Settle();
            Check(MateButton(window, "a") == opened && Visuals(opened).OfType<StackPanel>().Count(p => p.Visibility == Visibility.Visible) == 1 && opened.IsKeyboardFocused && Outline(opened) == 0.8, "Enter closes it, and the keyboard stays on it with the outline");
            Up(opened, MouseButton.Right); Check(opened.IsKeyboardFocused && Outline(opened) == 0.8, "a right click, which opens nothing, leaves the keyboard on its row");
            // The time alone: a player who stops reporting turns stale after 45 seconds, counts the seconds, and is gone after 90.
            var offset = Field("serverOffset"); void Later(int seconds) { offset.SetValue(window, TimeSpan.FromSeconds(seconds)); Call(window, "RenderParty"); HostedCard.Settle(); }
            Render(Hold("r1", Mate("b", 315, seen: Stamp(now.AddDays(1))), Mate("d", 235))); b = MateButton(window, "b")!; var d = MateButton(window, "d")!; var amber = window.FindResource("Amber");
            Later(30); Check(Visuals(d).OfType<Ring>().Single().Fill != window.FindResource("StaleFill"), "a player seen half a minute ago is live");
            Later(50); Check(MateButton(window, "d") == d && Visuals(d).OfType<Ring>().Single().Fill == window.FindResource("StaleFill") && ((string)d.ToolTip).Contains("their reader stopped reporting", StringComparison.Ordinal) && Visuals(d).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<Run>()).Any(r => ReferenceEquals(r.Foreground, amber)), "then stale, in the same row: " + d.ToolTip);
            Later(95); Check(MateButtons(window).SequenceEqual([b]), "and gone after a minute and a half, the others as they were"); offset.SetValue(window, TimeSpan.Zero);

            // Whatever happens in two rooms, in any order: the list that kept its rows looks as one that never had any.
            Draw(fresh, [Hold("r1")]);
            var random = new Random(128); var differences = 0; string? difference = null; var seenRows = 0;
            string[] groups = ["", "", "p1", "p1 f", "p2 f", "p3", " f"];
            var players = Enumerable.Range(0, 14).Select(i => (Id: "x" + i, Value: random.Next(900), Group: "", In: i % 3 != 0, Seen: 0)).ToArray();
            for (var step = 0; step < 120; step++)
            {
                for (var changes = random.Next(1, 5); changes > 0; changes--)
                {
                    ref var p = ref players[random.Next(players.Length)];
                    switch (random.Next(5)) { case 0: p.Value = Math.Max(0, p.Value - 80); break; case 1: p.Value += 15; break; case 2: p.Group = groups[random.Next(groups.Length)]; break; case 3: p.In = !p.In; break; case 4: p.Seen = p.Seen == 0 ? 60 : 0; break; }
                }
                // Stamped once for both lists, half a second into its second, so that the ages they say do not differ by one.
                var at = DateTimeOffset.UtcNow.AddMilliseconds(-500); RoomMember[] members = [.. players.Where(p => p.In).Select(p => Mate(p.Id, p.Value, p.Group, Stamp(at.AddSeconds(-p.Seen))))];
                RoomSnapshot[] rooms = random.Next(9) == 0 ? [Hold("r2", [.. members.Skip(5)])] : [Hold("r1", [.. members.Take(8)]), Hold("r2", [.. members.Skip(5)])];
                Render(rooms); var blank = Control<RowList>(fresh, "PartyList"); blank.Rows = []; HostedCard.Settle(); blank.Rows = Control<RowList>(window, "PartyList").Rows; HostedCard.Settle();
                var (kept, anew) = (Drawn(window), Drawn(fresh)); seenRows += MateButtons(window).Length;
                if (kept != anew) { differences++; difference ??= $"step {step}:\n{kept}\n--- drawn from nothing:\n{anew}"; }
            }
            Check(differences == 0 && seenRows > 500, $"120 changes in two rooms look as drawn from nothing ({seenRows} rows): {differences} differ {difference}");
        }
        finally { foreach (var on in new[] { window, fresh }) on.Link.Api = null; }
        await Retire(fresh);
    }
}
