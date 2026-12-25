namespace Odyle.Core;

// The card's answers for play: each room's party line, and the next planned run with a Going
// toggle (the only thing the app changes about runs; planning stays on the dashboard).
// Going: the account has a place on it. Waiting: it joined a full run and waits for one (#119).
public sealed record NextRun(Room Room, PlannedRun Run, DateTimeOffset StartsAt, bool Going, int Attendees, bool Waiting = false)
{
    public bool Joined => Going || Waiting;
    // The account answered that it cannot come.
    public bool Cant { get; init; }
    // Its party is complete: joining now means waiting for a place (servers with a waitlist).
    public bool Full { get; init; }
}

public static class RunChip
{
    static readonly TimeSpan Shown = TimeSpan.FromMinutes(15), Ahead = TimeSpan.FromDays(1);

    // The soonest run of the account's rooms from 15 minutes ago to a day ahead: ones it has a place on
    // first, then ones it waits for a place on, and last ones it cannot come to. keep is the run opened on the card, which
    // stays as long as it is one of them, so a refresh never swaps the run under an answer.
    public static NextRun? Pick(IEnumerable<RoomSnapshot> snapshots, string accountId, DateTimeOffset now, string? keep = null) => accountId.Length == 0 ? null :
        snapshots.SelectMany(s => (s.Runs ?? []).Select(r => (Snapshot: s, Run: r, Start: Readiness.Parse(r.StartsAt))))
            .Where(x => x.Start is { } start && start > now - Shown && start - now <= Ahead)
            .Select(x => Of(x.Snapshot, x.Run, x.Start!.Value, accountId))
            .OrderBy(r => r.Run.Id == keep ? 0 : 1).ThenBy(r => r.Going ? 0 : r.Waiting ? 1 : r.Cant ? 3 : 2).ThenBy(r => r.StartsAt).FirstOrDefault();
    // Every run of the account's rooms it joined, however far ahead: what becomes of any of them is told (Change).
    public static NextRun[] Joined(IEnumerable<RoomSnapshot> snapshots, string accountId) => accountId.Length == 0 ? [] :
        snapshots.SelectMany(s => (s.Runs ?? []).Where(r => r.Attendees?.Contains(accountId) == true).Select(r => (Snapshot: s, Run: r, Start: Readiness.Parse(r.StartsAt))))
            .Where(x => x.Start is not null).Select(x => Of(x.Snapshot, x.Run, x.Start!.Value, accountId)).ToArray();
    static NextRun Of(RoomSnapshot snapshot, PlannedRun run, DateTimeOffset start, string accountId)
    {
        var going = Going(run);
        return new(snapshot.Room, run, start, run.Goes(accountId), going, run.Waits(accountId))
        { Cant = run.Cant?.Contains(accountId) == true, Full = run.Waiting is not null && RunReadiness.Listed(snapshot, run.Dungeon)?.PartySize is > 0 and var size && going >= size };
    }

    // How many go: the attendees with a place, not the ones waiting for one (they stay in Attendees).
    static int Going(PlannedRun run) => run.Attendees?.Count(run.Goes) ?? 0;

    // "in 1h 20m", "starting now" within a minute of the start, then "started 5m ago", as the dashboard words it.
    public static string StartsIn(TimeSpan left) => left > TimeSpan.FromMinutes(1) ? Localizer.T("in {0}", Checklist.Remaining(left))
        : left > TimeSpan.FromMinutes(-1) ? Localizer.T("starting now") : Localizer.T("started {0} ago", Checklist.Remaining(-left));
    // "Fire Temple · in 1h 20m · Evening". Who goes is RunPanel.Counts.
    public static string Line(NextRun run, DateTimeOffset now) => $"{run.Run.Dungeon} · {StartsIn(run.StartsAt - now)} · {run.Room.Name}";

    // Your cubes for the run at its own cost: "2 cubes at 80 Odyle each", "≈" when the Odyle clock brings another by the
    // start, and the character when you bring another one than the card shows. The cost alone without a character to count.
    public static string CubesLine(RunCubes cubes, string? shownCharacter)
    {
        if (cubes.Character is not { } character) return Localizer.T("{0} Odyle per cube", cubes.Cost);
        var line = (cubes.AtStart != cubes.Now ? "≈" : "") + Localizer.Tn(cubes.AtStart, "{0} cube at {1} Odyle", "{0} cubes at {1} Odyle each", cubes.Cost);
        return character.Id == shownCharacter ? line : $"{line} · {character.CharacterName}";
    }

    // What that line rests on, for its tooltip.
    public static string CubesHint(NextRun run, RunCubes cubes)
    {
        var lines = new List<string> { cubes.Unconfirmed ? Localizer.T("{0} · {1} Odyle per cube (unconfirmed)", run.Run.Dungeon, cubes.Cost) : Localizer.T("{0} · {1} Odyle per cube", run.Run.Dungeon, cubes.Cost) };
        if (cubes.Character is not { } character) lines.Add(Localizer.T("None of your characters with a reading is shared in {0}, so your cubes are not counted.", run.Room.Name));
        else
        {
            lines.Add($"{character.CharacterName} · {Localizer.T("{0} now", Localizer.Tn(cubes.Now, "{0} cube", "{0} cubes"))}{(cubes.Picked ? " · " + Localizer.T("picked for this run") : "")}");
            if (cubes.AtStart != cubes.Now) lines.Add(Expected(Localizer.Tn(cubes.AtStart, "{0} cube", "{0} cubes"), cubes.Started));
        }
        return string.Join("\n", lines);
    }

    // What an estimate is of: of the start while that is ahead, then of now.
    public static string Expected(string what, bool started) => started ? Localizer.T("≈{0} now by the Odyle clock, if nothing was spent", what) : Localizer.T("≈{0} at the start by the Odyle clock, if nothing is spent", what);

    // What became of a run the account had joined: cancelled, or moved. The server
    // deletes a cancelled run and one marked done alike, and takes Done only after the start, so a run
    // missing before its start was cancelled, as long as the account still sees the room and the room
    // still plans runs. Anything else (done, access lost, runs turned off) is no news of a cancellation (#122).
    public static string? Change(NextRun? before, IEnumerable<RoomSnapshot> snapshots, DateTimeOffset now)
    {
        if (before is not { Joined: true } || before.StartsAt <= now - Shown) return null;
        if (snapshots.FirstOrDefault(s => s.Room.Id == before.Room.Id) is not { Runs: { } runs } room) return null;
        var still = runs.FirstOrDefault(r => r.Id == before.Run.Id);
        // The day is named too unless the run was to start within a day, as the ones the card shows are.
        if (still is null) return before.StartsAt <= now || room.Room.Features is { Runs: false } ? null : before.StartsAt - now <= Ahead
            ? Localizer.T("{0} at {1:HH:mm} was cancelled", before.Run.Dungeon, before.StartsAt.ToLocalTime().DateTime) : Localizer.T("{0} on {1:ddd d MMM HH:mm} was cancelled", before.Run.Dungeon, before.StartsAt.ToLocalTime().DateTime);
        return Readiness.Parse(still.StartsAt) is { } start && start != before.StartsAt ? Localizer.T("{0} moved to {1}", before.Run.Dungeon, Times.When(start, now)) : null;
    }

    // A room's party in one line: "Party · 2 cubes · lowest Kaelen · 1 not live".
    public static string PartyLine(PartyAnswer party, string accountId)
    {
        if (party.Lowest is not { } lowest) return Localizer.T("Party · nobody live");
        var name = lowest.User == accountId ? Localizer.T("you") : lowest.DisplayName;
        var line = Localizer.T("Party · {0} · lowest {1}", Localizer.Tn(party.Cubes, "{0} cube", "{0} cubes"), name);
        return party.Uncounted.Length > 0 ? line + " · " + Localizer.Tn(party.Uncounted.Length, "{0} not live", "{0} not live") : line;
    }
}
