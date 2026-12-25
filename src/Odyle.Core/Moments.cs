using System.Diagnostics;

namespace Odyle.Core;

// When the game said something, for what came before what and how long ago: the time since this PC started, which only
// goes forward. The wall clock (DateTimeOffset) is for times that are shown or sent: Windows corrects it, also back,
// and then a later message would seem the older one.
public static class Moments
{
    public static TimeSpan Now => Source();
    // The checks let time pass.
    public static Func<TimeSpan> Source { get; set; } = SinceStart;
    public static TimeSpan SinceStart() => Stopwatch.GetElapsedTime(0);

    // The game sends a snapshot and its world load before it names their character, and a name never takes what came after
    // it: that is the next character's. Except up to this long after, when no other name or switch the game said is
    // waiting: then it is the same login's, sent the other way round. Over 681 snapshots of December 2026 none came
    // less than 5.6 seconds after a name.
    public static readonly TimeSpan NameLead = TimeSpan.FromSeconds(3);
    // Whether a name the game said then covers what came then; others: another name or switch waits to be handled.
    public static bool Names(TimeSpan said, TimeSpan came, bool others) => came <= said || !others && came - said <= NameLead;
}
