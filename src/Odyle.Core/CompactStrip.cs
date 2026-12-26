namespace Odyle.Core;
// How the player wants the strip (#127, Settings → Window), kept on this PC; the default is the strip as it was before there
// was a choice. Players: whose chips follow yours, "" for everyone online in your rooms, Party for the party the game put
// you in, else a room's id. Column: the players under each other instead of side by side. The rest is what shows at all:
// your cubes, the countdown to the next tick, the next run and the players who are not live. What is wrong always shows.
public sealed record StripOptions(string? Players = "", bool Column = false, bool Cubes = true, bool Tick = true, bool Run = true, bool Stale = true)
{
    public const string Party = "party";
    public static readonly StripOptions Default = new();
    // Whose players show among the rooms you are in: a room that is gone counts as all of them.
    public string Whose(IEnumerable<Room> rooms) => Players is { Length: > 0 } chosen && (chosen == Party || rooms.Any(r => r.Id == chosen)) ? chosen : "";
}

// Compact mode (#29): the main window cut down to what matters while playing, your Odyle and
// your party's, in tight rows that stay easy to read, in the same place. Which characters it
// lists and its shortcuts are decided here, where the checks reach them.
public static class CompactStrip
{
    // The window's width in compact mode (the card is 320): a name, the cells, the Odyle and the cubes per row.
    public const double Width = 300;
    // At most this many other characters; the rest are counted in one line.
    public const int MateLimit = 10;

    // An other member's character as the compact window lists it: its Odyle, the cubes it
    // can open in its room, whether it is live (else stale), whose it is and where it was last seen;
    // Band, the party or force the game put it in with you or others listed (GameBands).
    public sealed record Mate(string Name, int Value, int Cubes, bool Live, string Player, Place? Location = null)
    {
        public Band Band { get; init; } = Band.None;
    }

    // Other members' characters shared in your rooms that are live or recently stale, each once
    // however many rooms show it: live ones first, then the most Odyle, with the players of one
    // party or force in the game together, yours first. Like the card's party list, offline
    // characters and your own are left out; Own is your row's band. whose: all your rooms ("") or one of them, or your
    // party in the game (StripOptions.Whose), also its players who are not live; stale: with the ones that are not.
    public static (Mate[] Mates, int More, Band Own) Mates(IEnumerable<RoomSnapshot> snapshots, string accountId, DateTimeOffset now, int perCube, int limit = MateLimit, string whose = "", bool stale = true)
    {
        var all = snapshots.ToArray(); var seen = new HashSet<string>(); var found = new List<(Mate Mate, string User, GameGroup? Group)>(); var mine = GameBands.Own(all, accountId, now); var party = whose == StripOptions.Party;
        foreach (var snapshot in all)
        {
            if (whose.Length > 0 && !party && snapshot.Room.Id != whose) continue;
            var cost = snapshot.Room.Cost > 0 ? snapshot.Room.Cost : Math.Max(1, perCube);
            foreach (var member in snapshot.Members.Where(m => m.User != accountId))
                foreach (var c in member.Characters.Where(c => c.Shared ?? true))
                {
                    if (party && (mine?.Party is not { Length: > 0 } ours || c.GameGroup?.Party != ours)) continue;
                    var state = Readiness.Of(c, now);
                    if ((state == Presence.Live || stale && state == Presence.Stale) && seen.Add(c.Id.Length > 0 ? c.Id : member.User + "|" + c.CharacterName))
                        found.Add((new(c.CharacterName, c.Value, c.Value / cost, state == Presence.Live, member.DisplayName, c.Location), member.User, state == Presence.Live ? c.GameGroup : null));
                }
        }
        var ordered = found.OrderByDescending(f => f.Mate.Live).ThenByDescending(f => f.Mate.Value).ToArray();
        var (own, rows) = GameBands.Arrange(ordered, f => (f.User, f.Group), accountId, mine);
        return (rows.Take(limit).Select(r => r.Item.Mate with { Band = r.Band }).ToArray(), Math.Max(0, rows.Length - limit), own);
    }

    // The shortcut that switches compact mode on and off from anywhere, chosen in Settings; ""
    // turns it off. A game or another app may already use one, so there is a choice.
    public const string DefaultHotkey = "Ctrl+Alt+O";
    public static readonly string[] Hotkeys = [DefaultHotkey, "Ctrl+Alt+K", "Ctrl+Shift+O", "Ctrl+Alt+F12", ""];

    // RegisterHotKey's modifiers (MOD_ALT 1, MOD_CONTROL 2, MOD_SHIFT 4, MOD_NOREPEAT 0x4000) and
    // virtual key of a shortcut such as "Ctrl+Alt+O", or null when it is not one Odyle offers.
    public static (uint Modifiers, uint Key)? Parse(string hotkey)
    {
        if (!Hotkeys.Contains(hotkey) || hotkey.Length == 0) return null;
        uint modifiers = 0x4000, key = 0;
        foreach (var part in hotkey.Split('+'))
        {
            switch (part)
            {
                case "Ctrl": modifiers |= 2; break;
                case "Alt": modifiers |= 1; break;
                case "Shift": modifiers |= 4; break;
                case [var letter] when letter is >= 'A' and <= 'Z': key = letter; break;
                case ['F', .. var number] when int.TryParse(number, out var f) && f is >= 1 and <= 24: key = (uint)(0x6F + f); break;
                default: return null;
            }
        }
        return key == 0 ? null : (modifiers, key);
    }
}
