using System;
using System.IO;
using System.Text.Json;
using Odyle.Core;

namespace Odyle.Reader;
// The live character a restarting Odyle (update, language) hands to the next start. The
// game names a character only after a loading screen (login, teleport, channel change), so
// without it the new start would wait for the next one. Total is the last reading, already saved on the
// account; the next start sends it again under its own session, with the adapter name that
// read it. Base and Bonus are the game's two numbers of that reading, for the Odyle clock and the
// card's rings; builds before 1.2.1 hand over the total only. Party and Force are the game's ids of
// the character's party and force ("" outside one), GroupOwner the entity id their rosters listed
// and GroupMember the own roster entry's character id (GroupTracker): the game sends a roster only
// when the group forms or changes; builds before 1.2.2 hand over none. Nothing secret is kept. A
// hand-over written by an older build carries stat owner fields too, which are ignored.
public sealed record Handover(string Endpoint, string AccountId, string CharacterId, string CharacterKey, string CharacterName,
    int Total, string ParserVersion, CandidateSource Source, DateTimeOffset SavedAt, int? Base = null, int? Bonus = null,
    string Party = "", string Force = "", ulong GroupOwner = 0, ulong GroupMember = 0);
public static class HandoverStore
{
    // A restart takes seconds; an older hand-over may no longer describe what the game plays.
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    // Checks point this at a temporary file so they never touch the user's.
    public static string FilePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Odyle", "handover.json");
    public static void Save(Handover handover)
    {
        try { AtomicFile.WriteText(FilePath, JsonSerializer.Serialize(handover)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Log.Error("The live character could not be handed to the restart", error); }
    }
    // Read once: the file is removed whatever it holds, and only a fresh hand-over counts.
    public static Handover? Take(DateTimeOffset now)
    {
        Handover? handover = null;
        try { if (File.Exists(FilePath)) handover = JsonSerializer.Deserialize<Handover>(File.ReadAllText(FilePath)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { Log.Error("The hand-over from the restart could not be read", error); }
        try { if (File.Exists(FilePath)) File.Delete(FilePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Log.Error("The hand-over from the restart could not be removed", error); }
        return handover is not null && now - handover.SavedAt is var age && age >= TimeSpan.Zero && age <= Lifetime ? handover : null;
    }
}
