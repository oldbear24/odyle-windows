namespace Odyle.Core;

// The card's answers for play: each room's party line, and the next planned run with a Going
// toggle (the only thing the app changes about runs; planning stays on the dashboard).
// Going: the account has a place on it. Waiting: it joined a full run and waits for one (#119).
public sealed record NextRun(Room Room, PlannedRun Run, DateTimeOffset StartsAt, bool Going, int Attendees, bool Waiting = false)
{
    public bool Joined => Going || Waiting;
}

public static class RunChip
{
    static readonly TimeSpan Started = TimeSpan.FromMinutes(15), Ahead = TimeSpan.FromDays(1);

    // The soonest run of the account's rooms from 15 minutes ago to a day ahead: ones it has a place on
    // first, then ones it waits for a place on.
    public static NextRun? Pick(IEnumerable<RoomSnapshot> snapshots, string accountId, DateTimeOffset now) => accountId.Length == 0 ? null :
        snapshots.SelectMany(s => (s.Runs ?? []).Select(r => (Snapshot: s, Run: r, Start: Readiness.Parse(r.StartsAt))))
            .Where(x => x.Start is { } start && start > now - Started && start - now <= Ahead)
            .Select(x => new NextRun(x.Snapshot.Room, x.Run, x.Start!.Value, x.Run.Goes(accountId), Going(x.Run), x.Run.Waits(accountId)))
            .OrderBy(r => r.Going ? 0 : r.Waiting ? 1 : 2).ThenBy(r => r.StartsAt).FirstOrDefault();

    // How many go: the attendees with a place, not the ones waiting for one (they stay in Attendees).
    static int Going(PlannedRun run) => run.Attendees?.Count(run.Goes) ?? 0;

    // "Fire Temple · in 1h 20m · 3 going · Evening", or "starting now" from a minute before the start.
    public static string Line(NextRun run, DateTimeOffset now)
    {
        var left = run.StartsAt - now;
        var when = left <= TimeSpan.FromMinutes(1) ? Localizer.T("starting now") : Localizer.T("in {0}", Checklist.Remaining(left));
        return $"{run.Run.Dungeon} · {when} · {Localizer.T("{0} going", run.Attendees)} · {run.Room.Name}";
    }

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
            if (cubes.AtStart != cubes.Now) lines.Add(Localizer.T("≈{0} at the start by the Odyle clock, if nothing is spent", Localizer.Tn(cubes.AtStart, "{0} cube", "{0} cubes")));
        }
        return string.Join("\n", lines);
    }

    // What became of a run the account had joined and the card showed: cancelled, or moved. The server
    // deletes a cancelled run and one marked done alike, and takes Done only after the start, so a run
    // missing before its start was cancelled, as long as the account still sees the room and the room
    // still plans runs. Anything else (done, access lost, runs turned off) is no news of a cancellation (#122).
    public static string? Change(NextRun? before, IEnumerable<RoomSnapshot> snapshots, DateTimeOffset now)
    {
        if (before is not { Joined: true } || before.StartsAt <= now - Started) return null;
        if (snapshots.FirstOrDefault(s => s.Room.Id == before.Room.Id) is not { Runs: { } runs } room) return null;
        var still = runs.FirstOrDefault(r => r.Id == before.Run.Id);
        if (still is null) return before.StartsAt <= now || room.Room.Features is { Runs: false } ? null : Localizer.T("{0} at {1:HH:mm} was cancelled", before.Run.Dungeon, before.StartsAt.ToLocalTime().DateTime);
        return Readiness.Parse(still.StartsAt) is { } start && start != before.StartsAt ? Localizer.T("{0} moved to {1:ddd HH:mm}", before.Run.Dungeon, start.ToLocalTime().DateTime) : null;
    }

    // A room's party in one line: "Party · 2 cubes · lowest Kaelen · 1 not live".
    public static string PartyLine(PartyAnswer party, string accountId)
    {
        if (party.Lowest is not { } lowest) return Localizer.T("Party · nobody live");
        var name = lowest.User == accountId ? Localizer.T("you") : lowest.DisplayName;
        var line = Localizer.T("Party · {0} · lowest {1}", Localizer.Tn(party.Cubes, "{0} cube", "{0} cubes"), name);
        return party.Uncounted.Length > 0 ? line + " · " + Localizer.T("{0} not live", party.Uncounted.Length) : line;
    }
}
