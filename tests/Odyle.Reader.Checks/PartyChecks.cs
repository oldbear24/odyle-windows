using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Odyle.Core;
using Odyle.Reader;

// The party: the list of the account's rooms, the server's announcement and news, planned runs and their
// reminders, the account's notification settings, the run chip and the places of location sharing.
static partial class ReaderChecks
{
    // The tray reminders on their own (TrayReminders), without a window: open tasks an hour before the daily reset are
    // told once, also across restarts (preferences.json), and quiet hours mark them without a notification.
    static void ResetRemindersScenario()
    {
        var saved = new Preferences(); var told = new List<(string Title, string Text)>();
        var reminders = new TrayReminders(() => saved, next => saved = next, (title, text) => told.Add((title, text)));
        // The weekly reset falls three days after the next daily one, so neither that daily reset nor the one a day
        // later (in quiet hours below) comes an hour before a weekly reset too: on the day before the default
        // Wednesday reset the weekly task was reminded as well, and the check failed for a day each week.
        var due = Checklist.NextReset("daily", DateTimeOffset.UtcNow, new TaskResets());
        var resets = new TaskResets(WeeklyResetDay: Checklist.Days[(int)due.AddDays(3).DayOfWeek]); var now = Checklist.NextReset("daily", DateTimeOffset.UtcNow, resets).AddHours(-1);
        UserTask[] tasks = [new("t1", "u", "Daily dungeon", "daily"), new("t2", "u", "Weekly raid", "weekly")];
        string scope = ResetReminders.Scope("https://odyle.example", "a"), other = ResetReminders.Scope("https://odyle.example", "b"), elsewhere = ResetReminders.Scope("https://other.example", "a");
        reminders.Resets(tasks, resets, now, scope);
        Check(told is [{ Title: var title, Text: "Still open: Daily dungeon" }] && title.StartsWith("Daily reset in ", StringComparison.Ordinal) && title.EndsWith(" · 1 task open", StringComparison.Ordinal) && saved.RemindedResets is [_], "an open daily task is told an hour before the reset: " + string.Join(" | ", told));
        reminders.Resets(tasks, resets, now.AddMinutes(10), scope);
        Check(told.Count == 1, "and only once");
        // Another account paired on this PC before the same reset, and the same account id on another server, are told too (#123).
        reminders.Resets(tasks, resets, now.AddMinutes(11), other); reminders.Resets(tasks, resets, now.AddMinutes(12), elsewhere);
        Check(told.Count == 3, "each account and server is told: " + told.Count);
        // Back on the first one, also after a restart: its reminder is still known.
        reminders = new TrayReminders(() => saved, next => saved = next, (title, text) => told.Add((title, text)));
        reminders.Resets(tasks, resets, now.AddMinutes(13), scope); reminders.Resets(tasks, resets, now.AddMinutes(14), other);
        Check(told.Count == 3 && saved.RemindedResets is [_, _, _] && !string.Join(" ", saved.RemindedResets).Contains("example"), "A, B, then A again is not told twice, and the file names no server");
        // Written by 1.5.2, without whose it was: it stays the paired account's and never another's.
        var legacy = saved.RemindedResets![0]; legacy = legacy[..legacy.LastIndexOf('|')];
        saved = saved with { RemindedResets = [legacy] };
        reminders.Resets(tasks, resets, now.AddMinutes(15), scope);
        Check(told.Count == 3 && saved.RemindedResets is [var adopted] && adopted == legacy + "|" + scope, "the update to scoped reminders repeats none");
        reminders.Resets(tasks, resets, now.AddMinutes(16), other);
        Check(told.Count == 4, "and an account paired after it is still told");
        saved = saved with { RemindedResets = [legacy + "|" + scope] }; told.RemoveRange(1, told.Count - 1);
        var tomorrow = now.AddDays(1); var hhmm = (DateTimeOffset at) => at.UtcDateTime.ToString("HH:mm");
        reminders.Settings = NotificationSettings.Default with { Quiet = new(hhmm(tomorrow.AddMinutes(-30)), hhmm(tomorrow.AddMinutes(30)), "UTC") };
        reminders.Resets(tasks, resets, tomorrow, scope);
        Check(told.Count == 1 && saved.RemindedResets is [_, _], "in quiet hours the next reset is marked without a notification");
    }
    static void PartyListScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MaxValue);
        // The party list shows other members' live and stale characters, never your own or offline ones.
        Field("accountId").SetValue(window, "u"); Field("rooms").SetValue(window, new[] { new Room("r1", "Evening", 40, "owner", true) });
        Field("snapshots").SetValue(window, new[] { PartySnapshot() }); Call(window, "RenderParty");
        var party = (PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource;
        Check(Control<StackPanel>(window, "PartyPanel").Visibility == Visibility.Visible && party.Length == 1 && party[0].Name == "Evening", "a connected account sees the party of its rooms");
        Check(party[0].Mates.Select(m => m.Name).SequenceEqual(new[] { "Lumina", "KaelenAlt" }), "only others' online characters are listed, live first");
        Check(party[0].Mates[0].Value == "180" && party[0].Mates[0].Cubes == "4 cubes" && party[0].Mates[1].Cubes == "5 cubes" && System.Text.RegularExpressions.Regex.IsMatch(party[0].Mates[1].Detail, @"^stale · seen \d+s ago · Kaelen · Lumiel$"), "each mate shows Odyle and cubes, and a stale one says when it was last seen: " + party[0].Mates[1].Detail);
        Check(party[0].Mates[0] is { Detail: "Chanter · Lv 45 · Lumiel · EU", Hint: "Chanter · Lv 45 · Lumina · live from the game" } , "a mate PLAYNC listed leads with its class and level: " + party[0].Mates[0].Detail);
        Check(party[0].Shown.SequenceEqual(party[0].Mates), "outside a band the list shows the cards alone");
        // A render that shows the same rows keeps the list's items, so a tooltip open on one stays open (#84).
        Call(window, "RenderParty");
        Check(ReferenceEquals(party, Control<ItemsControl>(window, "PartyList").ItemsSource), "rendering the same party again keeps its rows");
        // The players the game put together (GameBands): your party framed inside your force's frame first,
        // with the force's other player, then another party's frame, each labelled with its players.
        Field("snapshots").SetValue(window, new[] { PartySnapshot(inGame: true) }); Call(window, "RenderParty");
        var together = ((PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource)[0];
        Check(together.Mates.Select(m => m.Name).SequenceEqual(["Lumina", "Rin", "Tor", "Vex", "KaelenAlt"]) && together.Mates[0].Hint.EndsWith("live from the game\nIn your party in game\nIn your force in game", StringComparison.Ordinal) && together.Mates[2].Hint.EndsWith("game\nIn one party in game", StringComparison.Ordinal),
            "the party list puts the players of one party or force together, yours first, and the tooltips say so: " + string.Join(", ", together.Mates.Select(m => m.Name)));
        Check(together.Mates[0].Tag == "party" && together.Mates[1].Tag == "" && together.Mates[2].Tag == "", "your party's players are tagged; your force's others are not, its frame says it: " + string.Join(", ", together.Mates.Select(m => m.Name + "=" + m.Tag)));
        Check(together.Shown is [MateBand { Label: "In your force in game", Count: "3 players", Items: [MateBand { Label: "In your party in game", Count: "2 players", Items: [PartyMate { Name: "Lumina" }] }, PartyMate { Name: "Rin" }] },
            MateBand { Label: "In one party in game", Count: "2 players", Items: [PartyMate { Name: "Tor" }, PartyMate { Name: "Vex" }] }, PartyMate { Name: "KaelenAlt" }],
            "a party's frame sits in its force's, each labelled with how many players it holds, you included");
        Field("capture").SetValue(window, null); window.Link.Api = null; Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MinValue);
        Field("characters").SetValue(window, Array.Empty<Character>()); Field("currentCharacterId").SetValue(window, ""); window.Attribution.Latest = null;
        Field("accountId").SetValue(window, ""); Field("rooms").SetValue(window, Array.Empty<Room>()); Field("snapshots").SetValue(window, Array.Empty<RoomSnapshot>()); Call(window, "RenderParty");
        Check(Control<StackPanel>(window, "PartyPanel").Visibility == Visibility.Collapsed, "no party list without a connection");
    }
    static async Task AnnouncementsScenario(MainWindow window)
    {
        // The server's announcement sits above the reading card until it is hidden; a new text shows again.
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Collapsed, "no announcement is shown before the server sends one");
        Call(window, "ShowAnnouncement", new Announcement("Maintenance at 10:00 UTC", "warning"));
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Visible && Control<TextBlock>(window, "AnnouncementText").Text == "Maintenance at 10:00 UTC", "the server's announcement is shown on the card");
        Call(window, "HideAnnouncement_Click", window, new RoutedEventArgs());
        Call(window, "ShowAnnouncement", new Announcement("Maintenance at 10:00 UTC", "warning"));
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Collapsed, "a hidden announcement stays hidden while its text is the same");
        Call(window, "ShowAnnouncement", new Announcement("Please update to the newest Odyle today."));
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Visible && Control<TextBlock>(window, "AnnouncementText").Text == "Please update to the newest Odyle today.", "a new announcement shows again");
        Call(window, "ShowAnnouncement", new object[] { null! });
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Collapsed, "a removed announcement disappears");
        Check(Field("hiddenAnnouncement").GetValue(window) is "Maintenance at 10:00 UTC" && PreferencesStore.Load().HiddenAnnouncement == "Maintenance at 10:00 UTC", "hiding is remembered while the app runs, and after a restart");
        Field("hiddenAnnouncement").SetValue(window, "");
        // News on the account's topic: a changed announcement shows at once, a new warning also as a
        // notification; a release no newer than this build looks for nothing.
        Task News(string json) => (Task)Call(window, "OnNewsAsync", RealtimeTopics.Own + "u", RealtimeNews.Parse(System.Text.Json.JsonDocument.Parse(json).RootElement.Clone()))!;
        typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
        await News("""{"announcement":{"text":"Servers restart at 08:00 UTC","level":"warning"}}""");
        var notice = ((string Title, string Text)?)typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Visible && Control<TextBlock>(window, "AnnouncementText").Text == "Servers restart at 08:00 UTC" && notice?.Text == "Servers restart at 08:00 UTC", "an announcement the server pushes shows at once, a warning also as a notification");
        await News("""{"announcement":null}""");
        await News("""{"release":{"version":"0.0.0.1"}}""");
        Check(Control<Border>(window, "AnnouncementBar").Visibility == Visibility.Collapsed && !window.Updates.Checking, "a cleared announcement disappears at once; an older release starts no update check");
    }
    static void RunRemindersScenario(MainWindow window)
    {
        // Planned runs: one reminder 15 minutes before a run the account joined, once per start time.
        string RunAt(DateTimeOffset at) => at.ToString("yyyy-MM-dd HH:mm:ss.fffZ");
        var soon = DateTimeOffset.UtcNow.AddMinutes(10).AddSeconds(-20);
        RoomSnapshot Planned(string startsAt) => new(new Room("r1", "Evening", 40, "owner", true), [], DateTime.UtcNow.ToString("O"), [new PlannedRun("run1", "Fire Temple", startsAt, "Bring potions", "u", ["u", "l"]), new PlannedRun("run2", "Ice Cave", RunAt(soon), "", "l", ["l"])]);
        (string Title, string Text)? Notice() => ((string Title, string Text)?)typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
        void ClearNotice() => typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
        Field("accountId").SetValue(window, "u"); Field("snapshots").SetValue(window, new[] { Planned(RunAt(soon)) }); Call(window, "CheckReminders");
        Check(Notice() is { Title: "Fire Temple starts in 10 minutes", Text: var text } && text.StartsWith("Evening · starts at ", StringComparison.Ordinal) && text.EndsWith("\nBring potions", StringComparison.Ordinal), "a joined run is announced with its dungeon, room, local time and note");
        ClearNotice(); Call(window, "CheckReminders");
        Check(Notice() is null && PreferencesStore.Load().RemindedRuns is [var reminded] && reminded.StartsWith("run1|", StringComparison.Ordinal), "a run is announced once, also across restarts, and runs others joined are not");
        Field("snapshots").SetValue(window, new[] { Planned(RunAt(soon.AddMinutes(3))) }); Call(window, "CheckReminders");
        Check(Notice() is { Title: "Fire Temple starts in 13 minutes" }, "a run moved to another time is announced again");
        // The account's notification settings (the dashboard's Account & data): no tray reminders, quiet hours.
        ClearNotice(); Field("snapshots").SetValue(window, new[] { Planned(RunAt(soon.AddMinutes(1))) });
        window.Reminders.Settings = NotificationSettings.Default with { Channels = new(Tray: false) }; Call(window, "CheckReminders");
        Check(Notice() is null, "reminders can be switched off for the tray on the dashboard");
        string Hhmm(DateTimeOffset at) => at.UtcDateTime.ToString("HH:mm");
        window.Reminders.Settings = NotificationSettings.Default with { Quiet = new(Hhmm(DateTimeOffset.UtcNow.AddMinutes(-30)), Hhmm(DateTimeOffset.UtcNow.AddMinutes(30)), "UTC") }; Call(window, "CheckReminders");
        Check(Notice() is null && PreferencesStore.Load().RemindedRuns!.Contains(Reminders.Key(new PlannedRun("run1", "Fire Temple", RunAt(soon.AddMinutes(1)), "", "u", []), 15)), "quiet hours show no reminder, and it does not come later");
        ClearNotice(); Field("snapshots").SetValue(window, new[] { Planned(RunAt(soon.AddMinutes(2))) }); window.Reminders.Settings = NotificationSettings.Default with { LeadMinutes = [5] }; Call(window, "CheckReminders");
        Check(Notice() is null, "a run beyond the account's reminder times waits");
    }
    static async Task NotificationSettingsScenario(MainWindow window)
    {
        var settings = Settings(window);
        (string Title, string Text)? Notice() => ((string Title, string Text)?)typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
        void ClearNotice() => typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
        // The settings move to the dashboard: Settings links there, and an old local "off" moves to the account once.
        Check(settings.FindName("RemindersToggle") is null && settings.FindName("NotificationsButton") is Button, "settings link to the dashboard's notification settings");
        var moving = new FakeServer(); window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, moving);
        Field("preferences").SetValue(window, PreferencesStore.Load() with { RemindRuns = false, RemindRunsMoved = false });
        await window.Reminders.FollowAsync(NotificationSettings.Default, window.Link.Api);
        Check(moving.LastNotifications.Contains("\"tray\":false") && window.Reminders.Settings is NotificationSettings { RunsInTray: false, Saved: true } && PreferencesStore.Load().RemindRunsMoved, "an old local switch-off moves to the account");
        moving.LastNotifications = ""; await window.Reminders.FollowAsync(NotificationSettings.Default, window.Link.Api);
        Check(moving.LastNotifications == "" && window.Reminders.Settings is NotificationSettings { RunsInTray: true }, "once: from then on the account's settings count");
        await window.Reminders.FollowAsync(null, window.Link.Api);
        Check(window.Reminders.Settings is NotificationSettings { RunsInTray: false }, "a backend without them keeps the local choice");
        // Cap alerts from the server show in the tray when the account wants them there.
        var capNews = RealtimeNews.Parse(System.Text.Json.JsonDocument.Parse("""{"capAlerts":[{"characterId":"c","characterName":"Lumina","state":"full","base":840,"cap":840,"settled":true,"tick":15}]}""").RootElement.Clone());
        ClearNotice(); window.Reminders.Settings = NotificationSettings.Default; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", capNews)!;
        Check(Notice() is null, "cap alerts stay off until the account turns them on");
        window.Reminders.Settings = NotificationSettings.Default with { Kinds = new(Cap: true) }; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", capNews)!;
        Check(Notice() is { Title: "Lumina is losing Odyle", Text: "Its natural pool is full: each tick of 15 is lost until you spend some." }, "a cap alert shows in the tray");
        // Warnings that the game's membership ends show in the tray unless the account turned them off.
        var membershipNews = RealtimeNews.Parse(System.Text.Json.JsonDocument.Parse("""{"membershipAlerts":[{"state":"ended","until":"2026-12-30T16:55:35.687Z"}]}""").RootElement.Clone());
        ClearNotice(); window.Reminders.Settings = NotificationSettings.Default with { Kinds = new(Membership: false) }; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", membershipNews)!;
        Check(Notice() is null, "membership warnings stay away when the account turned them off");
        window.Reminders.Settings = NotificationSettings.Default; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", membershipNews)!;
        Check(Notice() is { Title: "Your membership has ended" }, "a membership warning shows in the tray");
        // The alerts the player chose: whatever the account's other kinds say, while the tray is on for it.
        RealtimeNews Chosen(string json) => RealtimeNews.Parse(System.Text.Json.JsonDocument.Parse(json).RootElement.Clone());
        foreach (var (json, title) in new[]
        {
            ("""{"affordAlerts":[{"characterId":"c","characterName":"Lumina","value":50,"estimate":true,"dungeons":[{"name":"Fire Temple","cost":40}]}]}""", "Lumina has enough Odyle"),
            ("""{"shortAlerts":[{"runId":"r","roomId":"m","room":"Raid","dungeon":"Fire Temple","startsAt":"2026-12-26 19:00:00.000Z","characterId":"c","characterName":"Lumina","cost":40,"expected":15,"missing":25}]}""", "Lumina may be short for Fire Temple"),
            ("""{"entryAlerts":[{"server":"Siel","region":"GLOBAL_EU","resetAt":"2026-12-30T07:00:00.000Z","entries":[{"name":"daily","left":6}]}]}""", "Siel: unused entries, reset "),
        })
        {
            ClearNotice(); window.Reminders.Settings = NotificationSettings.Default with { Channels = new(Tray: false) }; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", Chosen(json))!;
            Check(Notice() is null, "none with the tray off: " + title);
            window.Reminders.Settings = NotificationSettings.Default with { Kinds = new(false, false, false, false, false) }; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", Chosen(json))!;
            Check(Notice() is { } told && told.Title.StartsWith(title, StringComparison.Ordinal), "shown in the tray: " + Notice());
            // Changed settings, news of something else and what a reconnect fetches again do not bring it back.
            ClearNotice(); await (Task)Call(window, "OnNewsAsync", "odyle.user.u", Chosen("""{"refresh":true,"notifications":{"channels":{"tray":true}}}"""))!; await Task.WhenAll((Task)Call(window, "RefreshPartyAsync", new object[] { null! })!, (Task)Call(window, "RefreshTasksAsync")!);
            Check(Notice() is null, "and not a second time: " + Notice());
        }
        // The sound is this PC's choice, on until turned off, and remembered.
        var sound = (CheckBox)settings.FindName("NotificationSoundToggle"); async Task<bool> Sounds() { ClearNotice(); window.Reminders.Settings = NotificationSettings.Default; await (Task)Call(window, "OnNewsAsync", "odyle.user.u", membershipNews)!; Check(Notice() is not null, "the notification itself shows"); return window.TrayIcon.LastSound; }
        void Choose(bool on) { sound.IsChecked = on; sound.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        Check(sound.IsChecked == true && await Sounds(), "notifications come with Windows' sound, as before the choice");
        Choose(false); Check(!await Sounds() && !PreferencesStore.Load().NotificationSound, "turned off they ask Windows for none, also after a restart");
        var again = NewWindow();
        try { Check(((CheckBox)Settings(again).FindName("NotificationSoundToggle")).IsChecked == false, "the next start shows the choice"); } finally { await Retire(again); }
        Choose(true); Check(await Sounds() && PreferencesStore.Load().NotificationSound, "and it can be turned on again");
        // Without a preferences file, with one from before the choice, and with one that cannot be read.
        foreach (var older in new[] { null, """{"StayOnTop":true,"Language":"cs"}""", "{" })
        {
            if (older is null) File.Delete(PreferencesStore.FilePath); else File.WriteAllText(PreferencesStore.FilePath, older);
            var kept = PreferencesStore.Load(); Check(kept.NotificationSound && (older?.Length is null or 1 || kept is { StayOnTop: true, Language: "cs" }), "the sound stays on with older preferences: " + (older ?? "none"));
        }
        // The message to the shell: silent, complete, and this .NET still says which icon it is for.
        var silent = TrayBalloon.Silent(5, 7, "Lumina", "Text");
        Check(silent is { Window: 5, Id: 7, Flags: 0x10, InfoFlags: 0x11, Title: "Lumina", Text: "Text" } && (IntPtr.Size != 8 || silent.Size == 976), "a silent notification is an information one without sound, of the size the shell expects: " + silent.Size);
        using var icon = new System.Windows.Forms.NotifyIcon();
        static Type? Kept(string field) => typeof(System.Windows.Forms.NotifyIcon).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType;
        Check(Kept("_window")?.IsSubclassOf(typeof(System.Windows.Forms.NativeWindow)) == true && Kept("_id") == typeof(uint), "this .NET keeps the icon's window and number where they are read");
        Check(TrayBalloon.Of(icon) is null && !TrayBalloon.ShowSilent(icon, "Lumina", "Text"), "an icon that is not in the tray shows nothing");
    }
    static async Task NotificationsScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); var window = NewWindow();
            try
            {
                var settings = Settings(window); settings.MaxHeight = double.PositiveInfinity; Call(window, "ShowConnected", true);
                foreach (var on in new[] { false, true })
                {
                    ((CheckBox)settings.FindName("NotificationSoundToggle")).IsChecked = on;
                    Snapshot(settings, Path.Combine(directory, $"{language}-settings-sound-{(on ? "on" : "off")}.png"), (int)settings.Width);
                }
            }
            finally { await Retire(window); }
        }
        Localizer.Use("en");
    }
    static (string Title, string Text)? LastNotice(MainWindow window) => ((string Title, string Text)?)typeof(MainWindow).GetProperty("LastNotice", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
    // The run chip of a full run (#119): waiting is neither Going nor Join, leaving the waitlist sends going=false, and
    // the place that opens turns the chip to Going with one notice, which follows the account's notification settings.
    static async Task WaitlistScenario(MainWindow window)
    {
        var room = new Room("r1", "Evening", 40, "reporter", true); var start = DateTimeOffset.UtcNow.AddMinutes(50);
        RoomSnapshot Of(string role, string[] attendees, string[]? waiting) => new(room with { Role = role }, [], DateTime.UtcNow.ToString("O"), [new PlannedRun("run9", "Fire Temple", Stamp(start), "", "k", attendees, waiting)]);
        void Fetch(RoomSnapshot snapshot) => Call(window, "ApplySnapshots", new object[] { new[] { new FetchedSnapshot("r1", snapshot, DateTimeOffset.UtcNow) } });
        var button = Control<Button>(window, "RunGoingButton"); var label = Control<TextBlock>(window, "RunChipLabel"); var counts = Control<TextBlock>(window, "RunCountsLabel");
        var server = new FakeServer(); window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); Field("accountId").SetValue(window, "u"); Field("rooms").SetValue(window, new[] { room });
        Fetch(Of("reporter", ["k", "l"], []));
        Check((string)button.Content == "Join" && counts.Text.StartsWith("2 going", StringComparison.Ordinal), "not signed up: Join");
        Fetch(Of("reporter", ["k", "l", "u"], ["u"]));
        Check((string)button.Content == "Waitlisted" && (string)button.ToolTip == "The run is full and you are waiting for a place · click to leave the waitlist" && counts.Text.StartsWith("2 going", StringComparison.Ordinal), "the first reserve waits, and is not said to go: " + button.Content + " / " + button.ToolTip);
        ClearNotice(window); window.Reminders.Settings = NotificationSettings.Default with { LeadMinutes = [60] }; Call(window, "CheckReminders");
        Check(LastNotice(window) is { Text: var reminder } && reminder.EndsWith("\nThe run is full; you are waiting for a place.", StringComparison.Ordinal), "the reminder says you only wait for a place: " + LastNotice(window));
        window.Reminders.Settings = NotificationSettings.Default;
        Call(window, "RunGoing_Click", button, new RoutedEventArgs()); await Until(() => server.LastPlan.Length > 0 && button.IsEnabled, 100);
        Check(server.LastPlan.Contains("\"id\":\"run9\"") && server.LastPlan.Contains("\"going\":false"), "Waitlisted leaves the waitlist: " + server.LastPlan);
        Field("rooms").SetValue(window, new[] { room }); Fetch(Of("reporter", ["k", "l", "u"], ["u"]));
        // A place opens.
        ClearNotice(window); Fetch(Of("reporter", ["k", "u"], []));
        Check((string)button.Content == "Going ✓" && LastNotice(window) is { Title: "You have a place in Fire Temple", Text: var place } && place.StartsWith("Evening · starts ", StringComparison.Ordinal), "a place that opens shows on the card and is told: " + LastNotice(window));
        ClearNotice(window); Fetch(Of("reporter", ["k", "u"], []));
        Check(LastNotice(window) is null, "once");
        foreach (var (settings, why) in new[] { (NotificationSettings.Default with { Channels = new(Tray: false) }, "with the tray off"), (NotificationSettings.Default with { Kinds = new(Runs: false) }, "with run notifications off"),
            (NotificationSettings.Default with { Quiet = new(DateTime.UtcNow.AddMinutes(-30).ToString("HH:mm"), DateTime.UtcNow.AddMinutes(30).ToString("HH:mm"), "UTC") }, "in quiet hours") })
        {
            Fetch(Of("reporter", ["k", "l", "u"], ["u"])); ClearNotice(window); window.Reminders.Settings = settings; Fetch(Of("reporter", ["k", "u"], []));
            Check(LastNotice(window) is null && (string)button.Content == "Going ✓", "no notice of a place " + why + ", and the card still shows it");
        }
        window.Reminders.Settings = NotificationSettings.Default;
        Fetch(Of("viewer", ["k", "l", "u"], ["u"]));
        Check(button.Visibility == Visibility.Collapsed && label.Visibility == Visibility.Visible, "a viewer sees the run without a button");
        Fetch(Of("reporter", ["k", "l", "u"], null));
        Check((string)button.Content == "Going ✓", "a server from before the waitlist knows only who joined");
        Localizer.Use("cs"); Fetch(Of("reporter", ["k", "l", "u"], ["u"]));
        Check((string)button.Content == "Čekám", "in Czech: " + button.Content);
        Localizer.Use("en");
    }
    // What the chip says once a run is gone (#122): cancelled only when it went before its start from a room you still
    // see. Done, lost access, a disconnect and another account say nothing.
    static async Task RunEndsScenario(MainWindow window)
    {
        var room = new Room("r1", "Evening", 40, "reporter", true); var box = Control<Border>(window, "RunChipBox"); var notice = Control<TextBlock>(window, "RunChipNotice");
        RoomSnapshot Of(params PlannedRun[] runs) => new(room, [], DateTime.UtcNow.ToString("O"), runs);
        PlannedRun Run(double minutes) => new("run9", "Fire Temple", Stamp(DateTimeOffset.UtcNow.AddMinutes(minutes)), "", "u", ["u", "k"], []);
        void Fetch(RoomSnapshot? snapshot) => Call(window, "ApplySnapshots", new object[] { new[] { new FetchedSnapshot("r1", snapshot, DateTimeOffset.UtcNow, Gone: snapshot is null) } });
        void Join(double minutes) { window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, new FakeServer()); Field("accountId").SetValue(window, "u"); Field("rooms").SetValue(window, new[] { room }); Call(window, "ForgetRun"); Fetch(Of(Run(minutes))); Check(box.Visibility == Visibility.Visible && notice.Visibility == Visibility.Collapsed, "a joined run shows"); }
        bool Silent() => box.Visibility == Visibility.Collapsed && notice.Visibility == Visibility.Collapsed;
        Join(-5); Fetch(Of());
        Check(Silent(), "a run marked done five minutes after its start is not cancelled: " + notice.Text);
        Join(50); Fetch(null);
        Check(Silent(), "losing the room cancels nothing: " + notice.Text);
        Join(50); Fetch(Of() with { Room = room with { Features = new(Runs: false) } });
        Check(Silent(), "a room that stops planning runs cancels nothing: " + notice.Text);
        Join(50); Fetch(Of(Run(80)));
        Check(notice.Visibility == Visibility.Visible && notice.Text.StartsWith("Fire Temple moved to ", StringComparison.Ordinal), "a moved run still says so: " + notice.Text);
        Join(50); Fetch(Of());
        Check(notice.Visibility == Visibility.Visible && notice.Text.EndsWith(" was cancelled", StringComparison.Ordinal), "a run gone before its start was cancelled: " + notice.Text);
        // Disconnecting clears that notice, and makes none for the run on the card.
        await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!;
        Check(Silent(), "a disconnect takes the notice away: " + notice.Text);
        Join(50); await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!; Call(window, "RenderRunChip");
        Check(Silent(), "a disconnect cancels nothing: " + notice.Text);
        // Pairing again as somebody else without disconnecting first: the first account's notice and party go with it.
        var server = new PairingServer(); Join(50); Fetch(Of());
        Field("checklist").SetValue(window, new AccountTasks([new UserTask("t1", "u", "Daily dungeon", "daily")], new(), Loaded: true));
        var first = window.Link.Api!; Call(window, "UseApi", new PartyApi("https://party.example", "token", "key", server));
        await (Task)Call(window, "ConnectAsync", new AuthResponse("token", new User("other", "Somebody")))!;
        Check(Silent() && ((RoomSnapshot[])Field("snapshots").GetValue(window)!).Length == 0 && Field("checklist").GetValue(window) is AccountTasks { Tasks.Length: 0 }, "another account never sees the previous one's notice, party or checklist: " + notice.Text);
        // The first account's checklist, asked for before and answered only now, stays its own (AccountTasks.Answered).
        Check(!(bool)Call(window, "ApplyTasks", first, new TasksResponse([new UserTask("t1", "u", "Daily dungeon", "daily")]))! && Field("checklist").GetValue(window) is AccountTasks { Tasks.Length: 0 }, "an answer the previous account asked for changes nothing");
        await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!;
    }
    // The next run at its dungeon's own cost (#124): the card and compact mode name the cost of both counts while they
    // differ, whichever room comes first, and say nothing more when they do not.
    static void RunCostScenario(MainWindow window)
    {
        Character Hero(int value, int read = 60) => new("c1", "u", "TestHero", "Lumiel", "GLOBAL_EU", value, true, true, Stamp(DateTimeOffset.UtcNow.AddSeconds(-read)), Stamp(DateTimeOffset.UtcNow.AddSeconds(-2)), "packet", Shared: true);
        var start = Stamp(DateTimeOffset.UtcNow.AddMinutes(50)); CatalogDungeon[] catalog = [new("Fire Temple", 80), new("Ice Cave")];
        RoomSnapshot Of(string id, Character hero, string? dungeon, CatalogDungeon[]? listed) => new(new Room(id, "Room " + id, 40, "reporter", true, ["c1"]), [new RoomMember("m1", "u", "reporter", "You", [hero], true)], DateTime.UtcNow.ToString("O"), dungeon is null ? [] : [new PlannedRun("run9", dungeon, start, "", "k", ["u"], [])], listed);
        void Show(Character held, params RoomSnapshot[] snapshots) { Field("rooms").SetValue(window, snapshots.Select(s => s.Room).ToArray()); Field("snapshots").SetValue(window, snapshots); Field("characters").SetValue(window, new[] { held }); Call(window, "ForgetRun"); Call(window, "RenderParty"); Call(window, "RenderHero"); }
        TextBlock line = Control<TextBlock>(window, "RunCubesLabel"), number = Control<TextBlock>(window, "CubeLabel"), word = Control<TextBlock>(window, "CubeWord");
        string Now() => $"{number.Text} {word.Text}|{(line.Visibility == Visibility.Visible ? line.Text : "")}";
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("currentCharacterId").SetValue(window, "c1");
        var hero = Hero(160); RoomSnapshot plans = Of("r1", hero, "Fire Temple", catalog), other = Of("r2", hero, null, catalog);
        Show(hero, plans, other);
        Check(Now() == "4 cubes at 40 each|2 cubes at 80 Odyle each", "160 Odyle: four cubes at 40, two in the run at 80: " + Now());
        Check((string)number.ToolTip == "4 cubes · 0/40 · the usual 40 Odyle per cube" && (string)line.ToolTip == "Fire Temple · 80 Odyle per cube\nTestHero · 2 cubes now", "the tooltips say what each rests on: " + number.ToolTip + " / " + line.ToolTip);
        Show(hero, other, plans);
        Check(Now() == "4 cubes at 40 each|2 cubes at 80 Odyle each", "the same with the rooms the other way round: " + Now());
        Check(((PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource).All(r => r.Summary == "Party · 4 cubes · lowest you"), "each room's own summary stays at the room's cost");
        // Compact mode names both the same way.
        Call(window, "SetCompact", true, false); Call(window, "RenderCompact");
        string Strip() => Control<TextBlock>(window, "CompactCubes").Text + "|" + string.Concat(Control<TextBlock>(window, "CompactRun").Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        Check(System.Text.RegularExpressions.Regex.IsMatch(Strip(), @"^4 cubes at 40\|RUN \d+:\d\d · 2 cubes at 80 Odyle each$"), "compact mode: " + Strip());
        Show(hero, Of("r1", hero, "Ice Cave", catalog));
        Check(System.Text.RegularExpressions.Regex.IsMatch(Strip(), @"^4 cubes\|RUN \d+:\d\d$"), "compact mode with one cost: " + Strip());
        Call(window, "SetCompact", false, false);
        // One cost, no more words: the run's room is gone. (A dungeon without its own cost, one not in the catalog, a viewer
        // and a character not shared in the room are RunCard.Cubes', in the Core checks.)
        Show(hero, plans); Show(hero, other); Check(Now() == "4 cubes|" && Control<Border>(window, "RunChipBox").Visibility == Visibility.Collapsed, "a room that is gone takes the run's count along: " + Now());
        // A spend: the card's character is read again before the room's next snapshot, and both counts follow.
        Show(Hero(80, read: 1), plans); Check(Now() == "2 cubes at 40 each|1 cube at 80 Odyle", "both counts follow a newer reading: " + Now());
        // Without a value there is no count to name, and a run of an account that was disconnected leaves nothing.
        Show(Hero(0) with { Confirmed = false, LastReadingAt = "" }, Of("r1", Hero(0) with { Confirmed = false, LastReadingAt = "" }, "Fire Temple", catalog)); Check(Now() == "— cubes|80 Odyle per cube", "a character nobody read: " + Now());
        Show(hero, plans); window.Link.Api = null; Call(window, "RenderRunChip"); Call(window, "RenderHero"); Check(line.Visibility == Visibility.Collapsed && word.Text == "cubes", "disconnected: " + Now());
    }
    static async Task RunChipAndPlacesScenario(MainWindow window)
    {
        string RunAt(DateTimeOffset at) => at.ToString("yyyy-MM-dd HH:mm:ss.fffZ");
        // The party line of each room, the next run with Going, and a run of yours that was cancelled.
        var seenNow = Stamp(DateTimeOffset.UtcNow);
        Character Member(string id, string user, string name, int value) => new(id, user, name, "Lumiel", "GLOBAL_EU", value, true, true, Stamp(DateTimeOffset.UtcNow.AddHours(-1)), seenNow, "packet", Shared: true);
        RoomSnapshot Room(params PlannedRun[] runs) => new(new Room("r1", "Evening", 40, "owner", true), [new RoomMember("m1", "u", "owner", "You", [Member("c1", "u", "Ayla", 130)], true), new RoomMember("m2", "k", "reporter", "Kaelen", [Member("c2", "k", "Kael", 85)], true), new RoomMember("m3", "n", "reporter", "Nyx", [], false)], DateTime.UtcNow.ToString("O"), runs);
        var planned = new PlannedRun("run9", "Fire Temple", RunAt(DateTimeOffset.UtcNow.AddMinutes(50)), "", "u", ["u", "k"]);
        var planServer = new FakeServer(); window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, planServer); Field("accountId").SetValue(window, "u");
        Field("snapshots").SetValue(window, new[] { Room(planned) }); Call(window, "RenderParty");
        var partyRooms = (PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource;
        Check(partyRooms is [{ Summary: "Party · 2 cubes · lowest Kaelen · 1 not live", Mates.Length: 1 }], "a room's party line counts your character with your mates': " + partyRooms.FirstOrDefault()?.Summary);
        Check(Control<Border>(window, "RunChipBox").Visibility == Visibility.Visible && System.Text.RegularExpressions.Regex.IsMatch(Control<TextBlock>(window, "RunChipLabel").Text, @"^Fire Temple · in (49|50)m · Evening$") && Control<TextBlock>(window, "RunCountsLabel").Text == "2 going · 2 ready" && (string)Control<Button>(window, "RunGoingButton").Content == "Going ✓", "the next run you go to, with its countdown: " + Control<TextBlock>(window, "RunChipLabel").Text);
        Call(window, "RunGoing_Click", Control<Button>(window, "RunGoingButton"), new RoutedEventArgs()); await Task.Delay(300);
        Check(planServer.LastPlan.Contains("\"roomId\":\"r1\"") && planServer.LastPlan.Contains("\"id\":\"run9\"") && planServer.LastPlan.Contains("\"going\":false"), "Going ✓ leaves the run: " + planServer.LastPlan);
        // The refresh after the click found no rooms on this server, which cancels nothing; the run is shown again first.
        Check(Control<Border>(window, "RunChipBox").Visibility == Visibility.Collapsed, "a room that is gone takes its run along without a word");
        Field("snapshots").SetValue(window, new[] { Room(planned) }); Call(window, "RenderRunChip");
        Field("snapshots").SetValue(window, new[] { Room() }); Call(window, "RenderRunChip");
        Check(Control<TextBlock>(window, "RunChipNotice") is { Visibility: Visibility.Visible, Text: var cancelled } && cancelled.StartsWith("Fire Temple at ", StringComparison.Ordinal) && cancelled.EndsWith(" was cancelled", StringComparison.Ordinal) && Control<TextBlock>(window, "RunChipLabel").Visibility == Visibility.Collapsed, "a cancelled run of yours says so");
        // How long it says so is RunCard's (the Core checks); a forgotten run takes it along.
        Call(window, "ForgetRun"); Call(window, "RenderRunChip");
        Check(Control<Border>(window, "RunChipBox").Visibility == Visibility.Collapsed, "no run, no chip");
        // A character none of your rooms can see says so on the card, with a link to the dashboard.
        Field("characters").SetValue(window, new[] { Member("c1", "u", "Ayla", 130) }); Field("currentCharacterId").SetValue(window, "c1");
        Field("rooms").SetValue(window, new[] { new Room("r1", "Evening", 40, "owner", false, []) }); Call(window, "RenderHero");
        Check(Control<Button>(window, "ShareHintButton").Visibility == Visibility.Visible, "a character no room sees says so");
        Field("rooms").SetValue(window, new[] { new Room("r1", "Evening", 40, "owner", true, ["c1"]) }); Call(window, "RenderHero");
        Check(Control<Button>(window, "ShareHintButton").Visibility == Visibility.Collapsed, "a shared character does not");
        // Location sharing: the card's character and your mates show where they were last seen, by the map's
        // name (its id until superusers name it) and how long ago; without a place nothing changes.
        Check(Control<TextBlock>(window, "PlaceLabel").Visibility == Visibility.Collapsed, "no place, no line");
        string Placed() => ((System.Windows.Documents.Run)window.FindName("PlaceText")).Text;
        Field("maps").SetValue(window, new[] { new GameMap(1110, "Altgard") });
        Field("characters").SetValue(window, new[] { Member("c1", "u", "Ayla", 130) with { Location = new Place(1110, 1, 2, 3, 90, "load", Stamp(DateTimeOffset.UtcNow.AddSeconds(-250))) } }); Call(window, "RenderHero");
        Check(Control<TextBlock>(window, "PlaceLabel").Visibility == Visibility.Visible && Placed() == "Altgard · 4m ago" && Control<TextBlock>(window, "PlaceLabel").ToolTip as string == "Last place the game reported · loading screen", "the card shows where its character was last seen: " + Placed());
        Call(window, "ShowOwnPlace", new LocationReport("c1", 2220, 4, 5, 6, null, GameLocation.Arrival));
        Check(System.Text.RegularExpressions.Regex.IsMatch(Placed(), @"^Map 2220 · \ds ago$") && Control<TextBlock>(window, "PlaceLabel").ToolTip as string == "Last place the game reported · arrived", "a place the server stored shows at once, an unnamed map by its id: " + Placed());
        Field("snapshots").SetValue(window, new[] { new RoomSnapshot(new Room("r1", "Evening", 40, "owner", true), [new RoomMember("m2", "k", "reporter", "Kaelen", [Member("c2", "k", "Kael", 85) with { Level = 45, ClassName = "Chanter", Location = new Place(1110, 1, 2, 3, null, "flight", Stamp(DateTimeOffset.UtcNow.AddSeconds(-70))) }], true)], DateTime.UtcNow.ToString("O")) });
        Call(window, "RenderParty");
        Check(((PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource) is [{ Mates: [{ Detail: "Chanter · Lv 45", PlaceGap: " · ", Pin: "\uE707 ", Place: "Altgard · 1m ago", Hint: "Chanter · Lv 45 · Kaelen · live from the game" }] }], "a mate's place takes the server's: " + ((PartyRoom[])Control<ItemsControl>(window, "PartyList").ItemsSource)[0].Mates[0]);
        // Live updates go unmentioned; a party fetched every 15 seconds says so.
        Check(Control<TextBlock>(window, "PartyModeLabel") is { Visibility: Visibility.Visible, Text: "refreshed every 15 s" }, "a party without live updates says it is refreshed every 15 seconds");
        Field("maps").SetValue(window, Array.Empty<GameMap>());
    }
}
