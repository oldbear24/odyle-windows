namespace Odyle.Core;

// What became of a run you had joined, said until a moment.
public sealed record RunNotice(string RunId, string Text, DateTimeOffset Until);
// The planned runs as the card holds them from one render to the next, which is how a cancelled or moved one is noticed:
// Next, which the RUN tile, compact mode and the Discord status go by; OnCard, the one under the tiles: the same, or the run
// you opened as long as it is one of them; every run you joined as the snapshots last had them, and what became of those.
public sealed record ShownRun(NextRun? Next, NextRun? OnCard, NextRun[] Joined, RunNotice[] Notices)
{
    // Another account, or none: the runs and what became of them were the previous one's.
    public static readonly ShownRun None = new(null, null, [], []);
}
// What the card shows of it: the RUN tile's countdown to the next run, the line of the run under it and the notice ("" without one), and the button
// that answers (not for a viewer), which is quiet once you joined.
public sealed record RunView(string Countdown, string Line, string Notice, bool CanAnswer, bool Joined, string Answer, string AnswerHint)
{
    public bool Any => Line.Length > 0 || Notice.Length > 0;
}

// The next planned run under the card (#131: moved out of MainWindow, which draws it): soonest first, ones you go to
// before others, with a countdown and Going, or Waitlisted while a full run has no place for you. A run you had joined
// that was cancelled or moved says so for 30 minutes, whether the card showed it or another one. Who goes and what the
// opened run says is RunPanel's.
public static class RunCard
{
    public static readonly TimeSpan NoticeFor = TimeSpan.FromMinutes(30);

    // The runs after a render of what the window knows now, from the ones held before it. open is the run opened on the card
    // (null: none). The second between two snapshots only brings the next run up to date (news: false): what became of a
    // joined run can only be read from new snapshots.
    public static ShownRun Follow(ShownRun before, CardFacts card, string? open = null, bool news = true)
    {
        var next = card.Connected ? RunChip.Pick(card.Snapshots, card.AccountId, card.ServerNow) : null;
        var shown = open is null || next is null ? next : RunChip.Pick(card.Snapshots, card.AccountId, card.ServerNow, open);
        if (!news) return before with { Next = next, OnCard = shown };
        var told = before.Joined.Select(run => (run.Run.Id, Text: RunChip.Change(run, card.Snapshots, card.ServerNow))).Where(x => x.Text is not null)
            .Select(x => new RunNotice(x.Id, x.Text!, card.ServerNow + NoticeFor)).ToArray();
        // News of a run replaces what was said of it before.
        return new(next, shown, card.Connected ? Some(RunChip.Joined(card.Snapshots, card.AccountId)) : [], Some([.. before.Notices.Where(n => n.Until > card.ServerNow && !told.Any(t => t.RunId == n.RunId)), .. told]));
    }
    static T[] Some<T>(T[] list) => list.Length > 0 ? list : [];

    // now is the server's clock (CardFacts.ServerNow), as for Follow. An opened run's button says what it does; closed, it
    // says your answer.
    public static RunView Show(ShownRun run, DateTimeOffset now, bool open = false)
    {
        var next = run.OnCard;
        return new(run.Next is not { } soonest ? "—" : soonest.StartsAt > now ? Times.Countdown(soonest.StartsAt - now) : Localizer.T("now"),
            next is null ? "" : RunChip.Line(next, now), string.Join("\n", run.Notices.Where(n => now < n.Until).Select(n => n.Text)),
            next is not null && next.Room.Role != "viewer", next is { Joined: true },
            next is { Joined: true } && open ? Localizer.T("Leave") : next is { Going: true } ? Localizer.T("Going ✓") : next is { Waiting: true } ? Localizer.T("Waitlisted") : Localizer.T("Join"),
            next is { Going: true } ? Localizer.T("You are going · click to leave this run")
                : next is { Waiting: true } ? Localizer.T("The run is full and you are waiting for a place · click to leave the waitlist")
                : next is { Full: true } ? Localizer.T("The run is full · join to wait for a place") : Localizer.T("Go to this run"));
    }

    // Your cubes for that run while its dungeon costs something else than the card counts with (#124), else null: the run's
    // line then says its own count and cost, and the card's cubes and compact mode's name theirs, so the two never look
    // like one. A viewer brings no character.
    public static RunCubes? Cubes(NextRun? run, CardFacts card)
    {
        if (run is null || run.Room.Role == "viewer" || Array.Find(card.Snapshots, s => s.Room.Id == run.Room.Id) is not { } snapshot) return null;
        var cubes = RunReadiness.Of(snapshot, run.Run, card.AccountId, card.Characters, card.ServerNow, card.Rules, card.PerCube);
        return cubes.Cost != card.PerCube ? cubes : null;
    }

    // The word beside the card's cubes, with their cost while the run on it has another one (named).
    public static string CubeWord(int? value, bool named, CardFacts card) =>
        value is not { } total ? (card.Paired ? Localizer.T("cubes") : "")
            : named ? Localizer.Tn(total / card.PerCube, "cube at {1}", "cubes at {1} each", card.PerCube) : Localizer.Tn(total / card.PerCube, "cube", "cubes");
}
