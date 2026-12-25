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
public sealed record CharacterSharing(string Title, string Rooms);
public sealed record LanguageChoice(string Code, string Name);
// Gap is the room above the row and Pad the room around it (the frames' nesting, GameBands.Nest); Edge is the
// chip's edge in compact mode (variant C's floating chips): blue in a party, violet in a force, else faint.
public sealed record CompactMate(string Name, string Value, string Cubes, Brush Dot, string Hint)
{
    public Thickness Gap { get; init; }
    public Thickness Pad { get; init; }
    public Brush? Edge { get; init; }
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
public sealed record MateBand(string Label, string Count, string Icon, Brush Accent, Brush Edge, Brush Fill, object[] Items, Thickness Gap, Thickness Pad);
// Summary is the room's party line (RunChip.PartyLine), mint while the party can do a cube. Shown is
// what the list shows: the cards, with the players the game put together framed (Entries).
public sealed record PartyRoom(string Name, PartyMate[] Mates, string Summary = "", Brush? SummaryBrush = null, object[]? Entries = null)
{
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
// A player of the opened run (RunPanel) in the row's colours: the dot is mint live, amber for an estimate and faint without
// a reading, as in the party list; the Odyle is mint once it is enough for a cube.
public sealed record RunPlayer(RunRow Row, Brush Dot, Brush Ink)
{
    public string Character => Row.Character.Length > 0 ? "  " + Row.Character : "";
}
// A step between the game and the party (ReaderWatch) in Settings → Troubleshooting, in its state's colour; Spoken is the
// whole step for screen readers.
public sealed record StepRow(string Name, string Text, string Help, Brush Dot, Brush Ink, string Spoken)
{
    public Visibility HelpVisibility => Help.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set(ref string field, string value, string name) { if (field == value) return; field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }
}
