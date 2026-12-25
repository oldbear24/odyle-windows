using System;
using System.Windows.Threading;
using Odyle.Core;

namespace Odyle.Reader;
// Which character owns the reading the reader decoded last (W#90: moved out of MainWindow, which renders
// it and sends it). The character always comes from the game; the user cannot pick one.
//
// Latest: the reading decoded last, shown on the card at once; LatestAt when it came, ChangedAt since when it is that value.
// GameKey: identity the game last named (UnknownOwner after a switch it has not named yet), GameName its
// name and GameId its id in the game, 0 when unknown. DetectedKey: that identity once saved to the
// account. OwnerKey: identity that owns Latest, "" while undecided.
// NameDue: a snapshot came and the game has not named the character since. The game sends one whenever
// it loads a character into the world (login, switch, teleport, channel change) and names the character
// only after the loading screen, 2 to 11 seconds later (once 58). NamedHasReading: the named character's Odyle was
// read this run. IdentityDue: a game connection resynced, and the lost bytes may have held a character
// switch; the next reading waits, like a snapshot, for the game to name its character. OdyleMissingDue: a
// snapshot without Odyle waits, like any snapshot, for the game to name its character; OdyleMissingKey is
// then that character, until its Odyle is read.
// TwoClients: two game clients run on this PC, so their characters' messages would mix and one
// character's Odyle could be saved under the other; nothing is read or named until one closes.
// ConnectionRead: the game gave an Odyle reading or a full snapshot without Odyle (a character under level 22)
// since it last came up; a reader that listens for long without either is what a game patch looks like. Only the game
// going away ends it (Reported): the capture says "Listening" once a second, which can come after the first snapshot,
// and a relog (a character switch now and then too) opens a new connection while the game stays. Readings of its last
// packets, after it was reported gone, do not start it again.
// ConnectionNamed: the game named its character (or a restart handed it over) since the game last came up; a name from
// before, handled late or tried again, does not count. The
// game closing keeps the reading on the card, but who plays next is not known until the game names them.
//
// The game goes on while a request of the app holds its operations lock, so a name can be handled long after the game
// said it (said, below), with the next character's snapshot already read. A name does not claim a snapshot that came after
// it (Moments.Names): HeldAt, ResyncedAt and OdyleMissingAt say when what waits for a name came. All these are Moments,
// never the wall clock, which Windows may set back; only LatestAt and ChangedAt, which are shown, are times of day.
// SaidAt: when the game said the last name or switch handled here; an older name tried again is out of date
// (Outdated). NamesWaiting: names and switches the game said that are not handled yet, the one being handled among them.
// LoadedAt: the last world load. Every one of 681 snapshots of December 2026 came with a world load within a second, and
// every world load was followed by a name: until then the game is on a loading screen (Loading), and the reading may be
// the next character's however long that takes.
// Unnamed: the game does not say who plays, or this build no longer understands it (a patch): a reading has waited for a
// name for two minutes since the first world load after the last one, or since it lost its owner when that was later. Later loads do not restart that; a name
// ends it (heardAt, also one not handled yet), and so does the game closing. A switch to a character it cannot name does not.
//
// NamedSinceLogin: how often the game named a character since it last came up, while the reader saw that login from its start:
// 0 once a connection was joined midstream or lost packets, or the PC slept, since the login's snapshot may have passed then.
// SnapshotUnread: a snapshot came since in which no Odyle was found. Both tell a game patch from a quiet game (ReaderWatch).
//
// The publish delay (the window's timer) runs while a reading waits for its owner; when it runs out the
// window calls AttributePending.
internal sealed class ReaderAttribution
{
    internal const string UnknownOwner = "?";
    private readonly DispatcherTimer delay;
    private readonly Action? reset;
    // reset runs whenever the attribution starts over (the window resets what follows the named character).
    internal ReaderAttribution(DispatcherTimer publishDelay, Action? reset = null) { delay = publishDelay; this.reset = reset; }
    internal PacketCandidate? Latest;
    internal DateTimeOffset LatestAt, ChangedAt;
    internal TimeSpan PendingSince, NamedAt, SaidAt, HeldAt, ResyncedAt, OdyleMissingAt, LoadedAt;
    internal TimeSpan LoadingSince { get; private set; }
    private TimeSpan heardAt;
    private TimeSpan latestAt, goneAt;
    internal int NamesWaiting;
    private bool gone;
    internal string GameKey = "", GameName = "", DetectedKey = "", OwnerKey = "", OdyleMissingKey = "";
    internal ulong GameId;
    internal bool NameDue, NamedHasReading, OdyleMissingDue, IdentityDue, TwoClients, ConnectionRead, ConnectionNamed;
    // The identity the game last named and the capture that read it.
    internal (PacketCapture Capture, GameIdentity Identity)? Named;

    internal static string KeyOf(GameIdentity identity) => identity.CharacterName + "|" + identity.ServerId;
    // The reading's owner is decided and saved to the account: it may be shown under that character's name.
    internal bool OwnerSaved => OwnerKey.Length > 0 && OwnerKey == DetectedKey;
    // The owner is also the character the game names now (what a restart may hand over).
    internal bool OwnerSettled => OwnerSaved && OwnerKey == GameKey;
    // The character playing now is known and saved to the account: what is told about it outside Odyle (the Discord
    // status) is never the previous one's (#121).
    internal bool Playing => ConnectionNamed && DetectedKey.Length > 0 && DetectedKey == GameKey;
    // The character is played here now and its Odyle was read on this game connection: Latest is what it has, however long ago
    // that changed. Between the game's name and that connection's first reading Latest is still from the one before.
    internal bool InPlay => Playing && ConnectionRead;
    // The character the game named is the one saved to the account (what its location, party and PvP wait for).
    internal bool NamedSaved => GameId != 0 && DetectedKey == GameKey;
    internal void Reset()
    {
        Named = null; GameKey = ""; GameName = ""; DetectedKey = ""; OwnerKey = ""; GameId = 0; NameDue = false; NamedHasReading = false; OdyleMissingDue = false; OdyleMissingKey = ""; IdentityDue = false; ConnectionNamed = false; ConnectionRead = false; gone = false; loginSeen = SnapshotUnread = false; names = 0; goneAt = SaidAt = LoadedAt = LoadingSince = heardAt = default;
        reset?.Invoke();
    }
    // What the capture says of the game's connection. The game closed: who plays next is not known until it names them.
    internal void Reported(CaptureStatus status, TimeSpan at)
    {
        if (status is CaptureStatus.Waiting or CaptureStatus.TwoClients) { ConnectionRead = SnapshotUnread = false; names = 0; loginSeen = status == CaptureStatus.Waiting; }
        if (status == CaptureStatus.Midstream) loginSeen = false;
        if (status == CaptureStatus.Waiting) { ConnectionNamed = false; goneAt = at; LoadingSince = default; }
        if (status is CaptureStatus.Waiting or CaptureStatus.Listening or CaptureStatus.Midstream) gone = status == CaptureStatus.Waiting;
    }
    // The game said another name or switch, or a second client appeared or closed, after this one was said.
    internal bool Outdated(TimeSpan said) => said < SaidAt;
    private bool Others => NamesWaiting > 1;
    // The game loads the world and has not named the character in it yet.
    internal bool Loading => LoadedAt > SaidAt;
    internal void Loaded(TimeSpan at)
    {
        LoadedAt = at;
        if (!gone && LoadingSince <= heardAt) LoadingSince = at;
    }
    // The game said a name at said; it is handled once the app's requests allow (NamesWaiting).
    internal void Heard(TimeSpan said) { NamesWaiting++; if (said <= heardAt) return; heardAt = said; if (!gone) names++; }
    private bool loginSeen;
    private int names;
    internal int NamedSinceLogin => loginSeen ? names : 0;
    internal bool SnapshotUnread;
    // The PC slept: the character may have been played elsewhere, and what the game said meanwhile is not known.
    internal void Slept() => ConnectionRead = loginSeen = false;
    internal static readonly TimeSpan UnnamedAfter = TimeSpan.FromMinutes(2);
    internal bool Unnamed(TimeSpan now) => Latest is not null && OwnerKey.Length == 0 && Overdue(now);
    // The same without a reading, or with one from before the game last came up: nothing is read for anybody.
    internal bool NameMissing(TimeSpan now) => (OwnerKey.Length == 0 || !ConnectionNamed) && Overdue(now);
    private bool Overdue(TimeSpan now) => LoadingSince > heardAt && now - LoadingSince > UnnamedAfter;
    // Latest belongs to the character the game named: its updates follow it from now on.
    internal void Attribute(string key) { OwnerKey = key; NamedHasReading = true; if (OdyleMissingKey == key) OdyleMissingKey = ""; }
    // A decoded reading. False for the same frame arriving again on a second capture interface within milliseconds
    // once its owner is known: only its time moves on.
    internal bool Candidate(PacketCandidate observation, DateTimeOffset now, TimeSpan at)
    {
        ConnectionRead = !gone;
        var duplicate = Latest is not null && Latest.Total == observation.Total && at - latestAt < TimeSpan.FromSeconds(2);
        if (Latest?.Total != observation.Total) ChangedAt = now;
        LatestAt = now; latestAt = at;
        if (duplicate && OwnerKey.Length > 0) return false;
        Latest = observation;
        // A snapshot is sent at login, at a character switch and at every teleport or channel change, and the game
        // names its character only after the loading screen. Hold every snapshot until the game names its owner so
        // it can never be saved to the previous character. Updates keep the owner of their snapshot; one read
        // without any snapshot waits for an owner the same way. After a resync the lost bytes may have held a
        // switch, so the next reading waits the same way.
        if ((observation.Source == CandidateSource.Snapshot || IdentityDue) && !duplicate)
        {
            // An earlier world load the game left unnamed did not matter while the reading had its owner: the two minutes of
            // a reading that waits (Unnamed) count from here.
            if (OwnerKey.Length > 0 && LoadingSince > heardAt) LoadingSince = at;
            IdentityDue = false; OwnerKey = ""; NameDue = true; OdyleMissingDue = false; PendingSince = HeldAt = at; delay.Stop(); delay.Start();
        }
        else if (OwnerKey.Length == 0 && !delay.IsEnabled) { PendingSince = at; delay.Start(); }
        return true;
    }
    // A complete snapshot without an Odyle record: the character the game loads has no Odyle yet. The game sends a
    // login's identity and snapshot either way round: true when it named a character a moment ago, which is then
    // the snapshot's (OdyleMissingKey). Any other snapshot waits for the game to name its character; a reading
    // still waiting for a name belonged to the character the game left.
    internal bool SnapshotWithoutOdyle(TimeSpan now)
    {
        ConnectionRead = !gone;
        if (Latest is null && GameKey.Length > 0 && GameKey != UnknownOwner && now - NamedAt < TimeSpan.FromSeconds(10)) { OdyleMissingDue = false; OdyleMissingKey = GameKey; return true; }
        OdyleMissingDue = true; OdyleMissingAt = now;
        if (Latest is not null && OwnerKey.Length == 0) { Latest = null; delay.Stop(); }
        return false;
    }
    // A game connection resynced: the bytes it lost may have held a switch to another character (its snapshot and
    // identity), so the next reading waits for the game to name its character, and an unnamed snapshot no longer
    // goes to the named one after 30 seconds. The reading on the card stays where it is.
    internal void Resync(TimeSpan now) { IdentityDue = true; ResyncedAt = now; NamedHasReading = loginSeen = false; }
    // A second game client appeared: false when two already ran.
    internal bool TwoClientsStarted(TimeSpan now)
    {
        if (TwoClients) return false;
        TwoClients = true; Latest = null; delay.Stop(); Reset(); SaidAt = now;
        return true;
    }
    // One of two game clients closed: start over like a new connection; the next identity names the character, and one
    // said before is out of date (either client's).
    internal bool OneClientLeft(TimeSpan now)
    {
        if (!TwoClients) return false;
        TwoClients = false; Latest = null; delay.Stop(); Reset(); SaidAt = now;
        return true;
    }
    // A new game connection: a reading the game never attributed belonged to the connection before.
    internal bool DropUnowned()
    {
        if (OwnerKey.Length > 0 || Latest is not { Source: CandidateSource.Update }) return false;
        Latest = null; delay.Stop();
        return true;
    }
    // The publish delay ran out with a reading that has no owner. Without any named character the reading keeps
    // waiting for the identity message.
    internal void AttributePending(TimeSpan now)
    {
        if (Latest is null || OwnerKey.Length > 0 || GameKey.Length == 0 || GameKey == UnknownOwner) return;
        if (NameDue)
        {
            // After a snapshot the identity the game sends next names the owner, however long the loading screen
            // takes: the character named before it may be the one just left. Only a snapshot that came without a world load
            // (none has been seen) and is still unnamed after 30 seconds goes to the named character if that character's Odyle was already read
            // this run. A name or switch still waiting to be handled may be the reading's own.
            if (Loading) return;
            var waiting = NamesWaiting > 0 || now - PendingSince < TimeSpan.FromSeconds(30);
            if (waiting) delay.Start();
            if (waiting || !NamedHasReading) return;
            NameDue = false;
        }
        Attribute(GameKey);
    }
    // The game switched characters on this connection: until it names the new one, no reading may be attributed to
    // either character. False when the game named that character already (two capture interfaces can see the same
    // connection, and each reports the switch).
    internal bool Switched(ulong character, TimeSpan said)
    {
        if (character == GameId) return false;
        SaidAt = said;
        GameKey = UnknownOwner; GameName = ""; DetectedKey = ""; GameId = 0; NamedHasReading = false; OdyleMissingKey = ""; Named = null;
        if (OwnerKey.Length > 0) { Latest = null; OwnerKey = ""; }
        return true;
    }
    // The game named its character. True when it plays a different character than the one named before: a
    // reading the previous one owns must not move over to it.
    internal bool Name(string key, string name)
    {
        if (key == GameKey) return false;
        GameKey = key; GameName = name; DetectedKey = ""; NamedHasReading = false; OdyleMissingKey = "";
        if (OwnerKey.Length > 0) { Latest = null; OwnerKey = ""; }
        return true;
    }
    // Notes the identity the game named at said. True when a snapshot without Odyle that waited for the name belongs to
    // this character (unless its Odyle was read already: the reading is kept).
    internal bool NoteIdentity(PacketCapture capture, GameIdentity identity, string key, TimeSpan said)
    {
        GameId = identity.Id; NamedAt = SaidAt = said; Named = (capture, identity);
        if (!gone && said > goneAt) ConnectionNamed = true;
        if (HeldAt <= said) NameDue = false;
        if (ResyncedAt <= said) IdentityDue = false;
        if (!OdyleMissingDue || !Moments.Names(said, OdyleMissingAt, Others)) return false;
        OdyleMissingDue = false;
        if (Latest is not null) return false;
        OdyleMissingKey = key;
        return true;
    }
    // A reading still waiting for its owner belongs to the character named at said, unless its snapshot came after the
    // name (Moments.Names): then it waits for the next name like any other. A change without a snapshot is the named character's.
    internal void Claim(string key, TimeSpan said)
    {
        if (Latest is null || OwnerKey.Length > 0) return;
        if (NameDue && !Moments.Names(said, HeldAt, Others)) { if (!delay.IsEnabled) delay.Start(); return; }
        NameDue = false; Attribute(key); delay.Stop();
    }
    // The first start after an update or language restart takes over the character the previous build was reading.
    // False when the game loaded a character since the restart: a snapshot read meanwhile came with a world load and
    // waits for the game to name its character like any other. A live update read meanwhile is newer than the
    // handed-over value and keeps its place.
    internal bool TakeOver(Handover handed, DateTimeOffset now)
    {
        if (NameDue || IdentityDue || GameKey.Length > 0) return false;
        GameKey = DetectedKey = handed.CharacterKey; GameName = handed.CharacterName; ConnectionNamed = ConnectionRead = true;
        Attribute(handed.CharacterKey);
        if (Latest is null) { Latest = new PacketCandidate(handed.Total, handed.ParserVersion, handed.Source) { Base = handed.Base, Bonus = handed.Bonus }; LatestAt = ChangedAt = now; }
        return true;
    }
}
