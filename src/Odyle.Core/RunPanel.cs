namespace Odyle.Core;

// A player of the opened run: the dot's state, the player and the character they bring ("" when it is named like them),
// their Odyle at the start ("≈" for an estimate, a word when it is not known), what they are short of ("" when nothing),
// whether they can open a cube, the tooltip, and the whole row in words for screen readers.
public sealed record RunRow(string Name, string Character, Presence State, string Odyle, string Lacks, bool Ready, string Hint, string Spoken);
// The character you bring: "" is your best one, as the server counts without a pick.
public sealed record RunCharacter(string Id, string Label);
public sealed record RunChoice(RunCharacter[] Characters, string Chosen);
// A choice made on the card that the server does not have yet: for a run not joined it goes with the answer.
public sealed record RunPick(string RunId, string Character);
// The opened run: what its cube costs, the role it misses, its players, who waits for a place, from when everyone can open
// a cube ("" for each line with nothing to say), your characters to choose from (null: nothing to choose), and whether
// Can't come is offered and given.
public sealed record RunOpened(string Cost, string Missing, RunRow[] Players, string Waiting, string Everyone, RunChoice? Choice, bool CanSayCant, bool Cant);

// Who goes to the run on the card (#126): the line under it, and what a click opens. Who brings what and who is ready is
// RunReadiness.Party's; an answer the server does not know, or would refuse a viewer, is not offered.
public static class RunPanel
{
    // "3/5 going · 1 waiting · ≈2 ready"; "" while nobody goes. Without a reading of anyone it does not say how many are ready.
    public static string Counts(RunParty party) => party.Rows.Length == 0 ? "" : string.Join(" · ", new[]
    {
        party.Size > 0 ? Localizer.T("{0}/{1} going", party.Rows.Length, party.Size) : Localizer.T("{0} going", party.Rows.Length),
        party.Waiting.Length > 0 ? Localizer.Tn(party.Waiting.Length, "{0} waiting", "{0} waiting") : "",
        party.Known ? (party.Estimated ? "≈" : "") + Localizer.Tn(party.Ready, "{0} ready", "{0} ready") : "",
    }.Where(part => part.Length > 0));

    // The same in a sentence, for the line's tooltip.
    public static string CountsHint(RunParty party)
    {
        if (party.Rows.Length == 0) return "";
        var unknown = party.Rows.Count(r => !r.Known);
        return (party.Estimated ? "≈" : "") + Localizer.T("{0} of {1} can open a cube at the start · {2} Odyle", party.Ready, party.Rows.Length, party.Cost)
            + (unknown > 0 ? "\n" + Localizer.Tn(unknown, "{0} player without a reading", "{0} players without a reading") : "");
    }

    // named: the card says the run's cost already.
    public static RunOpened Open(NextRun run, RoomSnapshot snapshot, RunParty party, CardFacts card, bool named)
    {
        var answers = run.Room.Role != "viewer";
        return new(party.Unconfirmed ? Localizer.T("{0} Odyle per cube (unconfirmed)", party.Cost) : named ? "" : Localizer.T("{0} Odyle per cube", party.Cost),
            string.Join(" · ", party.Missing.Select(role => role == "tank" ? Localizer.T("no tank") : Localizer.T("no healer"))),
            party.Rows.Select(r => Row(r, card)).ToArray(),
            party.Waiting.Length > 0 ? Localizer.T("Waiting for a place: {0}", string.Join(", ", party.Waiting.Select(w => w.User == card.AccountId ? Localizer.T("you") : w.Name))) : "",
            RunReadiness.EveryoneFrom(party, card.ServerNow, card.Rules) is { } from && from > card.ServerNow ? Localizer.T("Everyone can open a cube from ≈ {0:ddd HH:mm}", from.ToLocalTime().DateTime) : "",
            answers ? Choice(run, snapshot, card) : null, answers && run.Run.Cant is not null, run.Cant);
    }

    static RunRow Row(Attendee a, CardFacts card)
    {
        var name = a.User == card.AccountId ? Localizer.T("You") : a.Name; var c = a.Character;
        if (c is null) return new(name, "", Presence.Unknown, Localizer.T("no reading"), "", false, "", $"{name} · {Localizer.T("no reading")}");
        var character = c.CharacterName == name ? "" : c.CharacterName; var about = a.Estimated ? "≈" : "";
        // Live with enough: what is read now. Everyone else counts with what they hold at the start.
        var odyle = !a.Known ? Localizer.T("no reading") : about + (a.HasNow ? c.Value : a.AtStart).ToString("N0", Localizer.Culture);
        var missing = a.Lacks > 0 ? Localizer.T("short {0}", about + a.Lacks.ToString("N0", Localizer.Culture)) : "";
        var hint = string.Join(" · ", new[]
        {
            c.ClassLine.Length > 0 ? $"{c.CharacterName} · {c.ClassLine}" : c.CharacterName, a.Picked ? Localizer.T("picked for this run") : "",
            a.State == Presence.Live ? Localizer.T("live from the game: {0} Odyle now", c.Value.ToString("N0", Localizer.Culture))
                : a.Known ? Localizer.T("estimated from {0} Odyle read {1}", c.Value.ToString("N0", Localizer.Culture), Times.Age(Readiness.Parse(c.LastReadingAt) ?? card.ServerNow, card.ServerNow)) : Localizer.T("no reading"),
            a.Estimated && a.AtStart != c.Value ? Localizer.T("≈{0} at the start by the Odyle clock, if nothing is spent", a.AtStart.ToString("N0", Localizer.Culture)) : "",
        }.Where(part => part.Length > 0));
        return new(name, character, a.State, odyle, missing, a.Claims, hint, string.Join(" · ", new[] { name, hint, missing, a.Claims ? Localizer.T("enough for a cube") : "" }.Where(part => part.Length > 0)));
    }

    // Your characters shared in the run's room, once there are two or more, for a server that takes a pick.
    static RunChoice? Choice(NextRun run, RoomSnapshot snapshot, CardFacts card)
    {
        var own = RunReadiness.SharedBy(snapshot, card.AccountId, card.Characters);
        if (run.Run.Picks is null || own.Length < 2) return null;
        var now = card.ServerNow; var best = RunReadiness.BroughtBy(own, null, now).Character;
        string Holds(Character c) => Readiness.Of(c, now) switch
        {
            Presence.Unknown => Localizer.T("no reading"),
            Presence.Live => c.Value.ToString("N0", Localizer.Culture),
            _ => "≈" + RunReadiness.ValueAt(c, now, now, card.Rules).ToString("N0", Localizer.Culture),
        };
        return new([new("", best is null ? Localizer.T("My best") : Localizer.T("My best · {0}", best.CharacterName)), .. own.Select(c => new RunCharacter(c.Id, $"{c.CharacterName} · {Holds(c)}"))], Brings(run, own, card.AccountId));
    }

    // The character an answer names: the one picked, "" for your best one, for one the room no longer sees and for a server
    // that takes no pick.
    public static string Brings(NextRun run, RoomSnapshot snapshot, CardFacts card) => Brings(run, RunReadiness.SharedBy(snapshot, card.AccountId, card.Characters), card.AccountId);
    static string Brings(NextRun run, Character[] own, string accountId) => run.Run.Picks?.GetValueOrDefault(accountId) is { } picked && own.Any(c => c.Id == picked) ? picked : "";

    // The run as the card counts it: with the choice made on it in place of the one the server has.
    public static NextRun With(NextRun run, RunPick? pick, string accountId)
    {
        if (pick?.RunId != run.Run.Id || run.Run.Picks is not { } known) return run;
        var picks = new Dictionary<string, string>(known); picks.Remove(accountId);
        if (pick.Character.Length > 0) picks[accountId] = pick.Character;
        return run with { Run = run.Run with { Picks = picks } };
    }
    // A choice made on the card is kept until the server has it: through every refresh for a run you have not joined, and
    // for one you joined until a snapshot says the same. A run no longer on the card takes it along.
    public static RunPick? Keep(RunPick? pick, NextRun? run, string accountId) =>
        pick?.RunId != run?.Run.Id || run is { Joined: true } && (run.Run.Picks?.GetValueOrDefault(accountId) ?? "") == pick?.Character ? null : pick;
}
