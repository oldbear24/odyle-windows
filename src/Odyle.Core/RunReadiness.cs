namespace Odyle.Core;

// Your cubes for a planned run (#124): Cost is what a cube of its dungeon takes, Character the one you bring (null when
// none of yours with a reading is shared in the run's room), Now the cubes it holds and AtStart the ones it is expected
// to hold when the run starts, or holds now once it has (Started).
public sealed record RunCubes(int Cost, bool Unconfirmed = false, Character? Character = null, bool Picked = false, int Now = 0, int AtStart = 0, bool Started = false);
// One player with a place on a run (#126) and the character they bring: none when nothing of theirs with a reading is
// shared in the room, and State Unknown also for one they picked that nobody read yet. AtStart is the Odyle it is
// expected to hold when the run starts (now, once it has), Cost what a cube of the dungeon takes.
public sealed record Attendee(string User, string Name, Character? Character, bool Picked, Presence State, int AtStart, int Cost)
{
    public bool Known => Character is not null && State != Presence.Unknown;
    // Whether they can open a cube at the start, and what is missing until they can (0 when nothing is, or nothing is known).
    public bool Claims => Known && AtStart >= Cost;
    public int Lacks => Known ? Math.Max(0, Cost - AtStart) : 0;
    // Enough right now by a live reading. Every other answer about the start rests on the Odyle clock or on a saved value,
    // so it is an estimate, except a live value the clock adds nothing to.
    public bool HasNow => State == Presence.Live && Character!.Value >= Cost;
    public bool Estimated => Known && !HasNow && !(State == Presence.Live && AtStart == Character!.Value);
}
// Who goes to a run and who of them can open a cube, by the dashboard's rules: Rows are the players with a place, in the
// order they answered, Waiting those waiting for one, Size the dungeon's party size (0 when not set) and
// Missing the roles ("tank", "healer") nobody of the party brings. Started: the start is over, and who has less than a
// cube's cost may well have opened theirs, so nobody is called ready or short any more (RunPanel).
public sealed record RunParty(int Cost, bool Unconfirmed, int Size, Attendee[] Rows, (string User, string Name)[] Waiting, string[] Missing, bool Started = false)
{
    public int Ready => Rows.Count(r => r.Claims);
    public bool AllReady => Rows.Length > 0 && Ready == Rows.Length;
    // Somebody counted as ready is so by an estimate only.
    public bool Estimated => Rows.Any(r => r.Claims && r.Estimated);
    // Nobody with a reading: how many are ready is not known, which is not the same as none.
    public bool Known => Rows.Any(r => r.Known);
}

// What a planned run takes and which character a player brings to it: the dashboard's rules (src/runready.js and
// src/catalog.js there, runCost in its backend), so a run counts the same on the card and on the room's page. A run
// counts at its dungeon's own cost when the catalog has one, else at the server's Odyle per cube.
public static class RunReadiness
{
    // Dungeon names match as the server matches them: trimmed, inner spaces collapsed, any case.
    static string Key(string? name) => string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    public static CatalogDungeon? Listed(RoomSnapshot snapshot, string dungeon) => snapshot.Catalog?.FirstOrDefault(d => d is not null && Key(d.Name) == Key(dungeon));
    public static int Cost(RoomSnapshot snapshot, string dungeon, int perCube) =>
        Listed(snapshot, dungeon)?.Cost is > 0 and var own ? own : snapshot.Room.Cost > 0 ? snapshot.Room.Cost : Math.Max(1, perCube);

    // The value a character is expected to hold at a moment: its value now if live and the moment is now, else the Odyle
    // clock's projection from its last reading (natural regeneration only, an estimate), else its last saved value.
    public static int ValueAt(Character c, DateTimeOffset at, DateTimeOffset now, ClockRules? rules)
    {
        if (at <= now && Readiness.Of(c, now) == Presence.Live) return c.Value;
        return c.Parts is { } parts && Readiness.Parse(c.LastReadingAt) is { } read ? OdyleClock.TotalAt(parts.Base, parts.Bonus, read, at, rules, c.RegenTick, c.NaturalMax, c.AnsweredCap) ?? c.Value : c.Value;
    }

    // The character a player brings: their pick, else their best live one, else their best one with a reading; ties keep
    // the one listed first. characters are the player's own shared in the run's room.
    public static (Character? Character, bool Picked) BroughtBy(IReadOnlyCollection<Character> characters, string? pick, DateTimeOffset now)
    {
        if (pick is { Length: > 0 } && characters.FirstOrDefault(c => c.Id == pick) is { } picked) return (picked, true);
        static Character? Best(IEnumerable<Character> list) => list.Aggregate((Character?)null, (top, c) => top is null || c.Value > top.Value ? c : top);
        return (Best(characters.Where(c => Readiness.Of(c, now) == Presence.Live)) ?? Best(characters.Where(c => Readiness.Of(c, now) != Presence.Unknown)), false);
    }

    // The account's cubes for a run of the room. mine are its characters as the app holds them: one read since the
    // snapshot counts with its newer reading, so the run follows the card at once.
    public static RunCubes Of(RoomSnapshot snapshot, PlannedRun run, string accountId, IReadOnlyCollection<Character> mine, DateTimeOffset now, ClockRules? rules, int perCube)
    {
        var cost = Cost(snapshot, run.Dungeon, perCube); var answer = new RunCubes(cost, Unconfirmed(snapshot, run.Dungeon), Started: Started(run, now));
        // A pick nobody read yet holds nothing to count.
        return Attends(snapshot, run, accountId, mine, now, rules, cost) is { Known: true } brings
            ? answer with { Character = brings.Character, Picked = brings.Picked, Now = brings.Character!.Value / cost, AtStart = brings.AtStart / cost } : answer;
    }
    public static bool Started(PlannedRun run, DateTimeOffset now) => Readiness.Parse(run.StartsAt) is { } at && at <= now;
    static bool Unconfirmed(RoomSnapshot snapshot, string dungeon) => Listed(snapshot, dungeon) is { Unconfirmed: true };
    static Attendee Attends(RoomSnapshot snapshot, PlannedRun run, string user, IReadOnlyCollection<Character> mine, DateTimeOffset now, ClockRules? rules, int cost)
    {
        var (character, picked) = BroughtBy(SharedBy(snapshot, user, mine), run.Picks?.GetValueOrDefault(user), now);
        return Bringing(user, NameOf(snapshot, user), character, picked, run, now, rules, cost);
    }
    // The player as they would go with that character: how the opened run counts them, and each character you may choose.
    public static Attendee Bringing(string user, string name, Character? character, bool picked, PlannedRun run, DateTimeOffset now, ClockRules? rules, int cost)
    {
        var start = Readiness.Parse(run.StartsAt) is { } at && at > now ? at : now;
        return new(user, name, character, picked, character is null ? Presence.Unknown : Readiness.Of(character, now), character is null ? 0 : ValueAt(character, start, now, rules), cost);
    }
    // A player's characters shared in the room, the account's own (mine) with their newer readings.
    public static Character[] SharedBy(RoomSnapshot snapshot, string user, IReadOnlyCollection<Character> mine) =>
        snapshot.Members.Where(m => m.User == user).SelectMany(m => m.Characters).Where(c => c.Shared ?? true).Select(c => Newer(c, mine.FirstOrDefault(x => x.Id == c.Id))).ToArray();
    static string NameOf(RoomSnapshot snapshot, string user) => snapshot.Members.FirstOrDefault(m => m.User == user)?.DisplayName is { Length: > 0 } name ? name : Localizer.T("Member");

    // The run's party: the attendees with a place, each with the character they bring. The server says who waits.
    public static RunParty Party(RoomSnapshot snapshot, PlannedRun run, IReadOnlyCollection<Character> mine, DateTimeOffset now, ClockRules? rules, int perCube)
    {
        var cost = Cost(snapshot, run.Dungeon, perCube); var attendees = run.Attendees ?? [];
        var rows = attendees.Where(run.Goes).Select(user => Attends(snapshot, run, user, mine, now, rules, cost)).ToArray();
        return new(cost, Unconfirmed(snapshot, run.Dungeon), Math.Max(0, Listed(snapshot, run.Dungeon)?.PartySize ?? 0), rows,
            attendees.Where(run.Waits).Select(user => (user, NameOf(snapshot, user))).ToArray(), Missing(rows.Select(r => r.Character?.ClassName).ToArray(), snapshot.ClassRoles ?? []), Started(run, now));
    }

    static readonly string[] Watched = ["tank", "healer"];
    // The tank or healer a party misses (src/runs.js makeUp): once three or more go, when the server's table names a class
    // for that role and nobody brings one. A party without a class known says nothing.
    public static string[] Missing(IReadOnlyCollection<string?> classes, IReadOnlyCollection<ClassRole> roles)
    {
        if (classes.Count < 3 || !classes.Any(c => c is { Length: > 0 })) return [];
        bool Plays(string role) => classes.Any(c => c is { Length: > 0 } && string.Equals(roles.FirstOrDefault(r => string.Equals(r?.Class, c, StringComparison.OrdinalIgnoreCase))?.Role, role, StringComparison.Ordinal));
        return Watched.Where(role => roles.Any(r => r?.Role == role) && !Plays(role)).ToArray();
    }

    // The earliest moment, now or a regeneration tick in the next week, at which everyone of the party is expected to hold a
    // cube; null when somebody never does, brings nobody known, or the operators paused the clock. The projections only grow
    // with time, so each player is asked from the moment the ones before them reached.
    public static DateTimeOffset? EveryoneFrom(RunParty party, DateTimeOffset now, ClockRules? rules)
    {
        rules ??= ClockRules.Default;
        if (rules.Paused || party.Rows.Length == 0 || party.Rows.Any(r => !r.Known)) return null;
        DateTimeOffset[] moments = [now, .. OdyleClock.Ticks(now, now.AddDays(7), rules.TickHours)]; var at = 0;
        foreach (var row in party.Rows)
        {
            while (at < moments.Length && ValueAt(row.Character!, moments[at], now, rules) < party.Cost) at++;
            if (at == moments.Length) return null;
        }
        return moments[at];
    }
    static Character Newer(Character shown, Character? held) =>
        held is not null && Readiness.Parse(held.LastReadingAt) is { } at && (Readiness.Parse(shown.LastReadingAt) is not { } before || at > before) ? held : shown;
}
