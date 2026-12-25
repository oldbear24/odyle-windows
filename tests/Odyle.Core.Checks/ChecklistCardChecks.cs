using Odyle.Core;

// The checklist beside the card (ChecklistCard.cs, #131): its lists and hints, a reset that passes while it is open, and
// whose answers count once the account changed. When a task is done is Checklist's (ChecklistChecks).
static class ChecklistCardChecks
{
    // A Tuesday, 19 hours before both default resets (07:00 UTC, Wednesday).
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-13T12:00:00Z");
    static readonly TaskResets resets = new();
    static string At(double minutes) => now.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static readonly UserTask[] listed = [new("d1", "u", "Dungeon", "daily", At(-5)), new("d2", "u", "Bounty", "daily"), new("w1", "u", "Raid", "weekly", At(-60 * 24 * 7)), new("w2", "u", "Boss", "weekly", At(-60 * 26)),
        new("a1", "u", "Nightmare", "weekly", Character: "alt", CharacterName: "Altie"), new("m1", "u", "Main only", "daily", Character: "main", CharacterName: "Mainy")];
    static CardFacts Card(string? character = null) => new(now) { Connected = true, AccountId = "u", Character = character is null ? null : new(character, "u", character, "Lumiel", "GLOBAL_EU", 0, false, false, "") };
    static string Rows(TaskList list) => string.Join(" | ", list.Tasks.Select(t => $"{t.Title}{(t.Done ? " ✓" : "")}: {t.Hint}"));
    public static void Run()
    {
        Shows(); Reset(); Answers();
        Console.WriteLine("The checklist's lists and hints, a reset passing, a disconnect and answers of the previous account passed.");
    }
    static void Shows()
    {
        var checklist = new AccountTasks(listed, resets, Loaded: true);
        var shown = ChecklistCard.Show(checklist, Card());
        Check(shown.Lists is [{ Cadence: "daily", Reset: "resets in 19h 0m" }, { Cadence: "weekly", Reset: "resets in 19h 0m" }], "a daily and a weekly list, each counting down to its reset");
        Check(Rows(shown.Lists[0]) == "Dungeon ✓: Done 5m ago · unchecks itself at the daily reset | Bounty: Still to do today", Rows(shown.Lists[1]) == "Raid: Still to do this week | Boss ✓: Done 1d ago · unchecks itself at the weekly reset", "ticks within the period count, older ones do not: " + Rows(shown.Lists[0]) + " / " + Rows(shown.Lists[1]));
        Check(shown.Hint == "Tick a task when it is done · it unchecks itself at the game's reset.", shown.Lists[0].ResetAt.StartsWith("Daily reset ", StringComparison.Ordinal) && shown.Lists[1].ResetAt.StartsWith("Weekly reset ", StringComparison.Ordinal) && shown.Lists[0].ResetAt.EndsWith(" local time", StringComparison.Ordinal), "the line under the lists and when each resets");
        Check(ChecklistCard.Show(checklist, Card("alt")).Lists[1].Tasks is [_, _, { Title: "Nightmare", Hint: "Altie · Still to do this week" }], ChecklistCard.Show(checklist, Card("alt")).Lists[0].Tasks.Length == 2, "the card's character brings its own list, named, and no other's comes along");
        // Ages go by this PC's clock, the periods by the server's.
        var skewed = ChecklistCard.Show(checklist, Card() with { Now = now.AddMinutes(-3), ServerOffset = TimeSpan.FromMinutes(3) });
        Check(skewed.Lists[0].Tasks[0].Hint.StartsWith("Done 2m ago", StringComparison.Ordinal) && skewed.Lists[0].Reset == "resets in 19h 0m", "a PC three minutes behind: " + skewed.Lists[0].Tasks[0].Hint);
        Check(ChecklistCard.Show(AccountTasks.None, Card()) is { Lists: [{ Tasks.Length: 0 }, { Tasks.Length: 0 }], Hint: "Loading your checklist…" }, ChecklistCard.Show(AccountTasks.None with { Loaded = true }, Card()).Hint.StartsWith("Add tasks on the dashboard", StringComparison.Ordinal),
            ChecklistCard.Show(checklist with { Tasks = [listed[^1]] }, Card("alt")).Hint.StartsWith("Add tasks on the dashboard", StringComparison.Ordinal), "loading, no tasks, and only another character's");
        Check(ChecklistCard.Show(checklist with { Problem = "The server did not answer in time." }, Card()) is { Hint: "Could not load the tasks: The server did not answer in time.", Lists: [{ Tasks.Length: 2 }, _] }, "a failed fetch says why and keeps the tasks");
        Check(ChecklistCard.Show(checklist, Card() with { Connected = false }) is { Lists.Length: 0, Hint: "Pair the app in settings to see your daily and weekly tasks." }, "a disconnect leaves no list");
        try
        {
            Localizer.Use("cs");
            Check(Rows(ChecklistCard.Show(checklist, Card()).Lists[0]) == "Dungeon ✓: Hotovo před 5 min · při denním resetu se samo odškrtne | Bounty: Dnes ještě zbývá", "in Czech: " + Rows(ChecklistCard.Show(checklist, Card()).Lists[0]));
        }
        finally { Localizer.Use("en"); }
    }
    // The panel stays open over a reset without news from the server.
    static void Reset()
    {
        var checklist = new AccountTasks([listed[0], listed[3]], resets, Loaded: true); var drawn = ChecklistCard.Periods(now, resets);
        // Tuesday's reset ends the day; the one a day later ends the week too.
        var tuesday = now.AddHours(-5); var wednesday = tuesday.AddDays(1);
        Check(ChecklistCard.Periods(tuesday, resets) == drawn, ChecklistCard.Periods(wednesday.AddSeconds(-1), resets) == drawn, ChecklistCard.Periods(tuesday.AddSeconds(-1), resets) is var before && before.Daily != drawn.Daily && before.Weekly == drawn.Weekly, ChecklistCard.Periods(wednesday, resets) is var after && after.Daily != drawn.Daily && after.Weekly != drawn.Weekly,
            "the lists stand until the very second of a reset, and the weekly one until its own");
        string Of(DateTimeOffset at) => string.Join(" ", ChecklistCard.Show(checklist, Card() with { Now = at }).Lists.Select(l => (l.Tasks[0].Done ? "done" : "open") + " " + l.Reset));
        Check(Of(wednesday.AddSeconds(-1)) == "done resets in under a minute done resets in under a minute", Of(wednesday) == "open resets in 1d 0h open resets in 7d 0h", "at the reset the ticks are gone and the countdown starts over: " + Of(wednesday));
        // The server's clock passes the reset, not this PC's.
        Check(ChecklistCard.Show(checklist, Card() with { Now = wednesday.AddMinutes(-1), ServerOffset = TimeSpan.FromMinutes(1) }).Lists[0].Tasks[0].Done == false, ChecklistCard.Show(checklist, Card() with { Now = wednesday, ServerOffset = TimeSpan.FromSeconds(-1) }).Lists[0].Tasks[0].Done, "by the server's clock");
        // The operators moved the reset.
        Check(ChecklistCard.Periods(now, new(13)) != drawn, ChecklistCard.ResetIn("daily", now, new(13)) == "resets in 1h 0m", "another reset hour redraws the lists");
    }
    static void Answers()
    {
        using PartyApi first = new("http://127.0.0.1:1"), second = new("http://127.0.0.1:1");
        var answer = new TasksResponse([listed[1]], new(9)); var none = AccountTasks.None;
        var answered = AccountTasks.Answered(first, first, answer, now)!;
        Check(answered is { Loaded: true, Problem: null, Tasks: [{ Id: "d2" }], Resets.DailyResetHour: 9 } && answered.FetchedAt == now, AccountTasks.Answered(first, first, new([]), now)!.Resets == new TaskResets(), "an answer replaces the checklist, with the default resets when it names none");
        Check(answered.Failed(first, first, "Too Many Requests.") is { Problem: "Too Many Requests.", Loaded: true, Tasks.Length: 1 }, "a failure keeps the tasks");
        // A request on its way while the account changes: the first account's answer or failure never reaches the second one, nor nobody.
        var switched = answered.Forget();
        Check(switched is { Loaded: false, Problem: null, Tasks.Length: 0 }, ChecklistCard.Show(switched, Card()).Hint == "Loading your checklist…", "another account starts without tasks");
        Check(AccountTasks.Answered(first, second, answer, now) is null, switched.Failed(first, second, "The server did not answer in time.") is null, "what the previous account's request brings changes nothing, though the server is the same");
        Check(AccountTasks.Answered(first, null, answer, now) is null, switched.Failed(first, null, "x") is null, "nor after a disconnect");
        Check(AccountTasks.Answered(second, second, new([listed[0]]), now) is { Tasks: [{ Id: "d1" }] }, "its own does");
        // For the reset reminders the checklist is fetched again after ten minutes.
        Check(none.Due(now), !answered.Due(now.AddMinutes(10)), answered.Due(now.AddMinutes(10).AddSeconds(1)), answered.Forget().Due(now), "when it is due again");
    }
}
