namespace Odyle.Core;

// The account's checklist as the server answered it last: its tasks, the game's resets, why the last fetch failed (null
// when it did not) and when it was fetched, for the reset reminders. A new one replaces it with each answer.
public sealed record AccountTasks(UserTask[] Tasks, TaskResets Resets, bool Loaded = false, string? Problem = null, DateTimeOffset FetchedAt = default)
{
    // Near a reset the checklist is fetched again once it is this old, also while its panel is closed.
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(10);
    public static readonly AccountTasks None = new([], new());

    // An answer, or a failure, counts only while the connection it was asked on (asked) is still the window's
    // (connected): one that comes after another account took over, or none, changes nothing and gives null.
    public static AccountTasks? Answered(PartyApi asked, PartyApi? connected, TasksResponse listed, DateTimeOffset now) =>
        asked != connected ? null : new(listed.Tasks, listed.Resets ?? new(), Loaded: true, FetchedAt: now);
    public AccountTasks? Failed(PartyApi asked, PartyApi? connected, string problem) => asked != connected ? null : this with { Problem = problem };
    // Another account, or none: the tasks were the previous one's.
    public AccountTasks Forget() => this with { Tasks = [], Loaded = false, Problem = null };
    public bool Due(DateTimeOffset now) => !Loaded || now - FetchedAt > FreshFor;
}
// One checklist task as the panel shows it: done within the current reset period or not.
public sealed record TaskItem(UserTask Task, bool Done, string Hint)
{
    public string Id => Task.Id;
    public string Title => Task.Title;
    // What a screen reader calls it in the list; whether it is done is the tick's to say.
    public override string ToString() => Title;
}
// The reset periods a checklist was drawn for: once either is over, the ticks in it are cleared.
public sealed record TaskPeriods(DateTimeOffset Daily, DateTimeOffset Weekly);
// The panel: the daily and the weekly list, none without a connection, and the line under them.
public sealed record TaskList(string Cadence, TaskItem[] Tasks, string Reset, string ResetAt);
public sealed record ChecklistView(TaskList[] Lists, string Hint);

// What the panel beside the card shows of the checklist (#131: moved out of MainWindow, which draws it); when a task is
// done and when the lists clear is Checklist's.
public static class ChecklistCard
{
    static readonly string[] Cadences = ["daily", "weekly"];

    public static TaskPeriods Periods(DateTimeOffset serverNow, TaskResets resets) => new(Checklist.PeriodStart("daily", serverNow, resets), Checklist.PeriodStart("weekly", serverNow, resets));

    public static ChecklistView Show(AccountTasks checklist, CardFacts card)
    {
        var shown = Checklist.Shown(checklist.Tasks, card.Character?.Id);
        return new(!card.Connected ? [] : Cadences.Select(cadence => new TaskList(cadence, shown.Where(t => t.Cadence == cadence).Select(t => Item(t, checklist.Resets, card)).ToArray(),
                ResetIn(cadence, card.ServerNow, checklist.Resets), ResetAt(cadence, card.ServerNow, checklist.Resets))).ToArray(),
            !card.Connected ? Localizer.T("Pair the app in settings to see your daily and weekly tasks.")
                : checklist.Problem is { } problem ? Localizer.T("Could not load the tasks: {0}", problem)
                : !checklist.Loaded ? Localizer.T("Loading your checklist…")
                : shown.Length == 0 ? Localizer.T("Add tasks on the dashboard under Daily & weekly; they show up here.")
                : Localizer.T("Tick a task when it is done · it unchecks itself at the game's reset."));
    }
    static TaskItem Item(UserTask task, TaskResets resets, CardFacts card)
    {
        var done = Checklist.IsDone(task, card.ServerNow, resets); var daily = task.Cadence == "daily";
        var age = Times.Age(Readiness.Parse(task.DoneAt) ?? card.ServerNow, card.Now);
        var hint = done ? (daily ? Localizer.T("Done {0} · unchecks itself at the daily reset", age) : Localizer.T("Done {0} · unchecks itself at the weekly reset", age)) : daily ? Localizer.T("Still to do today") : Localizer.T("Still to do this week");
        // A task of the character's own list says whose it is.
        return new(task, done, string.IsNullOrEmpty(task.CharacterName) ? hint : task.CharacterName + " · " + hint);
    }

    // now is the server's clock (CardFacts.ServerNow).
    public static string ResetIn(string cadence, DateTimeOffset now, TaskResets resets) => Localizer.T("resets in {0}", Checklist.Remaining(Checklist.NextReset(cadence, now, resets) - now));
    static string ResetAt(string cadence, DateTimeOffset now, TaskResets resets)
    {
        var at = Checklist.NextReset(cadence, now, resets).ToLocalTime().ToString("ddd d MMM HH:mm", Localizer.Culture);
        return cadence == "daily" ? Localizer.T("Daily reset {0} local time", at) : Localizer.T("Weekly reset {0} local time", at);
    }
}
