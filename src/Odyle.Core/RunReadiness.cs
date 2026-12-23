namespace Odyle.Core;

// Your cubes for a planned run (#124): Cost is what a cube of its dungeon takes, Character the one you bring (null when
// none of yours with a reading is shared in the run's room), Now the cubes it holds and AtStart the ones it is expected
// to hold when the run starts.
public sealed record RunCubes(int Cost, bool Unconfirmed = false, Character? Character = null, bool Picked = false, int Now = 0, int AtStart = 0);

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
        return c.Parts is { } parts && Readiness.Parse(c.LastReadingAt) is { } read ? OdyleClock.Of(parts.Base, parts.Bonus, read, at, rules, c.RegenTick, c.NaturalMax, c.AnsweredCap)?.Total ?? c.Value : c.Value;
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
        var cost = Cost(snapshot, run.Dungeon, perCube); var answer = new RunCubes(cost, Listed(snapshot, run.Dungeon) is { Cost: > 0, Unconfirmed: true });
        var shared = snapshot.Members.Where(m => m.User == accountId).SelectMany(m => m.Characters).Where(c => c.Shared ?? true).Select(c => Newer(c, mine.FirstOrDefault(x => x.Id == c.Id))).ToArray();
        var (character, picked) = BroughtBy(shared, run.Picks?.GetValueOrDefault(accountId), now);
        // A pick nobody read yet holds nothing to count.
        if (character is null || Readiness.Of(character, now) == Presence.Unknown) return answer;
        var start = Readiness.Parse(run.StartsAt) is { } at && at > now ? at : now;
        return answer with { Character = character, Picked = picked, Now = character.Value / cost, AtStart = ValueAt(character, start, now, rules) / cost };
    }
    static Character Newer(Character shown, Character? held) =>
        held is not null && Readiness.Parse(held.LastReadingAt) is { } at && (Readiness.Parse(shown.LastReadingAt) is not { } before || at > before) ? held : shown;
}
