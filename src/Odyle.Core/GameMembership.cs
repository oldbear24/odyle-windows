using System.Buffers.Binary;
using System.Globalization;

namespace Odyle.Core;

/// <summary>
/// The game account's timed benefits (opcode 3B E3), sent inside an LZ4 bundle at every character login and
/// the same on every character of the game account. Its payload is a varint count, then that many 21-byte
/// records: the benefit's id (u8), its kind (u32 LE), when it started and when it ends (u64 LE, Unix
/// milliseconds). The Special Quai Membership is the kind-4 records: on 2026-12-11 the owner's login carried
/// ids 34, 35 and 37 to 42, all kind 4 with the same start and end, and the end matched the game's
/// "18d 22h" left. One character also had id 44 of kind 8 (60 days, meaning unknown), which is no membership.
/// The backend takes the end (POST /api/odyle/game-membership) and warns before it.
/// </summary>
public static class GameMembership
{
    public const byte Opcode0 = 0x3b, Opcode1 = 0xe3;
    /// <summary>The kind of the membership's records.</summary>
    public const uint MembershipKind = 4;
    private const int RecordBytes = 21;
    // An end outside these bounds is no membership's: before the game's launch years, or further ahead
    // than any membership is sold.
    private static readonly DateTimeOffset Earliest = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Horizon = TimeSpan.FromDays(731);

    /// <summary>A time as the backend takes it: UTC with milliseconds, "2026-12-30T16:55:35.687Z".</summary>
    public static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH':'mm':'ss'.'fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>The records of a 3B E3 payload (after the opcode), or null unless they end exactly with it. Never throws.</summary>
    public static List<BenefitRecord>? Walk(ReadOnlySpan<byte> payload)
    {
        var p = 0;
        if (!OdyleDecoder.TryVarint(payload, ref p, out var count) || count > (ulong)(payload.Length / RecordBytes) || (ulong)(payload.Length - p) != count * RecordBytes) return null;
        var records = new List<BenefitRecord>((int)count);
        for (; p < payload.Length; p += RecordBytes)
            records.Add(new(payload[p], BinaryPrimitives.ReadUInt32LittleEndian(payload[(p + 1)..]), BinaryPrimitives.ReadInt64LittleEndian(payload[(p + 5)..]), BinaryPrimitives.ReadInt64LittleEndian(payload[(p + 13)..])));
        return records;
    }

    /// <summary>
    /// What a 3B E3 payload says, or null when it does not walk whole. Until is the latest end of its membership
    /// records within the bounds (2020 to two years after now), null without one: a frame without them does not
    /// say there is no membership, since no frame of an account without one has been seen.
    /// </summary>
    public static MembershipObservation? Read(ReadOnlySpan<byte> payload, DateTimeOffset now)
    {
        if (Walk(payload) is not { } records) return null;
        DateTimeOffset? until = null;
        foreach (var record in records)
            if (record.Kind == MembershipKind && record.End is { } end && end >= Earliest && end <= now + Horizon && (until is null || end > until)) until = end;
        return new(records, until);
    }
}

/// <summary>One timed benefit of the game account: its id, kind, start and end in Unix milliseconds as sent.</summary>
public readonly record struct BenefitRecord(byte Id, uint Kind, long StartMs, long EndMs)
{
    /// <summary>The start as a time, null when the number is none.</summary>
    public DateTimeOffset? Start => Time(StartMs);
    /// <summary>The end as a time, null when the number is none.</summary>
    public DateTimeOffset? End => Time(EndMs);
    private static DateTimeOffset? Time(long ms) => ms is >= 0 and <= 253402300799999 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
    private static string Text(DateTimeOffset? at, long ms) => at is { } time ? GameMembership.Iso(time) : ms.ToString(CultureInfo.InvariantCulture);
    // For the log: "id 34 kind 4 2026-09-30T15:55:26.667Z → 2026-12-30T16:55:35.687Z".
    public override string ToString() => $"id {Id} kind {Kind} {Text(Start, StartMs)} → {Text(End, EndMs)}";
}

/// <summary>One 3B E3 frame: every record it holds, and the membership's end when it holds one.</summary>
public sealed record MembershipObservation(IReadOnlyList<BenefitRecord> Records, DateTimeOffset? Until);

/// <summary>
/// A warning of the backend's membership job, on the account's topic (odyle-dashboard 2.9.0): the membership
/// the game reported ends within three days ("soon"), within 24 hours ("today"), or has ended and the account
/// was switched to no membership ("ended"). The app shows it in the tray when the account's notification
/// settings want membership warnings there; it shows no other trace of the membership.
/// </summary>
public sealed record MembershipAlert(string State, string Until)
{
    public static bool Known(string? state) => state is "soon" or "today" or "ended";
    public (string Title, string Text) Notice(DateTimeOffset now)
    {
        if (State == "ended") return (Localizer.T("Your membership has ended"), Localizer.T("The Odyle clock now counts with the cap without the membership. Renewed it? Log in to the game with Odyle running and it reads the new end."));
        var end = Readiness.Parse(Until);
        var local = end?.ToLocalTime();
        if (State == "today")
        {
            var today = local is { } at && at.Date == now.ToLocalTime().Date;
            return (today ? Localizer.T("Your membership ends today") : Localizer.T("Your membership ends tomorrow"), Localizer.T("The game's membership ends at {0}.", local?.ToString("HH:mm", Localizer.Culture) ?? ""));
        }
        var days = end is { } until ? Math.Max(1, (long)Math.Ceiling((until - now).TotalDays)) : 1;
        return (Localizer.Tn(days, "Your membership ends in {0} day", "Your membership ends in {0} days"), Localizer.T("The game's membership ends {0}. Renew it in the game to keep its benefits.", local?.ToString(Localizer.Language == "cs" ? "ddd d. M. HH:mm" : "ddd d MMM HH:mm", Localizer.Culture) ?? ""));
    }
}
