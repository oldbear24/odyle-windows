namespace Odyle.Core;

// A cap alert of the backend's odyle-cap-alerts job, on the account's topic: one of the
// account's characters will have a full natural pool soon (At) or has one (State "full"), as
// the Odyle clock projects it. Settled is false while the cap may be a larger one. The app
// shows it in the tray when the account's notification settings want cap alerts there. With MembershipUntil (from
// dashboard 3.15.0) the membership ends before the pool is full, and Cap and At count with the smaller cap after it.
// Everyone going to a run can claim a cube (odyle-dashboard#48): the server tells each attendee
// once per start time as partyReady news.
public sealed record PartyReady(string RunId, string RoomId, string Room, string Dungeon, string StartsAt, int Of)
{
    public (string Title, string Text) Notice() => (Localizer.T("{0}: the party is ready", Dungeon), Localizer.T("All {0} going can claim a cube · {1}", Of, Room));
}
// A run planned from the wishlist invites those who wanted its dungeon (odyle-dashboard#45). Now
// marks a call to a run that starts in a few minutes (Run now, odyle-dashboard 0.41.0): it says
// so, with the start time alone.
public sealed record RunInvite(string RunId, string RoomId, string Room, string Dungeon, string StartsAt, string By, bool Now = false)
{
    public (string Title, string Text) Notice(DateTimeOffset now)
    {
        var at = Readiness.Parse(StartsAt)?.ToLocalTime();
        if (Now) return (Localizer.T("{0} calls the party to {1}", By, Dungeon), at is { } soon ? Localizer.T("{0} · starts {1}", Room, soon.ToString("HH:mm", Localizer.Culture)) : Room);
        return (Localizer.T("{0} invites you to {1}", By, Dungeon), at is { } later ? Localizer.T("{0} · {1}", Room, Times.When(later, now)) : Room);
    }
}
public sealed record CapAlert(string CharacterId, string CharacterName, string State, int Base, int Cap, bool Settled, int Tick, string? At = null, string? MembershipUntil = null)
{
    public (string Title, string Text) Notice()
    {
        if (State == "soon")
        {
            var when = Readiness.Parse(At) is { } at ? at.ToLocalTime().ToString("ddd HH:mm", Localizer.Culture) : "";
            if (MembershipUntil is { Length: > 0 }) return (Localizer.T("{0} caps soon", CharacterName), Localizer.T("Its natural pool is full ≈ {0}: by then your membership ends and the cap is {1:N0}. Each tick of {2} after that is lost.", when, Cap, Tick));
            return (Localizer.T("{0} caps soon", CharacterName), Settled ? Localizer.T("Its natural pool is full ≈ {0}; each tick of {1} after that is lost.", when, Tick) : Localizer.T("Its natural pool reaches {0:N0} ≈ {1}, full if that is its cap.", Cap, when));
        }
        return (Localizer.T("{0} is losing Odyle", CharacterName), Settled ? Localizer.T("Its natural pool is full: each tick of {0} is lost until you spend some.", Tick) : Localizer.T("Its natural pool is at {0:N0}: if that is its cap, each tick of {1} is lost.", Cap, Tick));
    }
}
