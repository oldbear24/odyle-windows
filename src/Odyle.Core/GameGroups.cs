using System.Buffers.Binary;

namespace Odyle.Core;
// The party and the force (an alliance of parties) the own character is in, as the rosters the game
// server sends that character say (Global, seen on the owner's client on 2026-10-28). The ids the
// game gives the party and the force are read, and the other members' names (Teammates), never
// anything else of them. A roster counts only when it lists the own character by its entity id
// (the 3336 varint).
public enum GroupChange { Party, PartyEnded, Force, ForceLeft, ForceEnded }
// Key is the party's or force's id as 16 lowercase hex digits (the wire's eight bytes in order);
// Member the character id of the own roster entry (Party, Force) or of the player who left
// (ForceLeft); Owner the entity id a roster listed.
public sealed record GameGroupEvent(GroupChange Change, string Key = "", ulong Member = 0, ulong Owner = 0);
public static class GameGroups
{
    private const int GuidLength = 36;
    // The backend's teammate adapter registry lists this name (backend/odyle/protocols.go).
    public const string TeammatesAdapter = "global-teammates-v1";
    // The most names one roster gives, as many as the backend takes in one request.
    public const int TeammatesLimit = 48;
    // Whether a frame is one of the rosters, which need the own entity id to be read.
    public static bool IsRoster(ReadOnlySpan<byte> frame) => frame.Length >= 2 && (frame[0], frame[1]) is (0x00, 0x92) or (0x02, 0x96);
    // A whole frame, opcode first; null for anything without the layout seen on Global.
    public static GameGroupEvent? Read(ReadOnlySpan<byte> frame, ulong? own)
    {
        if (frame.Length < 2) return null;
        var payload = frame[2..];
        return (frame[0], frame[1]) switch
        {
            (0x00, 0x92) when own is { } id => Roster(payload, id, GroupChange.Party),
            (0x02, 0x96) when own is { } id => Roster(payload, id, GroupChange.Force),
            // 1F 92, the own party ended or was left: one byte (the reason).
            (0x1f, 0x92) when payload.Length == 1 => new(GroupChange.PartyEnded),
            // 22 96, a player left the force: u64 character id, the id of their party (8 bytes), one byte.
            (0x22, 0x96) when payload.Length == 17 => new(GroupChange.ForceLeft, Key(payload[8..16]), BinaryPrimitives.ReadUInt64LittleEndian(payload)),
            // 2E 96, the force ended: its id (8 bytes), one byte.
            (0x2e, 0x96) when payload.Length == 9 => new(GroupChange.ForceEnded, Key(payload[..8])),
            _ => null,
        };
    }
    // The other members' names of the own party's or force's roster (00 92, 02 96), for the armory's
    // scout on the server: each member entry (a GUID where Roster finds the own one) other than the
    // own gives its name, a character name as GameIdentity.TryName reads one, each once, at most
    // TeammatesLimit. Their entity ids, account GUIDs, character ids, legions and the rest are never
    // read. Empty for anything else, and for a roster that does not list the own entity.
    public static IReadOnlyList<string> Teammates(ReadOnlySpan<byte> frame, ulong? own) =>
        own is { } id && IsRoster(frame) && Read(frame, id) is { } roster ? TeammatesOf(frame, roster) : [];
    // The same for a frame Read already took as the own roster (roster is what it answered), without
    // reading the frame a second time; empty for the other events.
    public static IReadOnlyList<string> TeammatesOf(ReadOnlySpan<byte> frame, GameGroupEvent roster) =>
        roster.Change is GroupChange.Party or GroupChange.Force && IsRoster(frame) ? Names(frame[2..], roster.Owner) : [];
    private static List<string> Names(ReadOnlySpan<byte> p, ulong id)
    {
        var names = new List<string>();
        for (var i = 9; i + 9 + GuidLength + 8 < p.Length && names.Count < TeammatesLimit; i++)
        {
            if (p[i + 8] != GuidLength || !Guid(p.Slice(i + 9, GuidLength))) continue;
            var at = i + 9 + GuidLength + 8; var length = p[at];
            if (BinaryPrimitives.ReadUInt32LittleEndian(p[i..]) != id && at + 1 + length <= p.Length && GameIdentity.TryName(p.Slice(at + 1, length), out var name)
                && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);
            i = at;
        }
        return names;
    }
    // 00 92 (party) and 02 96 (force): u8 flags, the group's id (8 bytes), its leader and settings,
    // then the members, each u8 mask, u8 slot, u32 entity id, 4 bytes, the account GUID (u8 36 and
    // 36 characters), u64 character id, the name (u8 length, UTF-8) and more. The member entry with
    // the own entity id is found by that id followed by a GUID; the names are Teammates'.
    private static GameGroupEvent? Roster(ReadOnlySpan<byte> p, ulong own, GroupChange change)
    {
        if (p.Length < 9 + 10 + GuidLength + 8 || own is 0 or > uint.MaxValue || !p[1..9].ContainsAnyExcept((byte)0)) return null;
        for (var i = 9; i + 9 + GuidLength + 8 <= p.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(p[i..]) != own || p[i + 8] != GuidLength || !Guid(p.Slice(i + 9, GuidLength))) continue;
            var member = BinaryPrimitives.ReadUInt64LittleEndian(p[(i + 9 + GuidLength)..]);
            return new(change, Key(p[1..9]), member, own);
        }
        return null;
    }
    // 8-4-4-4-12 hex digits.
    private static bool Guid(ReadOnlySpan<byte> s)
    {
        for (var i = 0; i < s.Length; i++)
            if (i is 8 or 13 or 18 or 23 ? s[i] != (byte)'-' : !char.IsAsciiHexDigit((char)s[i])) return false;
        return true;
    }
    private static string Key(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);
}
// What the rosters said about the named character: its party and force ids, "" outside one. They
// belong to the entity id the roster listed: once the game names another one, they are forgotten.
// Leaving the party (1F 92) leaves the force too. The game sends a roster only when the group forms
// or changes, so a restart of the app hands them to the next start (Restore).
public sealed class GroupTracker
{
    // The backend's group adapter registry lists this name (backend/odyle/protocols.go).
    public const string Adapter = "global-group-v1";
    public string Party { get; private set; } = "";
    public string Force { get; private set; } = "";
    // The entity id the rosters listed, 0 before one.
    public ulong Owner { get; private set; }
    // The own roster entry's character id, 0 before one: a player leaving the force (22 96) is matched by it.
    public ulong Member { get; private set; }
    // When the last roster came.
    private DateTimeOffset rosterAt;
    // A change the decoder read; true when the party or the force is another now.
    public bool Observe(GameGroupEvent e, DateTimeOffset now)
    {
        var before = (Party, Force);
        switch (e.Change)
        {
            case GroupChange.Party or GroupChange.Force:
                if (e.Owner != Owner) { Party = Force = ""; Owner = e.Owner; }
                if (e.Change == GroupChange.Party) Party = e.Key; else Force = e.Key;
                Member = e.Member; rosterAt = now;
                break;
            case GroupChange.PartyEnded: Party = Force = ""; break;
            case GroupChange.ForceLeft when Member != 0 && e.Member == Member: Force = ""; break;
            case GroupChange.ForceEnded when e.Key == Force: Force = ""; break;
        }
        return before != (Party, Force);
    }
    // The game named the character with this entity id at said: what another one's rosters said before is not its. One
    // that came after the name is the next character's, and the game would not send it again: it stays for that name.
    public void Named(ulong entity, DateTimeOffset said) { if (Owner != 0 && Owner != entity && rosterAt <= said) Reset(); }
    public void Reset() { Party = Force = ""; Owner = Member = 0; }
    // What the previous start's rosters said, handed over a restart of the app (update, language): the
    // game's connection and its entity ids carry on, so they hold until a roster, an end or another
    // character says otherwise. Nothing changes once this start read a roster itself, or for no group
    // or ids not in the roster's form (16 lowercase hex digits, "" outside one).
    public bool Restore(string party, string force, ulong owner, ulong member)
    {
        static bool Id(string id) => id.Length == 0 || id.Length == 16 && id.All(char.IsAsciiHexDigitLower);
        if (Owner != 0 || owner == 0 || party.Length == 0 && force.Length == 0 || !Id(party) || !Id(force)) return false;
        Party = party; Force = force; Owner = owner; Member = member;
        return true;
    }
}
