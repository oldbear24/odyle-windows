# Changelog

What changed in each release of Odyle for Windows, newest first, written for players. Every pull request that changes the version adds its section here (AGENTS.md, Versioning). The release notes, the app's **What's new** and the dashboard's What's new show it; a release made after several of these versions lists them together.

## 1.14.1 · 2026-12-26

### Changed
- **Thinner scrollbars.** The party list, the checklist, **Settings**, **What's new** and the other lists have the same thin scrollbar as the card, so their rows get a little more room.

## 1.14.0 · 2026-12-26

### New
- **Choose how large Odyle is.** **Settings → Window → Size** makes the card, compact mode, Settings, What's new and their tooltips smaller or larger, from 90 to 150 %. It applies at once, comes on top of Windows' own scale and is remembered on this PC. Nothing changes until you choose another size.
- **Windows' contrast themes.** With one switched on, Odyle wears its colours, also when you switch it while Odyle runs. What only a colour told then has a sign as well: a warning starts with ⚠, switched-on buttons are filled, and in compact mode a player whose reading is old has a hollow dot and a nearly full pool a ⚠ too. The card stays solid meanwhile, without the blurred background and without fading in the game.

### Changed
- The faintest text on the card is a little lighter, so all text on it, in compact mode, Settings and What's new now has the contrast accessibility guidelines ask for on Odyle's own background. OFFLINE and NOT CONNECTED in the top row are no longer faded with the buttons beside them.
- **A card taller than your screen scrolls.** With a run, your characters and a big party open, the bottom of the card could end up below the screen. Now everything between the top row and the footer scrolls together. A list in it scrolls first, and at its end the card goes on.
- **Settings** and **What's new** stay on their screen, also when the card they open over stands at its edge.
- You can see where the keyboard is on the switches, lists and sliders in **Settings** and on the checklist.
- Very long tooltips have several lines instead of one that leaves the screen.
- Screen readers now also read what only the tooltips of the ring, the **Next +15** tile and compact mode's own chip said, and call the entries of the lists by their text.

### Fixed
- In Czech, the reader's tile no longer cuts off “Poslouchá” and “Pozastaveno”.
- The checklist starts at the top of its panel again when the card beside it is tall, instead of in the middle.
- The details of a player in the party list no longer end with two empty boxes when their place is not shared.

## 1.13.0 · 2026-12-26

### New
- **Choose what compact mode shows.** **Settings → Window → What compact mode shows** turns off what you do not need: your cubes, the countdown to the next +15, your next run and the players who are not live. Your Odyle always stays.
- **Choose whose players it shows**: everyone in your rooms as before, one room, or the party the game put you in. When Odyle knows of no party of yours, compact mode says so. Once you leave the chosen room, everyone shows again.
- **Players under each other.** The same place in Settings puts them in a column, one below the other, with more room for long names.
- **Lock the position.** The card and compact mode can no longer be dragged by accident. Turn it on in **Settings → Window** or in the tray menu, and off again in either.
- **Hide names for streaming.** One switch in **Settings → While you play**, and Odyle says *Player 1*, *Character 1* and *Room 1* instead of names: on the card, in compact mode, tooltips, notifications, the tray menu and copied diagnostics. Everyone keeps their number while Odyle runs. Your Discord status, the dashboard and the game still show names, and the titles of your own tasks may: Odyle replaces only the names it knows there.

### Changed
- Compact mode now names what keeps your Odyle from being read or saved, for example *Npcap is not installed* or that Odyle needs an update. Before, only a word beside your Odyle hinted at it.

## 1.12.1 · 2026-12-25

### Changed
- **Odyle does less beside the game in big rooms.** Every player whose Odyle, place or state changed made Odyle draw the whole party list again. Now it draws only that player's row, so a room of 20 costs a fraction of the work, and the card no longer stalls for a moment in larger ones, also while it sits in the tray.

### Fixed
- A tooltip open in the party list no longer closes when something changes for another player, as long as the rows stay in their places.
- Opening a player in the party list with the keyboard keeps the keyboard on that row.

## 1.12.0 · 2026-12-25

### New
- **See where reading stopped.** **Settings → Troubleshooting** now lists the way your Odyle takes, step by step: network reading, the game, your character, the last reading, the server and the live updates. A step that does not work says when it last worked and what helps, and pointing at the reader's tile on the card names the first one. That includes what the card could not say before: a character the server does not take, for example the 31st, and a game update Odyle does not understand yet.
- **Unchanged is not broken.** Odyle that has not moved for a while says so there: *825 Odyle · no change since 14:05, the reader works*.
- **Copy diagnostics tells more**: the same steps, and how many packets were read, lost or repeated since the reader started. It is still only numbers, kept on this PC until you paste them somewhere.

### Changed
- **One warning in the tray when reading stops for longer.** When something keeps Odyle from reading or saving for five minutes while the game runs, a notification says what stopped, since when and what helps, once until everything works again. What only you can put right comes after one minute: Npcap missing or for administrators only, or two games running. It waits while you have the card or Settings in front of you, in your quiet hours and with the Windows tray turned off on the dashboard, and does not come when you stopped the reader. The notification that came at once for any problem, also for a single slow answer of the server, is gone.

## 1.11.0 · 2026-12-25

### New
- **Three more alerts in the tray**, for the ones you turn on in the dashboard under **Account & data → Notifications** (dashboard 3.15.0 or later): a character has enough Odyle for a dungeon you picked, your character may be short for a planned run, and weekly entries are left before the reset. What is a forecast says that it is an estimate.
- A cap alert says when your membership ends before the pool is full, so the smaller cap is the one that counts.
- **Turn off the sound of Odyle's notifications** in **Settings → Notifications**, for this PC only. Nothing changes unless you turn it off: Windows goes on playing its own sound with them.

### Changed
- Your entries go to the dashboard only when the game has just shown them, no longer again after every reconnect. So the dashboard knows which counts are from this week.
- When Odyle starts while you already play, it now says when the game names your character: after a loading screen (a teleport, channel change or login), not within a few minutes.

### Fixed
- When you switched characters while the server was answering slowly, the new character's Odyle and entries could be saved to the one you left, and the new one's got lost, its party or force too. Each reading now waits for its own character's name, also when saving a name is tried again later.
- A loading screen of more than half a minute could give the next character's Odyle and entries to the one you just left. They now wait until the game says who you play, and setting the PC's clock back no longer mixes that up.
- When the game does not say for two minutes which character you play, for example after a patch, the card says that the reading is not saved and what helps. Your rooms no longer show the old value as live meanwhile.
- After a login Odyle could take the character you play for one that is not played here, until its Odyle changed. The card then showed a newer reading from another PC instead of the live one.

## 1.10.0 · 2026-12-25

### New
- **See which character to play first.** Open **Your characters** and choose **Natural cap soonest**: the character whose natural pool has been full the longest comes first, then the ones that fill up next, however much Odyle from items they hold. **Highest Odyle** keeps the order you know. Your choice is remembered on this PC and sorts the tray's list too.
- **When each character is full.** Every row now says it: *full*, *≈ full in 1d 3h*, or why it cannot be told, for example *cap unknown* or *no reading*. The most urgent one says **play first** once its natural pool is full or fills within two days. The character you are playing goes by its live reading.
- Each row shows the natural Odyle and what items added separately, *825+1,200*. A character that has been full for more than a week by its last reading says *stale* and comes after the other full ones.

### Changed
- **Your characters** keeps itself up to date while it is open, also with the reader stopped, and scrolls when you have many characters.

### Fixed
- When you close the game here and play the same character on another PC, the card here shows the newer Odyle from there instead of the older one this PC read last. This PC also no longer sends that older one again, after a lost connection or when you start the game here again.
- Pointing at the rings adds the last change only while the card shows this PC's own reading.

## 1.9.0 · 2026-12-25

### New
- **Your next run, at a glance.** Under the run, the card now says how many have a place, how many wait for one and how many are ready: *5/5 going · 1 waiting · ≈3 ready*. Ready means enough Odyle for a cube of that dungeon when the run starts, counted as on the room's page. *≈* means that somebody counts by an estimate, and the line turns mint once everyone is ready. Once the run has started, only who goes stays there.
- **Click the run to open it.** You see who goes with which character, how much Odyle each has for the start and what they are short of. Players the app does not read right now show an estimate (*≈*), and one without a reading says so. The open run also names who waits for a place, a missing tank or healer, and from when everyone should have a cube.
- **Answer from the card.** Choose which of your characters you bring, join, leave, say you can't come, or open the room on the dashboard. Planning, moving and cancelling runs stay on the dashboard, and viewers only read.

### Changed
- A run you said you can't come to no longer takes the place of the next one you can. One you opened stays open until you close it, while the RUN countdown, compact mode and the Discord status already follow your next run.
- A run that has begun says so: *started 5m ago*.

### Fixed
- Every run you joined is watched now. When one is cancelled or moved, the card says so also while it shows another run, with the date when it is more than a day ahead.
- When something that opens on the card pushes it up from the edge of the screen, the card goes back to its place once that closes, and Odyle no longer remembers the pushed place as yours. For the moment of a double-click after the card moved by itself, a mouse press does nothing, so it never lands on a button that was not there.
- An answer to a run or a ticked task that fails after you disconnected or changed the account no longer leaves an error at the bottom of the card.
- When the server does not answer in time, the run and the checklist say so in your language.
- The Czech party line counts players who are not live correctly: *2 nejsou živě*, *5 není živě*.

## 1.8.3 · 2026-12-25

### Changed
- You can check where a download came from: every installer and ZIP now has a signed record that this project's own build on GitHub made it. **Download and updates** in the README shows the one command to run. Nothing changes in the app or in how it updates itself.

## 1.8.2 · 2026-12-25

### Changed
- Nothing you can see: the next run, the checklist, your party and compact mode were tidied up inside, so the changes planned for them are easier to make and to check.

## 1.8.1 · 2026-12-24

### Fixed
- Pointing at your entries now says that the **Ascension Trial** is shared by all your characters of the server, like the Daily Dungeon and the keys.

## 1.8.0 · 2026-12-24

### New
- **All the entries of the game's character selection.** Beside the ring, the card now shows your **Nightmare**, **Ludra**, **Daily Dungeon** and **Ascension Trial** entries next to the Shugo Festival and Invasion keys, each with its own sign and the tickets in blue after the plus. Point at them for their names and which ones all your characters of the server share.
- The dashboard shows them too, from version 3.14.0 on.

## 1.7.0 · 2026-12-23

### New
- When your next run's dungeon costs something else than the usual Odyle per cube, the card says how many cubes you have for that run and at what cost: *2 cubes at 80 Odyle each*. The cubes above it then name their own cost too: *4 cubes at 40 each*. It counts as the room's page on the dashboard does: with the character you picked for the run, else your best one shared in that room, and with the Odyle the clock brings by the start.
- Compact mode says the same on its **RUN** chip.

### Changed
- The tooltip of your cubes says which Odyle per cube they count with instead of naming a room. It is the same in every room.

## 1.6.1 · 2026-12-23

### Fixed
- The last change before the game closes a connection is read. Odyle used to miss it when it came in the connection's last packets.
- A copy of a packet that Odyle already holds no longer makes it lose its place in the game's traffic and wait for the next sync.
- A moment in which Windows cannot list its connections no longer makes the reader start over in the middle of a session.
- When you close one of two running game clients, Odyle reads the other one again by itself.

## 1.6.0 · 2026-12-23

### New
- When a place opens on a full run you were waiting for, Odyle tells you in the tray, once. It follows the same switches and quiet hours as the run reminders.
- Compact mode says in a word when your Odyle is not live from the game: *saved*, *stale*, *offline*, *not saved* or *paused*.

### Fixed
- On a full run you wait for a place on, the card says **Waitlisted** instead of **Going ✓**, and its reminder says you are still waiting. Runs you have a place on come first.
- A run marked done no longer shows as cancelled on the card, and neither does one in a room you left or after a disconnect. The card says *cancelled* only when a run disappears before its start.
- Compact mode no longer asks you to pair again while the server cannot be reached: it says it is offline and counts down to the next try.
- Your Discord status no longer shows the character you just left while the game loads another one, or your last character when you start the game again. It comes back once the game names who you play.
- With several accounts on one PC, each gets its own reminder of tasks still open before a reset.

## 1.5.2 · 2026-12-17

### Changed
- The library that unpacks the game's data is current. It now refuses damaged data it used to unpack wrongly.

## 1.5.1 · 2026-12-11

### Changed
- When a reading shows more Odyle than your cap without the membership, the card no longer asks you to answer on the dashboard: the membership comes from the game alone now, and Odyle reads it at your next character login.

## 1.5.0 · 2026-12-11

### New
- Odyle now reads when your game membership ends. The game sends it every time you log in to a character, and Odyle passes it to your account, so you no longer have to tell the dashboard whether you have the membership.
- Odyle warns you in the tray three days before your membership ends, on its last day and once it has ended. You can turn these warnings off with the other notifications on the dashboard. The warnings need dashboard 2.9.0 or later on your server.

## 1.4.0 · 2026-12-03

### New
- The card shows your Dimensional Invasion keys again, now from the right number: **Invasion 4** beside **Shugo 2+3**, the same on every character of your server. They appear after your next login or teleport, or when you use or get a key, and your party sees them on the dashboard too.

## 1.3.1 · 2026-12-03

### Fixed
- The Shugo Festival keys on the card now match the festival window: **Shugo 2+3** when the game shows *2(+3)*, the same on every character of your server. 1.3.0 read another counter that only matched by chance, so your other characters showed different numbers.
- The Dimensional Invasion keys are hidden until Odyle reads the right number. 1.3.0 showed a counter that is not the invasion keys. They come back in a later update.

## 1.3.0 · 2026-12-03

### New
- The card shows your character's keys beside the cubes, as the game shows them: **Shugo 3+3** for your Shugo Festival keys (the keys you have plus the extra ones) and **Invasion 6** for your Dimensional Invasion reward keys. The line appears once the game has told Odyle a key count, after your next login, teleport or channel change, or when a count changes.
- Odyle sends those key counts to your account with your Odyle, so the dashboard can show them too. A server that does not know them yet simply gets none.

## 1.2.2 · 2026-11-27

### Changed
- The party list no longer writes **force** after every player of your force: the violet frame around them already says it. Players of your own party keep their **party** tag.

### Fixed
- Restarting for an update no longer forgets which party and force the game put you in. The game says it again only when the party changes, so until then your rooms showed the players of your party as only in your force. This works from the update after this one on; until then your party shows again once it changes in the game.
- The card's rings, the **Next +15** tile and the taskbar button no longer stay empty after an update when your Odyle had not changed in the game since the update before it: Odyle takes your natural pool and items from your Odyle history instead.

## 1.2.1 · 2026-11-27

### Fixed
- After an update the card's rings, the **Next +15** tile and the taskbar button show your Odyle right away again, instead of staying empty until your Odyle next changed in the game.

## 1.2.0 · 2026-11-27

### New
- A thin blue ring around the card's ring shows the Odyle your items added, filling towards the most they can hold: 2,000, or the limit your server's operators set on the dashboard. Compact mode's chip has it too.

### Fixed
- The card's ring now shows how full your natural pool is towards its cap, like the taskbar button: it fills as Odyle regenerates and is full and red once the pool is, instead of jumping back after every cube and sitting empty while the pool was full. The party's rings and compact mode's show the same; how far it is to the next cube is still written beside the ring.

## 1.1.2 · 2026-11-23

### Changed
- **What's new** looks like the card now: a frameless window you drag by its header and close with ✕, each version a glass tile under its number and date, the version you run edged in mint, and the acrylic background when it is on.

## 1.1.1 · 2026-11-23

### Changed
- **Settings** look like the card now: a frameless window you drag by its header and close with ✕, each section a glass tile, and the acrylic background when it is on.
- Fading and following the game, the acrylic background and the Discord status moved to their own **While you play** section in **Settings**.

### Fixed
- Long switch captions in **Settings** wrap instead of being cut off at the window's edge.

## 1.1.0 · 2026-11-23

### New
- A new look: the card is a frameless glass HUD. A ring shows your Odyle and fills towards the next cube, tiles count down to the next +15 and your next run to the second, and the **Reader** tile starts or stops reading with a click. The controls light up when you point at the card; drag it by its top row.
- **Settings → Window → See-through blurred background (acrylic)**: Windows blurs what is behind the card, as in Windows Terminal, with an **Opacity** slider. The blur stays while you play.
- Compact mode is now floating chips over the game: yours with your Odyle, cubes and the next +15, and one with the name and Odyle of everyone online in your rooms. Players in a party or force with you in the game are edged in blue or violet.
- Click a player in the party list to see their class, where they were last seen and how far they are from their next cube; click again to close it.

### Changed
- The card is shorter: the game's two numbers are in the ring's tooltip, the Odyle clock in the **Next +15** tile's tooltip (and on the card while your natural pool is nearly full), and the reader's line only shows when it cannot read.
- **Quit** is now at the bottom of **Settings** and stays in the tray menu; ✕ on the card closes it to the tray.
- The daily and weekly checklist shows a ring for each list and round ticks.

## 1.0.0 · 2026-11-22

### Changed
- Odyle now needs a server on dashboard 1.0.0 or later. With an older server it keeps working, and the footer and **Settings** say the server runs an older Odyle and that its operator should update it.
- A PC paired before device keys (before October 2026) has to pair again: Odyle asks for a new connection link from the dashboard and keeps the server's address.
- Server names now follow your server, so a renamed game server shows its new name without an Odyle update.

## 0.37.0 · 2026-11-22

### New
- Odyle now reads the game when your PC connects to it over IPv6.
- An installer for Windows on ARM (`odyle-<version>-win-arm64-setup.exe`): Odyle installed with it runs and updates as ARM64 instead of emulated x64.

### Changed
- Reading the game takes less CPU and memory beside it, and while the game is closed Odyle looks at the list of running programs far less often.
- The Czech notice in Settings and the installer now speaks to you informally, like the rest of the app.

### Fixed
- Updates found when Odyle starts, the ones your server asks for with **Update all apps now**, and moving off a held-back version now install right away instead of at the next start.
- Uninstalling always closes a running Odyle first, also when it runs silently or you keep the pairing.
- The log no longer loses lines when another program has the previous log file open.
- While Odyle retries a saved pairing, the dashboard links and **Copy diagnostics** use your pairing's server, not what is typed in the address box.

## 0.36.1 · 2026-11-21

### Fixed
- Pairing with another server without restarting Odyle no longer keeps the first server's refusals or what Odyle already sent it, and a character you are playing is saved on the new server before its Odyle is sent, never under another of your characters there.
- Quitting while an update installs now restarts into the new version.
- Odyle starts reading the game as soon as it opens, without waiting for your server, so it catches the login snapshot even when the server is slow; your party loads alongside. An unreachable server is no longer asked twice for a new session.
- Downloading and installing an update no longer freezes the card.
- The next-run chip no longer counts players on the waiting list as going.

### Changed
- The card does much less work every second, and none while it waits in the tray; tooltips on the party and characters lists now stay open.

## 0.36.0 · 2026-11-21

### New
- You can stop Odyle from sending the names of the other players in your party and force to the armory: turn off **Send the names of my party and force members to the armory** under **Account & data** on the dashboard (it is on unless you do). Odyle then drops the names it reads and sends none, and starts again within about 20 seconds once you turn it back on. Older servers without the switch keep working as before.
- The notice in Settings and the installer now says that Odyle sends those names to the armory, which looks up their public PLAYNC profiles, until you turn that off.

### Fixed
- Pairing no longer leaves Odyle half-connected when the server fails right after accepting the code: Odyle keeps the pairing and connects by itself a moment later, as it does at start.
- An **Open in Odyle** link, or **Start or stop the reader** from the tray or the taskbar menu, now waits for a connection still in progress instead of being ignored.
- An update that cannot start is no longer the end of the road: if a new version fails to start twice, Odyle goes back to the version you had and skips the broken one until a newer release is out.
- Live updates of your party come back by themselves after any failure, after a server that accepts the connection but never answers, and right after your PC wakes from sleep; a room you just joined gets its live updates without waiting for a reconnect.
- A server that sends odd values (no cube cost, missing clock rules, a character without an id, a huge answer) can no longer make Odyle close itself a few seconds later; an unexpected error in a click or a timer is logged once and Odyle keeps running.
- An update download that turns out to be an unreadable archive now shows as a failed update check instead of an error message.

## 0.35.1 · 2026-11-20

### Fixed
- An **Open in Odyle** link can no longer do anything but offer to pair: a crafted link that tried to add other commands, such as disconnecting this PC or writing a file, is now ignored, and nothing happens without your confirmation.
- Odyle never follows a redirect from your server's address, so your PC's pairing key can no longer be sent on to another site by a misconfigured server or proxy.
- Odyle stays paired when something in front of your server, such as a sign-in page or a proxy, refuses it: the card says the server is unavailable and Odyle keeps retrying, instead of forgetting the pairing for good. Only your server itself can end a pairing.
- The Windows libraries Odyle uses now load only from Windows itself, never from the folder Odyle was unpacked in.

## 0.35.0 · 2026-11-20

### New
- **The armory's top players grow with the players you meet**: Odyle now also sends your server the names of the other players in your party and force, so the armory's scout can look up their public PLAYNC profiles and count the strongest among the top players by class. Only the names leave your PC, without your party or force; the server keeps them in memory only until the scout looked them up, and never keeps who played with whom. Your server's operators can switch this off; it needs dashboard 0.63.0 or newer, and older servers simply ignore it.

## 0.34.0 · 2026-11-16

### New
- When AION 2 opens a new server, Odyle can save your characters there without waiting for an update: it takes the server's name from your dashboard (0.59.0 or newer), which reads PLAYNC's server list every night. Until the dashboard knows the server, the card still says the server is not supported yet, and Odyle asks again within the hour.

### Fixed
- Characters on the European servers **Gauss**, **Lamuatan** and **Tassin** are saved under their own server. Odyle named them Poeta, Verteron and Agnita, and also named Agnita Ishalgen, Atiel Altgard, Tahavatha Tahabata and Kasaka Kasika. It now uses the server names PLAYNC lists, for your characters and for the players you meet in PvP.
- With dashboard 0.59.0 or newer your characters on those servers keep their history and room sharing under the right name. With an older dashboard, Odyle keeps saving them under the names they had, so nothing is split.

## 0.33.0 · 2026-11-12

### New
- **PvP stats**: turn on **Count my PvP kills, assists and deaths** under **Account & data** on the dashboard, and Odyle counts your character's PvP kills, assists and deaths while you play, with who you killed, whose kill you assisted and who killed you. The dashboard shows them: click the line under your character. It is off until you turn it on, and needs dashboard 0.58.0 or newer.
- An assist is a hit on a player at most 15 seconds before an ally kills them. A kill counts when the game named that player while they were near you.
- While PvP stats are on, Odyle reads the game's kill messages, the names of the players near you and which players your own character hits. It reads no damage numbers, HP or skills, forgets the names at every loading screen, and sends only your own character's kills, assists and deaths. Turned off on the dashboard, it stops within about 20 seconds.
- How the game sends these messages comes from public notes and is not yet confirmed on every client: if your counts look wrong, start `Odyle.exe --decoder-trace`, play some PvP and send the file it writes.

### Changed
- The notice in Settings and the installer says what the reader reads more exactly: no damage numbers, HP or skills, and PvP kills, assists and deaths with the players' names only after you turn on PvP stats.

## 0.32.0 · 2026-10-29

### New
- **See who plays together, in the window too**: on the card and in compact mode, the players of your room who are in your party in the game now stand right under you in a blue frame, and the players of your force in a violet frame around their parties, as on your room page. On the card each frame is labelled, with how many players it holds; in compact mode the frames stay tight and your own row sits inside yours. Other parties and forces in your room are framed the same way. Only players whose Odyle 0.31.0 or newer is reading show up in a frame.

## 0.31.0 · 2026-10-28

### New
- **Your rooms see who plays together**: Odyle now notices when your character joins a party or a force, or leaves one, and tells your server. Your room's page then shows the players of one party, and of one force, together. Only the ids the game gives the party and the force are sent, never who else is in them. When Odyle starts while you are already in a party, it notices once the party changes.

## 0.30.0 · 2026-10-28

### New
- **Updates the moment your server asks**: when your server's operators press **Update all apps now**, Odyle downloads the latest release straight away, installs it and restarts by itself. Your character stays read, as with **Restart to update**. Odyle already on the latest version carries on as it was.

### Fixed
- **Dashboard links open the page itself**: the **Manage**, **Notifications**, **Share** and checklist buttons open the dashboard page at its own address (like */tasks*) instead of an old *#/* link that the dashboard had to forward. Servers older than dashboard 0.49.0 still get the old links, which they understand.
- **Your armory profile in the Discord status links to the profile's own page**: when someone copies the **View in the armory** link into Discord or a chat, the preview now shows your character's name, class, level and portrait instead of the general Odyle preview.
- **The window no longer opens with a dark strip on the right and its bottom cut off**: when it shows, Odyle now checks its size against what it holds, fits it again if they differ, and draws the whole window again.

## 0.29.0 · 2026-10-27

### New
- **See where you and your party are**: while you share your location (turned on on the dashboard), the card shows where your character was last seen, like *Altgard · 4m ago* beside a map pin, the place your rooms see. Mates who share theirs show it in the party list instead of their server, and in the tooltip of their row in compact mode.

### Changed
- **Less text on the card**: the reader line says just **Live** while it reads, the age shows only for a saved value, *live updates* is no longer written above the party (only *refreshed every 15 s* when live updates do not work), and the bottom line stays empty unless something needs your attention, such as a problem or an unavailable server.

## 0.28.0 · 2026-10-24

### New
- **Your party can see where you are, if you want them to**: turn on **Share my location with my rooms** on the dashboard (it is off until you do) and Odyle sends your own character's map and position to your rooms: at every login, teleport and channel change, every few seconds while you glide or fly, and when an effect such as a buff lands on your character. Walking alone sends no position, so your rooms see your last known place and how long ago it was. Turn it off on the dashboard and Odyle stops within about 20 seconds.
- Like your Odyle, a position always goes to the character the game names after the loading screen, never to the character you just switched away from.

## 0.27.2 · 2026-10-23

### Fixed
- **One slow room no longer hides every party**: when one of your rooms answered slowly or not at all, the whole party list stopped updating for up to five minutes, and a room that failed to load vanished from the card. Now the other rooms update as usual and the slow one keeps showing what it showed until it answers again.
- **News from a room fetches only that room**: a change in one room (a planned run, a new member's character) now loads just that room instead of all of your rooms, so the card follows it sooner and with less load on the server.
- **Update checks keep running after a bad answer**: an answer that was not GitHub's (a company network's sign-in page, say) stopped Odyle from looking for updates until the next start and could show an error box. Now it counts as a failed check and Odyle tries again later.

## 0.27.1 · 2026-10-23

### Fixed
- **Your Odyle is read right after login, even on a shaky connection**: when the game's first packets arrived out of order, or Odyle started listening just as the game connected, the value from the login could be missed and only showed at the next Odyle change.
- **A briefly delayed packet no longer makes Odyle lose track**: a packet the game had to send again could make Odyle resync and skip the Odyle changes that came in meanwhile, or go blind for a few seconds after a resync.

## 0.27.0 · 2026-10-23

### New
- **Calls to a run now**: when someone in your room calls the party with **Run now** on the dashboard and you play or hold enough Odyle for a cube, the tray says so (“Lumina calls the party to Fire Temple”, with the start time), unless it is your quiet hours. Needs a dashboard server from 0.41.0; with an older one nothing changes.

## 0.26.3 · 2026-10-21

### Fixed
- **Settings tells you when Discord runs as administrator**: Odyle cannot reach a Discord started that way, and it used to say Discord was not running. Now it says how to fix it: turn off **Run this program as an administrator** in Discord.exe's Properties → Compatibility and restart Discord.

## 0.26.2 · 2026-10-21

### Fixed
- **Your Discord status shows again after you take AION2 off Discord's games** (Discord Settings → Registered Games): 0.26.1 tied the status to the game, so hiding the game hid your status too. Now Discord shows Odyle's status and no “Playing AION2”.

## 0.26.1 · 2026-10-21

### Fixed
- **Your Discord status is no longer hidden by AION2**: Discord showed only “Playing AION2” while the game ran; now your character, its Odyle and the buttons show instead.

## 0.26.0 · 2026-10-21

### New
- **Your Discord status has pictures and buttons**: your character's portrait from the game (or Odyle's icon) with its class, level and server, Odyle's icon beside it, and the buttons **View in the armory** (your character's public profile) and **Open Odyle** for whoever looks at your profile. Discord does not let you click your own buttons; your friends can.

## 0.25.0 · 2026-10-21

### New
- **Your Odyle in your Discord status** (Settings → Window, off unless you choose it): while you play, Discord shows your character with its Odyle, then the run you go to within the hour or your cubes and when the natural pool is full. Odyle talks only to the Discord app on your PC; the status ends when the game closes.
- **The taskbar button shows your natural pool** filling towards its cap, yellow two days before it is full and red once it is; pointing at it shows the Odyle clock.
- **Right-click the taskbar button** for Compact mode, Show tasks, Start or stop the reader, Open the dashboard and Settings, also on a pinned button while Odyle is not running.

## 0.24.0 · 2026-10-21

### New
- **A character near its Odyle cap stands out**: on the card the clock line and the Odyle value turn orange two days before the natural pool is full (**Nearly full**), and red once it is full or fills within the hour (**Full within the hour**). In **Your characters** those rows are coloured the same way.

## 0.23.0 · 2026-10-18

### New
- **Fade the card while the game is in front** (Settings → Window): while you play, the card turns see-through so the game shows through it; point at it to see it fully.
- **Show the card with the game, hide it after** (Settings → Window): the card comes up when the game starts, without taking the focus from it, and goes to the tray when the game closes.

## 0.22.0 · 2026-10-18

### New
- **The tray icon shows the reader**: a dot in its corner in the card's colours, green while it reads, amber while it waits or its reading is old, red when it cannot read; none while the reader is stopped.
- **Your characters** on the card: with two or more characters, open the list under the reading to see each one's Odyle, cubes and when it was read, the fullest first. It also opens by itself while the game switches characters.

## 0.21.0 · 2026-10-17

### New
- **Wishlist invites**: when someone plans a run from the wishlist for a dungeon you want, the tray tells you ("Lumina invites you to Fire Temple"). It follows your planned-run notices on the dashboard. Needs a dashboard server from 0.33.0.

## 0.20.0 · 2026-10-17

### New
- **A richer tray menu**: it starts with what the reader is doing, offers **Start reader** or **Stop reader** and **Show tasks**, and lists your **Characters**, the fullest first, each with its Odyle, cubes and when it was read (a row opens the card).

## 0.19.0 · 2026-10-17

### New
- **Party ready**: from an hour before a run you are going to, once everyone going plays live with enough Odyle for a cube, the tray says so once ("Fire Temple: the party is ready"). Turn it off on the dashboard under **Account & data → Notifications**. Needs a dashboard server from 0.29.0.

## 0.18.0 · 2026-10-17

### New
- **Safer updates.** The server's operators can hold back a release that misbehaves: Odyle never installs it, drops a copy it already downloaded, and if it already runs that version it goes back to the latest good release by itself (within a minute, with a restart). Needs a paired dashboard server from 0.26.0; unpaired apps follow GitHub as before.

## 0.17.2 · 2026-10-17

### Fixed
- A message from the server's operators that you hid on the card **stays hidden after a restart**, until its text changes.

## 0.17.1 · 2026-10-17

### Fixed
- **Screen readers** name the card's icon buttons (pin, tasks, compact mode, settings, the ✕ that hides a message) by what they do, and announce when the reader's state or the status line changes.

## 0.17.0 · 2026-10-17

### New
- **Tasks still open before a reset.** Two hours before the daily and the weekly reset, the tray lists the tasks of that checklist you have not ticked yet ("Daily reset in 2h · 2 tasks open · Still open: Sanctuary ×2"), once per reset, and never when everything is done. Turn it off on the dashboard under **Account & data → Notifications**; quiet hours apply.
- **A reader problem while Odyle sits in the tray** (Npcap missing or restricted, a capture that failed) shows one notification, so a minimised card no longer hides that nothing is read.

## 0.16.0 · 2026-10-17

### New
- **NA-East and NA-West are told apart.** Both have servers of the same names, so a character on NA-West Siel and one of the same name on NA-East Siel used to become one. The card shows NA-E or NA-W. Needs a dashboard server from 0.21.0; with an older one, NA-West characters are saved as NA as before.

## 0.15.0 · 2026-10-17

### New
- **Open in Odyle**: in the dashboard's Pair Windows app dialog, one click hands the connection link to Odyle, also while it is already running. Odyle names the server the link points at and asks before pairing; copying and pasting the link still works.

## 0.14.2 · 2026-10-17

### Changed
- A game connection that reaches your PC on two network adapters (a virtual switch, a bridge) is read once instead of twice, which saves work while you play.

### Fixed
- A rare game message starting with certain bytes no longer makes the reader resync.

## 0.14.1 · 2026-10-17

### Changed
- Nothing on the card is cut off any more: the header names only a state such as OFFLINE (Settings names your account), the cube count leaves the room name to its tooltip, and the Odyle clock wraps onto a second line.
- Party rows take two lines: the name and its Odyle, then class and level and the cubes. A stale reading says when it was last seen on its second line.

## 0.14.0 · 2026-10-17

### New
- A character the game shows without Odyle (under level 22) is now told to the server, so your rooms on the dashboard say **No Odyle yet** instead of waiting for a value.
- **Quit** asks first while a character is being read: your party would see it offline. **Settings → Window** can turn the question off.

### Fixed
- **No Odyle on … yet** also shows when the game names the character just before it sends its stats, instead of only after the next relog.

## 0.13.0 · 2026-10-17

### New
- The checklist shows the tasks of the character in game next to your account's, now that the dashboard keeps a list per character.

## 0.12.0 · 2026-10-16

### New
- The party list shows each mate's class and level as PLAYNC lists them, such as **Chanter · Lv 45**, once the dashboard has found the character.

## 0.11.0 · 2026-10-16

### New
- Odyle reads while the server is down: the card says **OFFLINE** and shows the value it reads, and the character and its Odyle are sent as soon as the server is back, with no relog.
- The party list says whether it follows live updates or refreshes every 15 seconds.

### Changed
- Settings no longer open by themselves while the PC's pairing is kept and the server is only unreachable.

## 0.10.0 · 2026-10-16

### New
- **What's new**: after an update the card says so once, and Settings → Updates lists what changed in each version.
- The release notes and the dashboard's What's new list the app's changes too.

## 0.9.0 · 2026-10-16

### New
- The Odyle clock uses the natural pool's cap your membership answer on the dashboard settles (840 or 560), and the card points out readings above it.

## 0.8.1 · 2026-10-16

### Fixed
- Odyle updates itself again. Versions 0.7.0 and 0.8.0 never looked for updates; if you still run one of them, install this version once by hand, and it keeps itself up to date from then on.

## 0.8.0 · 2026-10-16

### Changed
- **Compact mode** is the same window in the same place, cut down to your Odyle and your party's, one row each. Switch with the header button, the tray or Ctrl+Alt+O; double-click or ⤢ for the full card.

## 0.7.0 · 2026-10-16

### New
- A compact strip for play, with a shortcut and click-through (reworked in 0.8.0).

### Fixed
- A long room name no longer squeezes the card's value.

### Changed
- Releases carry semantic versions. Earlier releases were numbered 0.6.0 plus a run number; their notes are on GitHub.
