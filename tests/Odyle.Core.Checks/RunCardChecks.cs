using Odyle.Core;

// The next run on the card (RunCard.cs, #131): which one shows and whether you can answer it, what became of the one
// before, and its cubes. The texts and the order of the runs themselves are RunChip's (PartyChecks, RunCostChecks).
static class RunCardChecks
{
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-15T12:00:00Z");
    static string At(double minutes) => now.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static PlannedRun Run(string id, double minutes, string[] attendees, params string[] waiting) => new(id, "Fire Temple", At(minutes), "", "k", attendees, waiting);
    static RoomSnapshot Room(PlannedRun[] runs, string role = "reporter") => new(new Room("r1", "Evening", 40, role, true), [], At(0), runs);
    static CardFacts Facts(params RoomSnapshot[] snapshots) => new(now) { Connected = true, AccountId = "u", Snapshots = snapshots };
    public static void Run()
    {
        Shows(); Notices(); Accounts(); Cubes();
        Console.WriteLine("The next run on the card, its answers and notices, a disconnect and another account, and its cubes passed.");
    }
    static void Shows()
    {
        Check(RunCard.Show(ShownRun.None, now) is { Any: false, Countdown: "—", Line: "", Notice: "", CanAnswer: false, Joined: false }, "no run: nothing but a dash");
        RunView Of(RoomSnapshot room, double later = 0) { var card = Facts(room) with { Now = now.AddMinutes(later) }; return RunCard.Show(RunCard.Follow(ShownRun.None, card), card.ServerNow); }
        Check(Of(Room([Run("a", 50, ["k"])])) is { Any: true, Countdown: "50:00", Line: "Fire Temple · in 50m · Evening", CanAnswer: true, Joined: false, Answer: "Join", AnswerHint: "Go to this run" }, "one you have not joined");
        Check(Of(Room([Run("a", 50, ["k", "u"])])) is { CanAnswer: true, Joined: true, Answer: "Going ✓", AnswerHint: "You are going · click to leave this run" }, "one you go to");
        Check(Of(Room([Run("a", 50, ["k", "u"], "u")])) is { CanAnswer: true, Joined: true, Answer: "Waitlisted", AnswerHint: "The run is full and you are waiting for a place · click to leave the waitlist" }, "one you wait for a place on");
        Check(Of(Room([Run("a", 50, ["k", "u"])], "viewer")) is { Any: true, CanAnswer: false }, "a viewer sees the run and answers nothing");
        Check(Of(Room([Run("a", 130, ["k"])])).Countdown == "2:10:00", Of(Room([Run("a", 130, ["k"])]), 129.5).Countdown == "0:30", "the countdown to the second");
        Check(Of(Room([Run("a", 10, ["k"])]), 10).Countdown == "now", Of(Room([Run("a", 10, ["k"])]), 24) is { Any: true, Countdown: "now" }, !Of(Room([Run("a", 10, ["k"])]), 25).Any, "from its start on it is now, for 15 minutes");
        // The server's clock counts, however wrong this PC's is.
        var ahead = Facts(Room([Run("a", 50, ["k"])])) with { Now = now.AddHours(-3), ServerOffset = TimeSpan.FromHours(3) };
        Check(RunCard.Show(RunCard.Follow(ShownRun.None, ahead), ahead.ServerNow).Countdown == "50:00", "a PC three hours behind");
        try
        {
            Localizer.Use("cs");
            Check(Of(Room([Run("a", 50, ["k", "u"], "u")])) is { Answer: "Čekám", Line: "Fire Temple · za 50 min · Evening" }, "in Czech");
        }
        finally { Localizer.Use("en"); }
    }
    static void Notices()
    {
        var held = RunCard.Follow(ShownRun.None, Facts(Room([Run("a", 50, ["k", "u"])])));
        static string Notice(ShownRun run, DateTimeOffset? at = null) => RunCard.Show(run, at ?? now).Notice;
        Check(held is { Next.Run.Id: "a", Notices: [] }, RunCard.Follow(held, Facts(Room([Run("a", 50, ["k", "u"])]))) is { Next.Run.Id: "a", Notices: [] }, "the run held, and again");
        var cancelled = RunCard.Follow(held, Facts(Room([])));
        Check(cancelled is { Next: null, Notices: [{ RunId: "a" } told] } && told.Text.EndsWith(" was cancelled", StringComparison.Ordinal) && told.Until == now.AddMinutes(30), "a cancelled one says so");
        Check(RunCard.Show(cancelled, now) is { Any: true, Line: "", CanAnswer: false } shown && shown.Notice == cancelled.Notices[0].Text, "the notice shows without a run");
        // It is said for 30 minutes, whatever is rendered meanwhile, and beside the next run.
        var beside = RunCard.Follow(cancelled, Facts(Room([Run("b", 70, ["k"])])) with { Now = now.AddMinutes(20) });
        Check(beside.Next?.Run.Id == "b" && beside.Notices.SequenceEqual(cancelled.Notices), "the next run takes the place, and the notice stays as long as before");
        Check(RunCard.Show(beside, now.AddMinutes(30).AddSeconds(-1)).Notice.Length > 0, RunCard.Show(beside, now.AddMinutes(30)) is { Notice: "", Any: true }, !RunCard.Show(cancelled, now.AddMinutes(30)).Any, "half an hour, then only the run is left, or nothing");
        var moved = RunCard.Follow(held, Facts(Room([Run("a", 80, ["k", "u"])])));
        Check(moved.Next?.StartsAt == now.AddMinutes(80) && Notice(moved).StartsWith("Fire Temple moved to ", StringComparison.Ordinal), "a moved one shows its new time and says so");
        Check(RunCard.Follow(RunCard.Follow(ShownRun.None, Facts(Room([Run("a", 50, ["k"])]))), Facts(Room([]))) == ShownRun.None, "one you had not joined goes without a word");
    }
    static void Accounts()
    {
        var evening = Room([Run("a", 50, ["k", "u"])]); var held = RunCard.Follow(ShownRun.None, Facts(evening));
        // The connection is gone before the snapshots are: no run, and no news of a cancellation.
        Check(RunCard.Follow(held, Facts(evening) with { Connected = false }) == ShownRun.None, RunCard.Follow(held, new CardFacts(now)) == ShownRun.None, "a disconnect shows no run and cancels nothing");
        // Another account starts from nothing (the window forgets the run with the account): the first one's cancelled run is not its news.
        var cancelled = Room([]); var other = Facts(cancelled) with { AccountId = "v" };
        Check(RunCard.Follow(held, other).Notices.Length > 0 && RunCard.Follow(ShownRun.None, other) == ShownRun.None, "a forgotten run says nothing to the next account");
        // The same room seen by both: the run is the second account's own answer.
        Check(RunCard.Show(RunCard.Follow(ShownRun.None, Facts(evening) with { AccountId = "v" }), now) is { Answer: "Join", Joined: false, Notice: "" }, "the next account has not joined what the first one had");
        Check(RunCard.Follow(ShownRun.None, Facts(evening) with { AccountId = "" }) == ShownRun.None, "before the account is known there is no run");
    }
    static void Cubes()
    {
        var hero = new Character("c1", "u", "Ayla", "Lumiel", "GLOBAL_EU", 160, true, true, At(-1), At(0), "packet", Shared: true);
        RoomSnapshot Of(int cost, string role = "reporter", bool shared = true) => Room([Run("a", 50, ["u"])], role) with { Members = [new RoomMember("m", "u", role, "You", [hero with { Shared = shared }])], Catalog = [new("Fire Temple", cost)] };
        RunCubes? Counted(CardFacts card) => RunCard.Cubes(RunCard.Follow(ShownRun.None, card).Next, card);
        Check(Counted(Facts(Of(80))) is { Cost: 80, Now: 2, Character.Id: "c1" }, Counted(Facts(Of(40))) is null, Counted(Facts(Of(0))) is null, "a dungeon's own cost counts, the card's own needs no second count");
        Check(Counted(Facts(Of(80) with { Catalog = [new("Ice Cave", 80)] })) is null, Counted(Facts(Of(80) with { Catalog = null })) is null, Counted(Facts(Of(80)) with { PerCube = 80 }) is null, "a dungeon the catalog does not list, no catalog, and a server whose own cost is the same");
        Check(Counted(Facts(Of(80, shared: false)) with { Characters = [hero] }) is { Cost: 80, Character: null } nobody && RunChip.CubesLine(nobody, "c1") == "80 Odyle per cube", "a character the run's room does not see is not counted, only the cost is named");
        Check(Counted(Facts(Of(80, "viewer"))) is null, RunCard.Cubes(null, Facts(Of(80))) is null, "a viewer brings nobody, and no run has none");
        Check(RunCard.Cubes(RunCard.Follow(ShownRun.None, Facts(Of(80))).Next, Facts()) is null, "nor a run whose room is gone");
        var card = Facts() with { Characters = [hero] };
        Check(RunCard.CubeWord(160, false, card) == "cubes", RunCard.CubeWord(40, false, card) == "cube", RunCard.CubeWord(160, true, card) == "cubes at 40 each", RunCard.CubeWord(40, true, card) == "cube at 40", "the word beside the card's cubes names their cost beside a run's");
        Check(RunCard.CubeWord(null, true, card) == "cubes", RunCard.CubeWord(null, false, new(now) { Offline = true }) == "cubes", RunCard.CubeWord(null, false, new(now)) == "", "without a value it stands alone, and without a pairing not at all");
    }
}
