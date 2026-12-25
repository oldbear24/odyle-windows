using System.Text.RegularExpressions;

namespace Odyle.Core;

// Hides names for streaming (#127): while it is On, whatever Odyle shows on this PC of players, characters and rooms is
// asked for here first and says "Player 2", "Character 1" and "Room 1". (Legions: Odyle reads none; a room called like one
// is a room.) A label is given when its owner is first seen, the players online before the others, and stays theirs while
// Odyle runs, whatever the order and also when the switch goes off and on. A player's character is called as its player, a
// second one "Player 2 (2)"; the account's own are "Character 1", "Character 2".
// What the server gets and what decides anything goes on with the names; the views are given masked data (Of) instead, so a
// text made from them cannot hold one. Any thread may ask (the log's lines).
public sealed partial class NameMask
{
    private sealed class Mine(string id, string name, string label) { public string Id = id, Name = name; public readonly string Label = label; }
    private readonly Lock sync = new();
    private readonly Dictionary<string, string> players = [], rooms = [], characters = [];
    private readonly Dictionary<string, int> owned = [];
    private readonly List<Mine> mine = [];
    // Every name heard, for texts people wrote (Text), and what finds them; and those of players.
    private readonly Dictionary<string, string> heard = [], called = [];
    private Regex? finder;
    private volatile bool on;
    public bool On { get => on; set => on = value; }

    // ----- One name -----
    // The account's character by its name alone, as the game says it; it is remembered also while names show, so that a line
    // that says it already can be masked later.
    public string Own(string name) { lock (sync) { var label = OwnLabel("", name); return on ? label : name; } }
    // A player or a room of whom only the name is known (a call to a run).
    public string Player(string name) { if (!on) return name; lock (sync) return called.TryGetValue(name, out var known) ? known : PlayerLabel("name|" + name, name); }
    public string RoomName(string id, string name) { if (!on) return name; lock (sync) return RoomLabel(id, name); }

    private string OwnLabel(string id, string name)
    {
        if (name.Length == 0) return "";
        var found = id.Length > 0 ? mine.Find(m => m.Id == id) ?? mine.Find(m => m.Id.Length == 0 && m.Name == name) : mine.Find(m => m.Name == name);
        if (found is null) mine.Add(found = new(id, name, Localizer.T("Character {0}", mine.Count + 1)));
        if (id.Length > 0) found.Id = id;
        found.Name = name;
        return Heard(name, found.Label);
    }
    private string PlayerLabel(string user, string name)
    {
        // Somebody known by the name alone until now keeps the label.
        if (!players.TryGetValue(user, out var label)) players[user] = label = players.Remove("name|" + name, out var before) ? before : Localizer.T("Player {0}", players.Count + 1);
        called.TryAdd(name, label);
        return Heard(name, label);
    }
    private string CharacterLabel(string user, string player, Character c)
    {
        if (c.CharacterName.Length == 0) return "";
        var key = c.Id.Length > 0 ? c.Id : user + "|" + c.CharacterName;
        if (!characters.TryGetValue(key, out var label))
        {
            var count = owned[user] = owned.GetValueOrDefault(user) + 1;
            characters[key] = label = count == 1 ? player : $"{player} ({count})";
        }
        return Heard(c.CharacterName, label);
    }
    private string RoomLabel(string id, string name)
    {
        if (!rooms.TryGetValue(id, out var label)) rooms[id] = label = Localizer.T("Room {0}", rooms.Count + 1);
        return Heard(name, label);
    }
    private string Heard(string name, string label) { if (name.Length > 0 && heard.TryAdd(name, label)) finder = null; return label; }

    // ----- What the views are given -----
    private string account = "";
    private readonly Kept<Character> ownCharacters = new();
    private readonly Kept<Room> ownRooms = new();
    private readonly Kept<RoomSnapshot> ownSnapshots = new();
    public CardFacts Of(CardFacts card)
    {
        if (!on) return card;
        lock (sync)
        {
            var own = ownCharacters.Of(card.Characters, Own);
            return card with
            {
                Characters = own, Character = card.Character is not { } shown ? null : Array.Find(own, c => c.Id == shown.Id) ?? Own(shown),
                Rooms = ownRooms.Of(card.Rooms, Of), Snapshots = Of(card.Snapshots, card.AccountId),
            };
        }
    }
    // The rooms as the account sees them: a run's note is somebody's own words, so it is left out. Its dungeon is from the
    // server's catalog.
    public RoomSnapshot[] Of(RoomSnapshot[] snapshots, string accountId)
    {
        if (!on) return snapshots;
        lock (sync)
        {
            if (account != accountId) { account = accountId; ownSnapshots.Forget(); }
            if (ownSnapshots.Same(snapshots)) return ownSnapshots.Shown;
            // Players nobody named yet get their labels here, live ones first, so those on screen have the low numbers.
            foreach (var (member, _) in snapshots.SelectMany(s => s.Members.Where(m => m.User != accountId && !players.ContainsKey(m.User)).Select(m => (Member: m, State: Best(m, Readiness.Parse(s.ServerNow) ?? default))))
                .OrderBy(x => x.State).ToArray()) PlayerLabel(member.User, member.DisplayName);
            return ownSnapshots.Of(snapshots, s => s with { Room = Of(s.Room), Members = [.. s.Members.Select(Of)], Runs = s.Runs?.Select(r => r.Note.Length > 0 ? r with { Note = "" } : r).ToArray() });
        }
    }
    private static Presence Best(RoomMember member, DateTimeOffset now) => member.Characters.Where(c => c.Shared ?? true).Select(c => Readiness.Of(c, now)).DefaultIfEmpty(Presence.Unknown).Min();
    private Character Own(Character c) => c with { CharacterName = OwnLabel(c.Id, c.CharacterName) };
    private Room Of(Room room) => room with { Name = RoomLabel(room.Id, room.Name) };
    private RoomMember Of(RoomMember member)
    {
        if (member.User == account) return member with { DisplayName = Heard(member.DisplayName, Localizer.T("You")), Characters = [.. member.Characters.Select(Own)] };
        var player = PlayerLabel(member.User, member.DisplayName);
        return member with { DisplayName = player, Characters = [.. member.Characters.Select(c => c with { CharacterName = CharacterLabel(member.User, player, c) })] };
    }
    // The checklist: a task's title is the player's own words, of which only the names heard are masked.
    public AccountTasks Of(AccountTasks checklist)
    {
        if (!on) return checklist;
        lock (sync) return checklist with { Problem = checklist.Problem is { } problem ? Text(problem) : null, Tasks = [.. checklist.Tasks.Select(t => t with { Title = Text(t.Title), CharacterName = t.CharacterName is { Length: > 0 } name ? OwnLabel(t.Character ?? "", name) : t.CharacterName })] };
    }
    // The server's alerts.
    public CapAlert Of(CapAlert a) => a with { CharacterName = Alerted(a.CharacterId, a.CharacterName) };
    public AffordAlert Of(AffordAlert a) => a with { CharacterName = Alerted(a.CharacterId, a.CharacterName) };
    public ShortAlert Of(ShortAlert a) => a with { CharacterName = Alerted(a.CharacterId, a.CharacterName), Room = RoomName(a.RoomId, a.Room) };
    public EntryAlert Of(EntryAlert a) => a with { Entries = [.. a.Entries.Select(e => e.CharacterName is { Length: > 0 } name ? e with { CharacterName = Alerted(e.CharacterId ?? "", name) } : e)] };
    public PartyReady Of(PartyReady a) => a with { Room = RoomName(a.RoomId, a.Room) };
    public RunInvite Of(RunInvite a) => a with { Room = RoomName(a.RoomId, a.Room), By = Player(a.By) };
    private string Alerted(string id, string name) { if (!on) return name; lock (sync) return OwnLabel(id, name); }

    // The masked records of an array, made anew only for those that changed: the strip asks for them several times a second.
    private sealed class Kept<T> where T : class
    {
        private T[] given = [];
        public T[] Shown { get; private set; } = [];
        public bool Same(T[] now)
        {
            if (now.Length != given.Length) return false;
            for (var i = 0; i < now.Length; i++) if (!ReferenceEquals(now[i], given[i])) return false;
            return true;
        }
        public T[] Of(T[] now, Func<T, T> mask)
        {
            if (Same(now)) return Shown;
            var next = new T[now.Length];
            for (var i = 0; i < now.Length; i++) next[i] = i < given.Length && ReferenceEquals(now[i], given[i]) ? Shown[i] : mask(now[i]);
            given = [.. now];
            return Shown = next;
        }
        public void Forget() => given = Shown = [];
    }

    // ----- Texts people wrote -----
    // The names heard so far in a text, in any case and, from four letters on, with whatever ending (Czech bends names:
    // Kaelina, Kaelinu). A name Odyle never heard cannot be told from any other word, so words of others that need not show
    // (a run's note, the operators' announcement) are left out instead.
    public string Text(string text)
    {
        if (!on || text.Length == 0) return text;
        lock (sync)
        {
            if (heard.Count == 0) return text;
            if (finder is null)
            {
                var names = heard.OrderByDescending(h => h.Key.Length).ToArray(); found = [.. names.Select(h => h.Value)];
                finder = new(@"(?<![\p{L}\p{N}])(?:" + string.Join('|', names.Select((h, i) => $"(?<n{i}>{Form(h.Key)})")) + @")(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);
            }
            return finder.Replace(text, m => found[Which(m)]);
        }
    }
    private string[] found = [];
    private static int Which(Match m) { var at = 0; while (!m.Groups["n" + at].Success) at++; return at; }
    private static string Form(string name) => name.Length < 4 ? Regex.Escape(name)
        : $@"(?i:{Regex.Escape(name.Length > 4 && "aeiouyáéíóúůýě".Contains(char.ToLowerInvariant(name[^1])) ? name[..^1] : name)})[\p{{L}}\p{{N}}]*";
    private const string Unheard = "[name]";

    // The log's last lines for Copy diagnostics: written before the names were hidden, also by an earlier run whose players
    // nobody knows any more. The names heard are masked, and so is what the log's own sentences name; the titles of
    // notifications and the operators' announcements are left out, with the lines that go on from them.
    public string[] Lines(IReadOnlyCollection<string> lines)
    {
        if (!on) return [.. lines];
        var text = string.Join('\n', lines); text = Words().Replace(text, m => m.Groups["what"].Value + "[left out, names are hidden]");
        foreach (var sentence in sentences) text = sentence.Replace(text, m => { var who = m.Groups["who"]; var at = who.Index - m.Index; return m.Value[..at] + Named(who.Value) + m.Value[(at + who.Length)..]; });
        return Text(text).Split('\n');
    }
    private string Named(string name) { lock (sync) return heard.TryGetValue(name, out var label) ? label : (mine.Exists(m => m.Label == name) ? name : Unheard); }
    [GeneratedRegex(@"(?<what>\bINFO  (?:Notification|Announcement from the server): ).*(?:\n {4}.*)*", RegexOptions.CultureInvariant)] private static partial Regex Words();
    private const string Unsupported = "Detected {0}, but its server ({1}) is not supported yet. Its Odyle is not saved.", Unknown = "The server of {0} is not supported yet";
    private static readonly Regex[] sentences =
    [
        .. new[]
        {
            "Decoder: own character {0}, server ", " INFO  {0} was named before the character ", "Offline: {0} is followed and saved once ", " INFO  {0} · {1} is saved to the account.", "No Odyle yet on {0}: the rooms are told.",
            "No Odyle yet on {0}, not told to the server", "Did not take over {0}: the game loaded ", "Took over {0} ({1} Odyle) ", "Handing {0} over to the restart.",
        }.Concat([Unsupported, Czech.Texts[Unsupported], Unknown, Czech.Texts[Unknown]]).Select(s => new Regex(Regex.Escape(s).Replace(@"\{0}", "(?<who>.+?)", StringComparison.Ordinal).Replace(@"\{1}", ".+?", StringComparison.Ordinal), RegexOptions.CultureInvariant)),
    ];
}
