namespace Odyle.Core;

// What the reader last read of the character being played, which the server may not have yet.
public sealed record LiveReading(string CharacterId, int Total, int? Natural, int? Items, DateTimeOffset At);
// What the window knows at one moment, handed to the classes that decide what the card shows (#131). The window makes
// one from its own fields for each render and nobody keeps it, so there is one copy of everything named here.
// Now is this PC's clock (ages, the Odyle clock); ServerNow is the server's, which presence, runs and resets go by.
public sealed record CardFacts(DateTimeOffset Now, TimeSpan ServerOffset = default)
{
    public DateTimeOffset ServerNow => Now + ServerOffset;
    // Connected: the account's requests go out. Offline: paired, but the server has not confirmed the pairing yet.
    public bool Connected { get; init; }
    public bool Offline { get; init; }
    public bool Paired => Connected || Offline;
    public string AccountId { get; init; } = "";
    // The account's characters, and the one on the card.
    public Character[] Characters { get; init; } = [];
    public Character? Character { get; init; }
    public LiveReading? Live { get; init; }
    public Room[] Rooms { get; init; } = [];
    public RoomSnapshot[] Snapshots { get; init; } = [];
    // The server's Odyle per cube, the Odyle clock's rules and the game's maps as its superusers named them.
    public int PerCube { get; init; } = 40;
    public ClockRules? Rules { get; init; }
    public GameMap[] Maps { get; init; } = [];
}
