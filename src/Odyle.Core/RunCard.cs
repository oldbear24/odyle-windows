namespace Odyle.Core;

// The next planned run as the card holds it from one render to the next, which is how a cancelled or moved one is
// noticed: the run it shows, and what became of one you had joined, said until NoticeUntil.
public sealed record ShownRun(NextRun? Next = null, string Notice = "", DateTimeOffset NoticeUntil = default)
{
    // Another account, or none: the runs and what became of them were the previous one's.
    public static readonly ShownRun None = new();
}
// What the card shows of it: the RUN tile's countdown, the run's line and the notice ("" without one), and the button
// that answers (not for a viewer), which is quiet once you joined.
public sealed record RunView(string Countdown, string Line, string Notice, bool CanAnswer, bool Joined, string Answer, string AnswerHint)
{
    public bool Any => Line.Length > 0 || Notice.Length > 0;
}

// The next planned run under the card (#131: moved out of MainWindow, which draws it): soonest first, ones you go to
// before others, with a countdown and Going, or Waitlisted while a full run has no place for you. A run you had joined
// that was cancelled or moved says so for 30 minutes.
public static class RunCard
{
    public static readonly TimeSpan NoticeFor = TimeSpan.FromMinutes(30);

    // The run after a render of what the window knows now, from the one shown before it.
    public static ShownRun Follow(ShownRun before, CardFacts card)
    {
        var next = card.Connected ? RunChip.Pick(card.Snapshots, card.AccountId, card.ServerNow) : null;
        return RunChip.Change(before.Next, card.Snapshots, card.ServerNow) is { } change ? new(next, change, card.ServerNow + NoticeFor) : before with { Next = next };
    }

    // now is the server's clock (CardFacts.ServerNow), as for Follow.
    public static RunView Show(ShownRun run, DateTimeOffset now)
    {
        var next = run.Next;
        return new(next is null ? "—" : next.StartsAt > now ? Times.Countdown(next.StartsAt - now) : Localizer.T("now"),
            next is null ? "" : RunChip.Line(next, now), now < run.NoticeUntil ? run.Notice : "",
            next is not null && next.Room.Role != "viewer", next is { Joined: true },
            next is { Going: true } ? Localizer.T("Going ✓") : next is { Waiting: true } ? Localizer.T("Waitlisted") : Localizer.T("Join"),
            next is { Going: true } ? Localizer.T("You are going · click to leave this run")
                : next is { Waiting: true } ? Localizer.T("The run is full and you are waiting for a place · click to leave the waitlist") : Localizer.T("Go to this run"));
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
