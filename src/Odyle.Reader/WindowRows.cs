using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Odyle.Core;
using static Odyle.Core.Localizer;

namespace Odyle.Reader;
// The rows the window's lists show (W#90: moved out of MainWindow.xaml.cs): records equal when they show the same,
// so a render that changes nothing keeps a list's items (MainWindow.ShowRows).
// What their ToString says is what a screen reader calls the list's item: the text on it, not the row's type.
public sealed record CharacterSharing(string Title, string Rooms) { public override string ToString() => $"{Title} · {Rooms}"; }
public sealed record LanguageChoice(string Code, string Name) { public override string ToString() => Name; }
public sealed record SizeChoice(int Percent, string Name) { public override string ToString() => Name; }
// Gap is the room above the row and Pad the room around it (the frames' nesting, GameBands.Nest); Edge is the
// chip's edge in compact mode (variant C's floating chips): blue in a party, violet in a force, else faint. Width is the
// chip's in a column (#127), where every chip has the same and stands on a line of its own; side by side each is as wide as
// what it says, and a long name is cut sooner (NameWidth).
public sealed record CompactMate(string Name, string Value, string Cubes, Brush Dot, string Hint)
{
    internal const double InColumn = 200;
    public double Width { get; init; } = double.NaN;
    public double NameWidth => double.IsNaN(Width) ? 110 : double.PositiveInfinity;
    public Thickness Gap { get; init; }
    public Thickness Pad { get; init; }
    public Brush? Edge { get; init; }
    // The name, the Odyle and what the dot, the edge and the tooltip say.
    public override string ToString() => $"{Name} · {Value} · {(Hint.StartsWith(Name + " · ", StringComparison.Ordinal) ? Hint[(Name.Length + 3)..] : Hint).Replace("\n", " · ", StringComparison.Ordinal)}";
}
// A party row (PartyCard) in its colours: the state's dot, the ring (Bar) and the tag after the name; its place follows
// the detail with a map pin.
public sealed record PartyMate : MateRow
{
    public PartyMate(MateRow row, Brush dot, Brush bar, Brush tagBrush) : base(row) { Dot = dot; Bar = bar; TagBrush = tagBrush; }
    public Brush Dot { get; }
    public Brush Bar { get; }
    public Brush TagBrush { get; }
    public Visibility DetailsVisibility => Open ? Visibility.Visible : Visibility.Collapsed;
    public string PlaceGap => Place.Length > 0 && Detail.Length > 0 ? " · " : "";
    public string Pin => Place.Length > 0 ? "\uE707 " : "";
}
// The players of one party (blue) or force (violet) in the game, framed together (GameBands.Nest):
// its label, player count and icon (the party list shows them), Items its rows and, in a force, its
// parties' frames; Gap is the room around the frame, Pad the room inside it.
public sealed record MateBand(string Label, string Count, string Icon, Brush Accent, Brush Edge, Brush Fill, object[] Items, Thickness Gap, Thickness Pad)
{
    // The game's id of the party or force.
    public string Id { get; init; } = "";
    public override string ToString() => string.Join(" · ", new[] { Label, Count }.Where(part => part.Length > 0));
}
// Summary is the room's party line (RunChip.PartyLine), mint while the party can do a cube. Shown is
// what the list shows: the cards, with the players the game put together framed (Entries).
public sealed record PartyRoom(string Name, PartyMate[] Mates, string Summary = "", Brush? SummaryBrush = null, object[]? Entries = null)
{
    public string Id { get; init; } = "";
    public string Header => Name.ToUpper(Culture);
    public string Online => T("{0} online", Mates.Length);
    // The party line only while others are online: "nobody live" beside "0 online" says nothing new.
    public Visibility SummaryVisibility => Mates.Length > 0 && Summary.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public object[] Shown => Entries ?? Mates;
}
// One of your characters (Roster) and the colour of when it is full. The row stays while what it says changes, so a tooltip
// open on it and a screen reader reading it keep their place.
public sealed class AltRow(RosterRow row, Brush mark) : INotifyPropertyChanged
{
    public RosterRow Row { get; private set; } = row;
    public Brush Mark { get; private set; } = mark;
    public event PropertyChangedEventHandler? PropertyChanged;
    // What a screen reader calls the list's item.
    public override string ToString() => Row.Line;
    private void Show(RosterRow row, Brush mark)
    {
        if (Row != row) { Row = row; PropertyChanged?.Invoke(this, new(nameof(Row))); }
        if (!Equals(Mark, mark)) { Mark = mark; PropertyChanged?.Invoke(this, new(nameof(Mark))); }
    }
    // Brings the list to these rows, each character's row staying its own.
    public static void Update(ObservableCollection<AltRow> list, IReadOnlyList<RosterRow> rows, Func<RosterRow, Brush> mark)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var at = i; while (at < list.Count && list[at].Row.Id != rows[i].Id) at++;
            if (at == list.Count) list.Insert(i, new(rows[i], mark(rows[i])));
            else { if (at != i) list.Move(at, i); list[i].Show(rows[i], mark(rows[i])); }
        }
        while (list.Count > rows.Count) list.RemoveAt(list.Count - 1);
    }
}
// A list of rows that contain rows, the party list: given anew (Rows), each row that is still there keeps its place in the
// window and only what it says changes, down to the rows inside it. A list given new items builds all of them again, which
// kept the window's thread busy for 55 ms with 20 players and 200 ms with 80, with every reading and place that changed
// (#128, docs/performance.md), and closed a tooltip open on any of them.
public sealed class RowList : System.Windows.Controls.ItemsControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows), typeof(IReadOnlyList<object>), typeof(RowList), new PropertyMetadata(null, (list, change) => Bring(((RowList)list).slots, (IReadOnlyList<object>?)change.NewValue ?? [])));
    // What the list shows; a row's template goes by its type.
    public IReadOnlyList<object>? Rows { get => (IReadOnlyList<object>?)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    private readonly ObservableCollection<Slot> slots = [];
    private static readonly DataTemplate template = Presenter();
    public RowList() { ItemTemplate = template; ItemsSource = slots; }
    private static DataTemplate Presenter()
    {
        var row = new FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter)); row.SetBinding(System.Windows.Controls.ContentPresenter.ContentProperty, new System.Windows.Data.Binding(nameof(Slot.Row)));
        var made = new DataTemplate(typeof(Slot)) { VisualTree = row }; made.Seal(); return made;
    }
    // A row's place in the list: its element stays while Row changes to one of the same type. A screen reader calls the
    // list's item by its text: the player's or the room's name, or the frame's label and how many it holds.
    public sealed class Slot(object row) : INotifyPropertyChanged
    {
        public object Row { get; private set; } = row;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Show(object row) { if (MainWindow.SameRows(Row, row)) return; Row = row; PropertyChanged?.Invoke(this, new(nameof(Row))); }
        public override string ToString() => Row switch { PartyMate mate => mate.Name, PartyRoom room => room.Name, _ => Row.ToString() ?? "" };
    }
    // A row stays the same character's, room's, party's or force's, wherever it moves.
    private static (Type, string) Of(object row) => (row.GetType(), row switch { PartyMate mate => mate.Key, PartyRoom room => room.Id, MateBand band => band.Icon + band.Id, _ => "" });
    private static void Bring(ObservableCollection<Slot> slots, IReadOnlyList<object> rows)
    {
        var keys = rows.Select(Of).ToArray(); var left = keys.ToList();
        for (var i = slots.Count - 1; i >= 0; i--) if (!left.Remove(Of(slots[i].Row))) slots.RemoveAt(i);
        for (var i = 0; i < rows.Count; i++)
        {
            var at = i; while (at < slots.Count && Of(slots[at].Row) != keys[i]) at++;
            if (at == slots.Count) { slots.Insert(i, new(rows[i])); continue; }
            // One that fell behind others goes to its new place at once, instead of each of them past it.
            if (at == i + 1) slots.Move(i, Math.Min(slots.Count - 1, Array.IndexOf(keys, Of(slots[i].Row), at)));
            else if (at != i) slots.Move(at, i);
            slots[i].Show(rows[i]);
        }
    }
}
// A player of the opened run (RunPanel) in the row's colours: the dot is mint live, amber for an estimate and faint without
// a reading, as in the party list; the Odyle is mint once it is enough for a cube.
public sealed record RunPlayer(RunRow Row, Brush Dot, Brush Ink)
{
    public string Character => Row.Character.Length > 0 ? "  " + Row.Character : "";
    public override string ToString() => Row.Spoken;
}
// A step between the game and the party (ReaderWatch) in Settings → Troubleshooting, in its state's colour; Spoken is the
// whole step for screen readers.
public sealed record StepRow(string Name, string Text, string Help, Brush Dot, Brush Ink, string Spoken)
{
    public Visibility HelpVisibility => Help.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public override string ToString() => Spoken;
}
// The daily or weekly list; Reset counts down while the window is open.
public sealed class TaskGroup(string cadence, TaskItem[] tasks) : INotifyPropertyChanged
{
    private string reset = "", resetAt = "";
    public string Cadence => cadence;
    public TaskItem[] Tasks => tasks;
    public string Header => cadence == "daily" ? T("DAILY") : T("WEEKLY");
    public string Progress => $"  {tasks.Count(t => t.Done)} / {tasks.Length}";
    public double Percent => tasks.Length == 0 ? 0 : tasks.Count(t => t.Done) * 100.0 / tasks.Length;
    public string Empty => cadence == "daily" ? T("No daily tasks yet · add them on the dashboard.") : T("No weekly tasks yet · add them on the dashboard.");
    public Visibility EmptyVisibility => tasks.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Reset { get => reset; set => Set(ref reset, value, nameof(Reset)); }
    public string ResetAt { get => resetAt; set => Set(ref resetAt, value, nameof(ResetAt)); }
    public override string ToString() => Header + " · " + Progress.Trim();
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set(ref string field, string value, string name) { if (field == value) return; field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }
}
