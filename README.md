# XIV Helper

Renamed from XIV Doctor on 2026-11-03: it is outgrowing the overlays (a Rotation Solver Reborn state button is next), so the name follows what it does. 
Renamed from Overlay Doctor on 2026-09-29: it now fronts the overlays, the Mac-side watchers' notes and a fix command, so the old name had grown too narrow. The command is `/helper`.

One in-game command that brings the ACT overlay stack back and relays the Mac's notes: `/helper`.

```
/helper                the plugin's window: the RSR hotbar button to drag out, the job rankings, Seal Rock's days and wins, the character's setup with Save and Forget, its leg gear rule, and the order of these pages
/helper overlays       how the IINACT parser and the Browsingway renderer are right now
/helper overlays fix   restart whichever of the two is unwell, or load one that is missing (was /helper fix, then /helper overlays, until 2026-11-18)
/helper horn           re-entry into South or North Horn after its timer: off, on, now [north] (go in from Phantom Village at once), or the state
/helper stance         the tank stance watch for alliance raids: off, on, or the state
/helper setup          whether this character's mods and Customize+ edits are as saved, with every difference
/helper bar            hide every server info bar entry of this plugin, or show them again; bar on and bar off set it
```

Until 2026-12-01 `/helper` alone printed the overlays' state and the window, then "XIV Helper: RSR button", opened with
`/helper button`. The window now holds more than the button, so it took the bare command and the name "XIV Helper":
`/helper` opens it, or closes it when it is open, and `/helper button` still only opens it. The words are parsed in
`HelperCommands.cs` (tested).

**A parser built for an older game version.** IINACT's manifest names the game version its build is for, and Dalamud
loads no plugin whose manifest names an older one than the version the game window started with, whatever Dalamud's
own version (to the player the refusal looks as if Dalamud itself had not been updated). After a game patch the parser
is therefore off until its own update is in place. For a dev plugin the helper reads the manifest beside the plugin's
DLL and compares it with the game version Dalamud holds, as Dalamud's `GameVersion` would (the game's `ffxivgame.ver`
stands in only when this Dalamud build keeps that value where the helper does not find it). While the build on disk is the older one it says so in the login line and in
`/helper overlays` ("cannot load yet: its build is for game ..., this is ..."); the login line is not held back for
it, and the advice to use `/helper overlays fix` is left out unless the command has something else to do (a
Browsingway that is not loaded is still loaded; one that runs is not restarted without its parser). Once a build that
is not for an older version is on disk and the parser is still unloaded, one chat line says the update is in place and
names the command: at the first look, a minute apart, that finds it so after the login line or a look in the same
login found it waiting. Nothing loads the parser by itself. A look that cannot tell (a manifest half written, a load under way) changes nothing. The line also comes
when the parser was switched off by hand while it waited, and the command then loads it all the same. Before a load of
a plugin that is not loaded, the helper has Dalamud read the manifest again, as Dalamud's own installer does
(`LocalDevPlugin.ReloadManifest`): Dalamud keeps the manifest it read until a reload or that installer's switch, so
until 2026-12-02 the repair was refused on the manifest of the build that had been replaced. A manifest that cannot be
read again is written to the diagnostic log and the load goes by the old one. The decisions are in `DevPlugin.cs` and
`Doctor` (tested); the reading, the chat line and the load after an update had not run in the game when this was
written, since they need a game patch.

## The window

`/helper` opens one resizable window with a sidebar on the left and a page for each part: "Rotation button",
"Job rankings" and "Seal Rock" under "Combat", "Setup" and "Body by leg gear" under "Look", "Settings" under "Window". The foot of the sidebar repeats the info bar's word for the
setup ("No setup saved" where the bar has no entry) and opens the Setup page; that page's entry carries a "!" while
the setup has changed and a "?" while a part could not be read. A click on the info bar entry opens the window on the
Setup page. In a narrow window the sidebar shrinks to its icons.

**One switch over the info bar entries, for each character.** Above that word, at the foot of the sidebar and so on
every page, a chip reads "Bar entries: on" or "Bar entries: off" (an eye icon when the sidebar shows icons only). A
press, or `/helper bar`, takes every entry this plugin puts on the server info bar off it, or brings them back;
`/helper bar on` and `/helper bar off` set it, and the command says in chat what it came to. They are on by default.
Each character has its own switch (`InfoBar` in `character-<content id>.json` in the config folder, read when the
character in the game changes), so the character in the other game window keeps hers; with no character in the game
the chip is greyed out and the command says to log in first. For its first hour, on 2026-12-05, it was one setting
for every character in `settings.json`; the player asked for them apart the same day. Off, no entry shows whatever
its own switch says: the setup entry and the job rankings' entry today. Their own switches keep their values, the
pages they are on say that the entries are all off, and on again each entry is back under its own rule at once. What
the entries would say stays in the window: the setup's word under the chip, the rankings on their page. A file that
cannot be opened at login leaves the entries on, is tried again every five seconds, and hides them once it opens; one
that cannot be read is said in the command's answer and replaced by the next change. The store, the rules and the
words are in `CharacterSettings.cs` (`CharacterStore`, `BarSwitch`) and `SetupWatch.OnBar`, tested from the press's
and the command's side through logins, restarts and two game windows (`BarSwitchTests.cs`). The place is the
sidebar's foot because it is the one spot that is in view on every page. The shared switch ran in the game on
2026-12-05 (the diagnostic log: off and on by the chip, the setup entry hidden and shown each time); the switch for
each character had not when this was written. Three independent reviews in all, none with a blocker: the first two
led to the shared settings file's handling below, the third found that a file error's own words name the path, and
with it the character's id, which is now taken out before the text reaches the log or chat (`CharacterFile.Reason`),
and that a file that stays closed was logged at every try. Every deliberate break of the code tried, some thirty over
the day, failed a test.

The two "Look" pages carry an "Other plugins" card under their first card, with "Open" beside "Customize+" and beside
"Penumbra". Each sends that plugin's own command (`/customize`, `/penumbra`), which shows its window, or hides it when
it is shown (read in Customize+ 2.2.1.3 and Penumbra 1.7.2.1); a command no plugin takes is said in the window, and
every press goes to the diagnostic log (`window: /penumbra sent (taken)`). Built on 2026-12-01 and not yet seen in the
game.

It is drawn with [Reborn Material](https://github.com/LTS-FFXIV/RebornMaterial), the component library the Reborn
plugins share (`RebornMaterial.dll` beside the plugin, LGPL-3.0-or-later, see `THIRD-PARTY-NOTICES.md`), at the size
GatherBuddy Reborn draws it. The sidebar is the library's shell (`M3ShellWindow`, as in GatherBuddy Reborn), which
draws it with the same navigation component (`M3Navigation`) as Rotation Solver Reborn's own sidebar. Until 2026-12-01 it was a plain window that sized itself, with radio buttons and loose
paragraphs. If the library cannot be loaded, the rest of the plugin is meant to run without the window, with `/helper`
and an attention note saying so (not tried). The window ran in the game on 2026-12-01, first as
one scrolling column of cards and then with the sidebar, and drew as meant on all three pages (screenshots); the
dropdown lists, the hold button and the questions were not tried in that run.

**The order of the pages.** The "Settings" page lists the pages from the top down, each with an arrow up and an arrow
down. The arrows only arrange that list: the sidebar and `settings.json` keep the saved order until "Save" is pressed.
"Discard", a change of page or closing the window drops what was arranged, and so does an order the other game window
saves meanwhile: the file is read once more at the press on "Save", and an order found there that is newer than the
arranging stands, with a line saying so. Until 2026-12-03 every press of an arrow was written and applied at once, with a "Put back" button
for the order the plugin comes with; a stray press then changed the sidebar, so the saved order is now changed by one
deliberate press only. No question follows "Save": that press is the confirmation, and nothing an arrow does reaches
the saved order. A save is written to `settings.json` in the config
folder (`Pages`: the page ids in order) and the sidebar follows in the next frame. The library takes its pages in the
order they are added and has no call to move one, so the plugin puts the library's own list of pages (the private
`_pages` of `M3ShellWindow`, version 7.5.8.7) in the new order between two frames. A window made anew would have
needed nothing private, but Dalamud fades a new window in and plays its opening sound, and the question window would
lose the window it belongs to. Should a later version of the library keep its pages elsewhere, the page says that the
sidebar follows after a reload of the plugin, where the pages are added in the saved order. The first page is
the one the window opens on after the plugin loads. It is also where a click on the window's title goes: the title is
the library's button for the first page, and its tooltip names that page ("Rotation button" in the default order), not
the plugin. The sidebar prints a section's name wherever the section changes, so pages of one section that are moved
apart get the name twice. A page a later build adds goes behind the last saved page of its own section, or to the
end when the saved order has none of that section, so that a new page does not make a section's name show twice
(until 2026-12-04 it followed the saved ones). An id the build does not know is passed over. Every game window looks at the file every five seconds, and a change is made on what the file holds at
that moment, so a second window does not write an older order back. The file is written beside itself (a draft per
game window) and moved into place, so the other window never reads half of it; a move the other window's read holds
up is tried three times with a pause of two thousandths of a second, whether it is refused as a file in use or as no
access (under the launcher's Wine a move onto a file another process has open is refused as no access: seen on
2026-12-03 with the job rankings' file, whose move is made the same way; this file's own was not tried there).
What goes wrong with the file is said on the page, each case in its own words. A file whose text cannot be read: the
settings stay as they were (the defaults when the window had none yet) and the next change replaces it. A file that
cannot be opened, or a folder closed to the window: they stay as they were too, a change made meanwhile stays in
memory and is not written, since the file may hold an order worth keeping, and the file is tried again every five
seconds. Until 2026-12-05 both cases fell back to the defaults at once, which would have brought hidden info bar
entries back whenever a look at the file met the other window's write; a file that is gone still means the defaults,
so deleting it puts the settings back. A change that cannot be written: it stays in use and goes to the file with the next
change that can. The order, the arranging, the moves and the file are in
`HelperSettings.cs` (tested: among others a run of 800 random presses of arrows, Save and Discard in which only a
save changes the saved order, a run of 600 saved moves checked against the file as a window opened later reads it,
two windows on one file, and a file that is broken, closed to reading or in a folder closed to writing). A test reads
the shipped library's metadata and fails when `_pages` is gone or no longer a list of pages. Ran in the game on
2026-12-03 in the build before "Save" (diagnostic log): every order written was taken by the sidebar within 20 ms,
none refused. Not seen in the game yet: the Save and Discard buttons, and how the page looks.

**How a time is said.** Every time the player reads is worded one way, by `Moment.cs` (tested): "today at 9:05 PM",
"yesterday at 11:40 PM", and from two days back the date, "Nov 28 at 9:15 PM", with the year once it is another one.
After a verb a date takes "on" ("saved on Dec 1 at 2:40 AM", "saved today at 2:40 AM"). A moment still to come is said
by its own day (`Moment.Ahead`): "today at 11:00 PM", "tomorrow at 11:00 PM", then the date; the forms for a moment that
has passed never name a day that has not come. That goes for the window, the
info bar tooltips, the chat lines and the questions. A note that is kept and shown again on a later day (the attention
file) cannot say "today", so it carries the date in the same form, without the year: "stopped working on Dec 3 at
2:05 PM". Where "on" would read as part of the sentence the moment stands in brackets ("take it from there by hand
(Nov 13 at 5:40 PM)", "did not switch action 28 on ... (Nov 29 at 9:05 PM, 3 tries)"). The Mac-side watchers word
their notes the same way (`attention.kept` in xiv-mac-tools), with "(noted Dec 3 at 3:43 PM)" for a standing note. Until
2026-12-03 the notes had a bare 24-hour time, the saved setup "1 Dec 02:40" and the job rankings a form of their own.
The diagnostic log is not for the player and keeps exact forms (`[HH:mm:ss.fff]` at the start of each line, which the
Mac-side watcher reads, and "3 Dec 2026, 00:00" inside a line).

## The RSR hotbar button

Rotation Solver Reborn runs in Manual mode here and is started and stopped by hand, so the plugin adds one
action to the game's hotbars: it shows whether RSR is running (two icons) and a press flips it between Off
and Manual through `/rotation manual` and `/rotation off` (Auto in Frontline, below). The game never shipped such an action, so the
plugin injects a row the way Wrath Combo does (`XIVHelper/HotbarButton/`, ported under its BSD 3-Clause
licence, icons included; see THIRD-PARTY-NOTICES.md). The state comes from RSR's `AutorotationActive` IPC
call; its `DataCenter` statics, read by reflection, are only the fallback while that call does not answer.
The hooks rest on signatures a game patch can move; when they do, the button fails to
set up, the plugin logs it and everything else keeps working. During a BOCCHI run (in a horn with BOCCHI's automation on) the
button's "on" sets RSR to Henched over its IPC instead of `/rotation manual`: Henched is the mode BOCCHI drives RSR in,
where BOCCHI picks the targets and RSR's auto-off after combat does not apply, so a press there matches what BOCCHI
would have done. "Off" is `/rotation off` as before.

In Frontline the button's "on" is Auto instead of Manual, because there RSR is meant to pick the targets. A
press sends `/rotation auto LowHP`: Auto on RSR's Low HP target type, the enemy with the least HP in reach. The type is
named in the command because RSR would otherwise use whichever type its info-bar click last set (the last of its
list); if the type is not on RSR's list, RSR says so in chat and does not start.

A switch makes that depend on the job: "In Frontline, pick my own targets on tanks, melee and Red Mage", on the window's
"Rotation button" page in the card "Frontline". It is off by default and kept as `FrontlineByJob` in `settings.json`,
so it holds for every character and both game windows follow it. The player's decisions, both of 2026-12-04: the
split by job that afternoon, and that evening a switch for it, with Auto on every job as the default. The card's
second row says what a press would start in Frontline on the job in hand. With the switch on, a tank, a melee job or
Red Mage gets Manual there, as everywhere else. The reason is in RSR's code (7.5.8.15, read 2026-12-04): on Auto every action picks
its own target among the enemies within that action's reach, and RSR moves the player's target to it before each
action. At 25 yalms that is a choice; in melee it is whoever stands next to the player, and the player's own dash or
limit break goes to whoever was picked last. On Manual RSR attacks the player's target only and never changes it,
while attacks around the player, heals and buffs still go out. Red Mage is ranged by its role, but half its damage is
a melee combo behind a dash RSR does not press, and that dash goes to the player's target, so it is counted with
melee. The role is the game's own (`ClassJob`: 3 for ranged, physical and magical, 4 for healers) and is read with
the zone at every press, so a change of job at the landing is followed by the next press; a job that cannot be read
gets Manual while the switch is on. What Manual costs: once the target dies, guards or leaves reach, RSR does nothing until the player has
another. A press while RSR runs sends
`/rotation off`. Frontline is recognised by the zone's `TerritoryIntendedUse` (18 for all six Frontline zones, five maps
of which the Borderland Ruins has two, and for no other zone; read from the game's tables on 2026-11-27) and the zone is read at every press, so the button is
back on Manual anywhere else; Crystalline Conflict, Rival Wings and the Wolves' Den stay on Manual. Every press is
written to the diagnostic log with the command, the state, the switch, the job with its role and the zone. The split by job is
tested for every job (`RsrStateTests.cs`), was read by an independent reviewer, who found no fault in the rule, and had
not run in the game when this was written. The switch is tested from the press's side (off when never set, set to off
or unreadable; a flip and the other window's change followed by the next press; five deliberate breaks of the code
each failed a test) and was read by an independent reviewer too: no fault in the logic, Red Mage missing from the
switch's wording, since put in. It had not run in the game when this was written either.

It is a Dalamud plugin that depends on nothing but Dalamud, so it still exists when IINACT or
Browsingway failed to load. It talks to both over Dalamud's plugin-to-plugin channel (`IINACT.Healthy`,
`IINACT.Restart`, `Browsingway.Healthy`, `Browsingway.Restart`, provided by the macOS forks of those
plugins) and reaches for Dalamud's plugin manager only to load a plugin that is not running.

| File | What it is |
|---|---|
| `XIVHelper/Doctor.cs` | the decision: which steps, in which order (pure, tested) |
| `XIVHelper/PluginControl.cs` | load or reload another plugin through Dalamud's internals |
| `XIVHelper/Plugin.cs` | the command, the IPC calls, the chat lines |
| `XIVHelper/Field/Bocchi.cs` | reads whether one of BOCCHI's runs is on (its automator, through its service container); the "is this a BOCCHI run" test the watches and the button use |
| `XIVHelper/Field/ReviveWatch.cs` | which revive dialog to answer when, and the thank-you phrase (pure, tested) |
| `XIVHelper/Field/ReviveWatcher.cs` | the half-second poll while dead in the Crescent, the chat line, the `/say` |
| `XIVHelper/Field/HornWatch.cs` | when a zone change counts as the timer's kick, the menu match, the timeouts (pure, tested) |
| `XIVHelper/Field/HornReentry.cs` | the timer read, the walk to the coordinator, the dialogs, Commence, the BOCCHI start |
| `XIVHelper/Field/StanceWatch.cs` | when RSR's stance action is held off in an alliance raid: the rule, the command, the marker format (pure, tested) |
| `XIVHelper/Field/StanceMachine.cs` | the hold and release decisions and what is left for a session that dies in between, behind `IStancePort` (tested) |
| `XIVHelper/Field/StanceWatcher.cs` | the half-second look at the zone's other tanks; reading RSR's action switches; the game, RSR and file side of the port |
| `XIVHelper/Setup/SetupWatch.cs` | what a character's setup is, how two of them differ, the words for the info bar and the chat (pure, tested) |
| `XIVHelper/Setup/SetupWatcher.cs` | reading Penumbra and Customize+, the saved setup per character, the server info bar entry |
| `XIVHelper/Pvp/SealRock.cs` | which Frontline map a day has, when Seal Rock is on, and the page's words for it and for the wins (pure, tested) |
| `XIVHelper/Pvp/SealRockAsk.cs` | when the game is asked for the achievement's count and what becomes of the question (pure, tested) |
| `XIVHelper/Pvp/SealRockWatcher.cs` | the question to the game and its answer, the PvP profile's record, the Frontline maps entered |
| `XIVHelper/HelperWindow.cs` | the window, drawn with Reborn Material: a sidebar with a page each for the RSR button, the job rankings, Seal Rock, the setup (Save and Forget with their questions), the leg gear rule and the order of the pages |
| `XIVHelper/HelperCommands.cs` | what the words after `/helper` ask for (pure, tested) |
| `XIVHelper/DiagLog.cs` | the per-window diagnostic log and its once-a-minute heartbeat |
| `XIVHelper.Tests/` | xunit; runs before every commit once the hook is enabled |

The IPC names above are a contract with the two forks (`iinact-fork`, `browsingway-fork`): change them in all
three places or not at all.

Every five seconds it also writes a heartbeat line to its per-window diagnostic log (`diag/helper-<start>-<pid>.log`
in the config folder). The Mac-side freeze watcher in `xiv-mac-tools` reads that file: a log that stops beating
while the game process lives is a frozen frame loop, and a last line of `unloading` is the plugin switched off on
purpose. When the game itself is closing the line is `unloading; game closing`: a process still alive two minutes
after that has stopped closing, and the watcher ends it. The `heartbeat:` prefix and those two lines are a contract with the watcher. Once a minute a `memory:` line gives the managed heap, what the runtime has committed, how much of the process is in RAM at that moment (its working set, which falls when the system swaps the window out; the `Process` sizes are not used because under Wine on macOS they ask the Wine server for every process and come back 0), the players in view, the territory, and the longest wait between two frames in that minute with the time it ended; the watcher's memory report reads it beside the Mac's own figures for the window, and holds each of its own readings against that longest frame so a reading that is felt in the game shows. A timer thread adds `frame loop stalled Ns; …` lines while the frame loop is not ticking (with a few runtime counters, so a capture shows whether other managed threads still run) and `frame loop resumed` when it ends; the watcher reads those too.

## Raises and returns during BOCCHI runs

BOCCHI's own dead state only waits: no answer to the raise prompt, no way back to camp (its Return code refuses while
unconscious). So in the Occult Crescent (South or North Horn), while one of BOCCHI's runs is on (Illegal Mode, Pots &
Treasure or Completionist, read from BOCCHI's own automator; a loaded but idle BOCCHI does not count, and if that
state cannot be read the plugin says so once and treats a loaded BOCCHI as running), the plugin takes over the revive
dialogs. A raise offer ("Accept Raise…", told apart from the return dialog by the game's own Addon texts, rows 112 and
197/117, so any client language works) is accepted at once. Once back on its feet with Transcendent on (which only a
raise grants, never a return) it sends `/say` with the auto-translate phrase "Thank you." (Completion group 2, row 216)
so the raiser reads it in their own language. After 20 s with nothing going on it summons the revive agent's return
dialog and confirms it, with one line in the local chat log, visible to nobody else. "Nothing going on" means no raise on
its way (nobody casting a raise spell or a Phoenix Down at the character, and the revive agent neither Revivable nor
Reviving) and no FATE or
critical encounter still running that BOCCHI died in: the state BOCCHI's automator was in just before the death decides
(InFate or InCriticalEncounter hold; InCombat with a stray mob, travel or idle do not), and the game's own FATE
(FateManager.CurrentFate) and dynamic-event (DynamicEventContainer.CurrentEventId) tests say when it is over; with
BOCCHI's state unreadable the game tests alone decide. The 20 s clock restarts whenever a hold was on, so a cancelled
raise or a finished FATE starts a fresh wait. Inside BOCCHI's own FATE or CE it keeps waiting for a raise, which is
likely there and keeps the credit. (Until 2026-11-13 evening the CE test read the character's event id, which the zone
itself sets, so every death held forever; one did, and the player had to click Return.) BOCCHI
treats the respawn like any revive and carries on from camp. BOCCHI arms RSR and its BossMod Reborn targeting preset only inside its own activities, so a stray mob
that catches the character between them, or a critical encounter BOCCHI gave up on while the character already stood
registered inside it (both its InCombat state), is taken standing still, to the death if the mob does not leash. After
two seconds of that state with either half off, during a run, the plugin activates BOCCHI's own BossMod Reborn preset
("BOCCHI AI CE" inside a critical encounter, "BOCCHI AI MOB" otherwise; both target anything hostile and walk to it)
and sets RSR to Henched, and BOCCHI switches both off again when its state moves on. RSR alone would not do: in Henched,
as in Manual, it only hits the target the player picked, and BossMod Reborn's preset is what picks one. (Seen 2026-11-13 21:32:
BOCCHI dropped Eternal Watch as "no longer Preparing and not committed" with the character standing inside, then four
deaths with nothing armed; an earlier build of this arming set RSR alone.) When BossMod Reborn has no preset by that name, after
a BOCCHI rename, the plugin says so once in chat, leaves an attention note until a later activation works, and arms RSR
alone. Four seconds
after any revive inside a FATE or CE on a BOCCHI run, if RSR reports itself off, the plugin sets it back to Henched, the mode BOCCHI drives it in: RSR's
auto-off-on-death watches for 0 HP, BOCCHI re-arms RSR in the same instant the unconscious flag clears while HP can
still read 0, so RSR switches itself straight off again and BOCCHI, believing it on, never re-arms it until the next
activity (seen 2026-11-13 as 24 s of standing still after a raise; inferred from RSR's and BOCCHI's code, since RSR logs
no self-cancel). The wait comes from the first line of
`revive-return-seconds.txt` in the config folder when that file exists. A death outside a BOCCHI run is left to the
player. (2026-11-13)

## Back into the horn after the timer

On by default: it only ever acts on the timer's kick during a BOCCHI run. `/helper horn off` switches it off, `on` back on,
`/helper horn` shows the state; the setting lives in `horn.txt` in the config folder and survives reloads. `/helper horn now`
(or `now north`) runs the same entry from Phantom Village at once, for a character already standing outside and to try
the flow without waiting for a kick.

While the character is in South or North Horn the plugin reads the instance timer from the game's public content director every
half second. When the zone changes with that reading at 20 s or less the timer did it; a voluntary leave, a disconnect
or a teleport out shows minutes or hours left and is left alone. A BOCCHI run must have been on inside within the last
minute before the exit (BOCCHI stops its run on the kick's loading screen, before the zone id changes, so the last poll
alone would always say no, as it did on 2026-11-13 at 20:58); nothing else gates it, the currencies are worth
the trips after the demiatma are done. The way back follows what the game shows: land in Phantom Village (territory 1269 or 1278), walk to the Expedition
Coordinator Jeffroy (NPC 1053611) with vnavmesh if he is more than 6 y away, interact, pick the menu entry that names
the horn you were thrown out of (the game's SelectString, read once it is loaded and filled, each entry through
Dalamud's SeString reader, since the entries are C strings: the first live attempt, 2026-11-14 00:13, read them with
a byte's ToString and saw numbers, so "no South Horn entry"), answer "Yes." on the second talk menu, "Journey to the
Occult Crescent: South Horn?" (another SelectString, not the game's yes/no window: the second and third live attempts,
00:30 and 00:45, waited 90 s for a SelectYesno that never came; a plain yes/no window is taken too; every text node of
the window is read and the horn's name, "Occult Crescent" or "knowledge level" has to be in it, words only, since a
party invite is a yes/no as well; what the step sees goes to the diagnostic log), press Commence on the duty
window (ContentsFinderConfirm, callback 8), wait for that horn to load, then after 5 s send `/bocchi illegal on`.
Every step has a timeout (90 s, 10 min for the duty window since it waits on a free instance); on a timeout it stops,
says where (for the menu, with the entries it saw), closes the dialog it was on (the window's own answer with close
set, as ECommons presses it; the game's FireCallbackInt left a No standing on 2026-11-14 00:31, and Lifestream's
teleport then timed out behind the open dialog), and two seconds later asks Lifestream for `auto`, its configured
house, apartment or, with none, the inn, because a stopped automation never leaves the character standing among other
players; when Lifestream is missing or busy it says so and the character stays put. Dialog presses throughout use
that same close-set answer. Anything that needs the player's attention or a follow-up goes through the
same attention notes as the Mac watchers', so it repeats at login and every half hour with the instruction to
paste the line on until the cause is gone: a re-entry that stopped (source `Horn`, cleared once the character is back inside
a horn by any means), a watch that broke (`Revive`, `Horn`, cleared when it works again), and BOCCHI's run state being
out of reach after a BOCCHI update (`BOCCHI`, cleared when it reads again). The clearing holds across a plugin reload:
each watch assumes a note may be standing when it loads and clears it on its first healthy observation (the 00:31 note
outlived two reloads before this). The chat lines stay for the moment itself. The timer reading at each exit goes to the
diagnostic log. The whole way back ran live on 2026-11-14 at 00:52:55: `/helper horn now`, menu, "Yes.", Commence,
load, BOCCHI started at 00:53:08 and was in a FATE thirty seconds later.

Build: `dotnet build XIVHelper -c Release` (needs a Dalamud dev install; on macOS XIV on Mac's).
The first build enables the versioned pre-commit hook (`git config core.hooksPath .githooks`).

A standing note ends with an instruction sentence. The default is neutral; put your own wording on the first line of `instruction.txt` in the plugin's config folder and it is used instead.

## Tank stance in alliance raids

Rotation Solver Reborn raises the tank stance when the player has none and no other living tank in the player's own
party has one. An alliance raid party has a single tank, so there RSR always raises it, also while a tank of another
party is tanking the boss. RSR has no setting that counts the alliance. Three things in RSR 7.5.8.14 put a stance back
that the player dropped:

- `StateUpdater.ShouldAddTankStance`, gated by "Use tank stance".
- The Provoke branch of `CustomRotation_Ability`, which raises the stance before an automatic Provoke whatever that
  setting says. Seen once in the logs: RSR switched on in mid-hold, the stance 0.7 s later, Provoke 2.5 s after that.
- The intercept queue (`ActionQueueManager`). RSR queues a press of the player's own for five seconds and lets the game
  run it at once; it drops the queue entry only when it sees the action land on a target. A stance button pressed
  with nothing targeted lands on none, so RSR presses the queued "Release" again when its one-second recast is over;
  that the game then turns it into the stance is inferred from what followed. In one raid's log, with the first rule
  held off: all four drops RSR queued that had no target came back within 1.8 s; one more without a target, which RSR
  did not queue, stayed off; none of four with a target came back. Read from the code and the logs, not yet tried on
  a striking dummy.

The first build of this watch held only "Use tank stance" off; in its first raid the other two brought the stance
back.

So the watch does two things. It switches off the one thing the first two need, RSR's own switch for the stance action
(the tick in its Actions tab): `/rotation ToggleActions <action name> false`, and `true` to give it back. And on a tank
job it switches off "Allow action to be intercepted by the intercept system" for the stance action and its Release
action, so the player's press goes straight to the game and nothing is queued; RSR has no command for that, so the
plugin sets it on RSR's action object. That one is for good: RSR writes it to its settings file at its next save, the
plugin never switches it back on, also not with the watch off, and a tick put back by hand in RSR's Actions tab is
taken out again at the next login, job change or load of RSR while the watch is on.

In an alliance raid (the zone's `TerritoryIntendedUse` is 8, which all 18 of them share and no other duty has), on a
tank job, the plugin looks at the zone's other players every half second. While a living tank among them has a stance
(Iron Will, Defiance, Grit, Royal Guard; the status rows RSR itself counts), RSR's switch for the stance action is off;
when none has one any more, or the player leaves the raid, switches the watch off or the plugin unloads, it goes back
on. That is RSR's own rule with the alliance's tanks counted. The stance button on the hotbar still works during a
hold; RSR's own "Dispel / Stance / Positional" command does not. Like RSR the watch never drops a stance the player
already has, and it cannot tell whether the other tank is on the same enemy: when the alliances split up or each take
an add, the stance is the player's to press. RSR's automatic Provoke is left alone and now goes out without the
stance. An area change inside the raid empties the object table for a few seconds; the watch waits it out. A hold, the
release for want of another tank and a switch found off outside a hold are one line each in the local chat log; every
change is in the diagnostic log (`stance: hold, ...`, `stance: release (...)`).

The stance action's switch lives in RSR's memory. RSR writes it to its settings file whenever it saves, which it does
at every unload (a game exit, an RSR update), on its own settings commands and on changes in its window; a hold in
progress at that moment is written with it, and the other game window reads it if its RSR loads afterwards. What can
outlive a hold is contained like this:

- **Reading RSR's list.** The plugin reads the switch from RSR's list of the current rotation's actions
  (`RotationUpdater.CurrentRotationActions`, by reflection, found through RSR's live command handler). Every command
  is checked against it: a switch that did not follow is tried again and noted after three tries, and one that came
  back on in mid-hold is turned off again. If the list cannot be read after an RSR update, the commands go out on the
  plugin's own bookkeeping and a note says so.
- **A marker.** `stance-hold-<pid>-<job>.txt` (process id, process start time, job, action) is written in the config
  folder before the switch goes off and deleted once RSR shows it on again. A marker whose process is gone, or whose id
  belongs to a later launch, makes the plugin switch that job's action on the next time the player is on that job, also
  with the watch off. Logging out in mid-hold leaves the marker for the next login.
- **One look per load.** With the watch on, the stance action's switch is the plugin's: after every load of RSR, login
  and job change it looks once, and a switch found off outside a hold goes back on.

The settings checker on the Mac side reads the markers too and does not call a held switch a drift while its marker is
younger than two weeks; it lets the intercept switch of the stance buttons pass either way.

On by default. `/helper stance off` switches it off: no holds, and RSR's switches are left as they are from then on
(a hold still standing is undone first; the intercept switch stays off). `on` switches it back on, `/helper stance` shows the state; the setting lives in `stance.txt`
in the config folder, which every window reads again every five seconds, so the switch reaches the other window too. A
look that fails (a game table or the object list throwing) gives a hold up, leaves a note and keeps the rest running.
The decisions are in `StanceMachine.cs` behind an interface, so the tests run them against a stand-in for RSR.
(2026-11-29)

## The setup indicator

A character's look can rest on a handful of mods with their options and on a Customize+ profile, and one stray click in
either window changes it without anything saying so. So the plugin keeps one saved setup per character and shows in the
server info bar whether the live state still matches it:

| Entry | Meaning |
|---|---|
| `Setup OK` | everything below is as saved |
| `Setup changed` (orange) | something differs; the tooltip lists what, a click opens the window with the full list |
| `Setup ?` (amber) | a part could not be read, so it is not vouched for; the tooltip says which |
| `Setup ...` | from a login until the first look, and while a difference is waited out: nothing is called changed in the first 20 s after a login, a load of this plugin, or a load or unload of Penumbra or Customize+, since a difference then may only be a plugin still starting |

With "Name the template in the info bar" ticked in the window (on by default, kept in `setup-name.txt`, which every
game window follows) the entry is the name of the Customize+ template in use, cut to 28 characters, in place of the
words: in the bar's own colour for `Setup OK` and in orange for `Setup changed`. Until 2026-12-03 the words came
first (`Setup OK: <name>`); the colour already told the two apart, so they went at the user's request. The entry is
written again whenever its text or its colour changes (`SetupWatch.BarShown`): until 2026-12-04 only a change of text
counted, so a name stayed orange after a save and would have stayed plain after a change that left the name alone.
The words stay
where there is no name to show: with the switch off, with no template in use, and for `Setup ?` and `Setup ...`,
which never carry a name. It is the template (or templates, joined by "+") of the profile in use right now, so in
orange it can be another one than the saved setup's; with Customize+ switched off or its hooks failed there
is none to name. The name is shown and never compared, and renaming a template is no change. The tooltip says the
verdict in words and names the template in full.

A character without a saved setup has no entry. The setup is saved and forgotten in the window (`/helper`): "Save the
current state..." reads the state, asks first with the exact changes the save would keep, and writes what it showed;
"Forget..." asks too and deletes the saved setup and with it the entry. Neither has a command, on purpose: a command
is back on the chat line with one key and Enter, and a save repeated that way would overwrite the setup with whatever
had gone wrong, unasked. `/helper setup save` and `forget` answer with where to do it. `/helper setup` prints the
state, with every difference. A question is a small window of its own, shaped like the library's dialog, that opens
beside the mouse, not under it, and an answer counts only for the character it was asked about and for two minutes;
after that, and when the main window closes, is folded or shows another page, the question is dropped. Both windows are Dalamud's own
kind (`WindowSystem`), so Escape closes the one in focus when Dalamud's "Use Escape to close Dalamud windows" is on;
on the question that is a "no". Neither can be pinned, since a pinned window does not close on Escape.

The question is not the library's dialog, which is an ImGui modal, and the reason is in how ImGui keeps pop-ups (read
in Dalamud's ImGui, 1.88 with docking, `imgui.cpp` of goatcorp/gc-imgui `1.88-enhanced-abifix`; none of it seen in the
game). While any pop-up is in ImGui's stack, ImGui claims the mouse. A pop-up that has a window and is no longer drawn
loses the focus two frames later, and the hand-over of the focus closes it (`NewFrame`, `FocusWindow`,
`ClosePopupsOverWindow`); the mouse is free a frame after that. A pop-up that was opened and never drawn has no window
and is skipped by that close: it stays, at least for as long as no ImGui window has the focus, so a window that
closes between the open and the first draw would keep the mouse from the game. The library's dropdowns are
pop-ups too, but each is opened and drawn in the same call, so it always has a window. The setup is a file per character in the config
folder (`setup-<content id>.json`), and every window reads its own Penumbra and Customize+, so each window watches its
own character.

What is compared, every two seconds:

- **Penumbra**: whether it is loaded and switched on, which collection applies to the character, and in that collection
  every mod that is on with its priority and the option chosen in each group. Settings are read as they take effect,
  inherited ones and unlocked temporary ones included, through `GetCollectionForObject`, `GetAllModSettings`,
  `GetEnabledState` and `GetModList`. A mod's files are not looked at: a pack re-imported under the same folder with
  other content reads as unchanged.
- **Customize+**: whether it is loaded, whether a profile is on for the character and which, and every bone edit of
  that profile (position, rotation, scale and the rest, as `Profile.GetByUniqueId` hands them out, compared to four
  decimals). A bone counts by Customize+'s own test (`BoneTransform.IsEdited`): one it would neither apply nor keep in
  the template file is left out, and a child scale counts only on a bone that scales its children on its own, because
  a linked bone can carry a stale one in memory that is gone after a restart. Its "Default profile", which a player
  without a profile of its own gets and which `GetActiveProfileIdOnCharacter` does not report, is taken from its
  profile manager. Edits in its template editor count once they are saved there.
- **The leg gear rule** (next section), when the character has one switched on: the rule itself, and the profile's bone
  edits both under other leg gear and under the listed leg gear, so the verdict does not turn on which leg gear
  happens to be drawn.
- **Customize+'s switches**: "Enable Customize+" and "Root editing" (Settings tab; the second under "Advanced"), and
  whether it has disabled itself after a failed game hook (it then applies nothing while both switches look as
  before). "Root editing" changes nothing about the look, it only shows the Root rows in the editor; it is watched
  because a Root edit can only be made while it is on. Customize+ has no call for any of these, and its settings file
  is shared by every game window and written late, so they are read from its live objects, reached through its
  service container.

Glamourer and the game's own appearance data are not part of it. Two things another plugin can do are not seen either,
because neither call reports them: a temporary Customize+ profile put on the character (`GetActiveProfileIdOnCharacter`
skips temporary profiles), and temporary Penumbra settings held under another plugin's lock (`GetAllModSettings` shows
those only to the holder of the key). One arrangement of Customize+ profiles is judged by the wrong profile: a profile
that is assigned to the character and is also one of the two default profiles, beside a second profile assigned to the
same character; Customize+ applies the second, its call names the first.

A part that cannot be read is never passed as unchanged: it turns the entry to `Setup ?`, and a watch that could not
start at all leaves an attention note (source `Setup`). The call names and shapes are those of Penumbra 1.7.2.1 and
Customize+ 2.2.1.3, as are the names inside Customize+ (`_services`, `PluginConfiguration`, `ProfileManager` with its
`Profiles`, `HookingService`); after an update of either that renames one, the entry shows `Setup ?` with what failed. With only
Customize+'s inside out of reach the mods are still compared, and so is the profile as long as Customize+ names one
(when it names none, the default profile cannot be asked about). Every change of verdict goes to the diagnostic log
with its reasons (`setup: Changed: ...`), a difference waited out after a login included (`setup: Checking: ...`); once
per login a line says what the build can read (`setup: reads: ...`). What a look costs is logged too, since each one
asks Penumbra for the settings of every installed mod: the first look of a session on its own (`setup: first look took
N ms`; it pays for everything it touches being compiled, 131 and 60 ms on its first two runs), and every five minutes
the count, the mean with Penumbra's and Customize+'s share, and the longest with its time, to hold against that
minute's frame times (`setup: 150 look(s), mean ... (Penumbra ..., Customize+ ...), longest ... at 03:33:05`). Measured
on 2026-12-01 over 450 looks, on a Mac running two game windows: mean 1.8 to 3.0 ms, longest 15 to 50 ms. The
decisions and the wording are in `SetupWatch.cs` and tested. The reading in `SetupWatcher.cs` ran in the game on
2026-12-01: a save, then every mod and profile switched off and on again was reported within one look and matched
Customize+'s own log; the window's Save question (asked and declined) and the template name ran too. The windows as
Dalamud's own kind, and with them the Escape key, had not run yet when this was written.
(2026-12-01)

## Body by leg gear

Some leg gear is modelled with a shape of its own, and a Customize+ template that gives every other leg gear that same
shape then adds to it: under such gear the body comes out twice as changed, and a coat worn over it lets it show
through. So a character can have one rule: **a template of its Customize+ profile is ticked, except while one of the
listed leg models is drawn; then a second template is ticked in its place, or none.** A rule may name the same
template for both: it then stays ticked whatever the leg gear, and nothing is switched when the leg gear changes. The
template is ticked once, when the rule is loaded or a row was found wrong, and Customize+ answers that without saving
or telling anyone when the row is ticked already (`ProfileManager.EnableTemplate`, read on its main branch on
2026-12-02).

| Part | How |
|---|---|
| What is drawn | The model number of the leg gear on the player's body in the scene (`Human.Legs`), read every frame. It is what the game draws, so the item worn, a glamour and a change made by another plugin all count. |
| The switch | `Profile.EnableTemplateByUniqueId` and `Profile.DisableTemplateByUniqueId` (Customize+ IPC 6.2), which tick and untick one row of a profile; the row to tick goes first, so between the two calls a body is on and never none. Customize+ saves the profile, rebuilds the body and tells the plugins that sync it, as for a tick in its own window. |
| When | In the frame the leg model changes, and at every look of the setup watch (two seconds apart), which also puts back a row ticked by hand and retries a switch that failed. |
| Where | Only once a look has found the rule's profile in use with its templates in it, and never in Customize+'s default profile, which is put on every player without one of their own. |

The rule is in the window (`/helper`), on the "Body by leg gear" page. The window calls the listed leg gear
"2B-shaped leg gear", after the gear the rule was made for (the user's wording, 2026-12-02: "just so it's easier for me
to get what they mean"; `LegRules.Shape`); this text keeps "listed". The page has a switch with what the rule does
right now under it, a dropdown "Template under other leg gear" and one "Template under 2B-shaped leg gear" (the
templates of the profile in use, the one picked above among them, or "Nothing"), a card with the listed leg gear as
rows that name the item using each model, with arrows to move one up or down and a cross to take it out, the leg gear
drawn now with "Add" (it goes to the bottom of the list), and "Remove the rule", which has to be held for a second.
The order of the list is for the eye only: the rule treats the listed leg gear alike, and moving a row is no change to
the setup. Each dropdown changes its own slot and leaves the other as it is. Until 2026-12-02 the first one traded the
two templates when it picked the one of the second, which read as a swap nobody asked for once a rule could name one
template for both.

Templates that come in sets are switched with one press. A set is told by the ending in brackets of a template's name:
with "Tall with hips (x1.0)" and "Tall (x1.0)" in the rule, and "Tall with hips (x1.5)" and "Tall (x1.5)" in the same
profile, a "Template set" row appears above the two dropdowns, with one chip for each ending and the one in use
filled. A press puts both templates of that set in place, and the rows the rule lets go of are unticked as after any
other pick.

- **A set is the same two names, whatever the dropdowns hold.** The rule remembers the two templates the sets are
  named after (`FamilyTemplate`, `FamilyListed` in its file). Every chip puts the template named like the first under
  other leg gear and the one named like the second under listed leg gear, also when the dropdowns hold the same two the
  other way round, one of them for both, or endings that differ. In such a state no chip is filled, and a press puts a
  set back. Until 2026-12-02 a chip traded each slot's template for its namesake, so templates swapped by hand stayed
  swapped through every set (the user: "no way do i want the opposite ... i was expecting pressing the chips to
  correct me").
- **Which names.** A new rule takes its own templates as soon as their names lead to sets. After that the memory moves
  to the set a chip puts in place (the same names), to templates of other names picked in the dropdowns, or by hand:
  while the dropdowns hold other names, or the same in another arrangement, a row "Change what the set chips do"
  appears under the chips, says what every chip puts where now and what it would after, and has to be held. The two
  templates are kept by id, so renaming them changes nothing, and their names without the endings are kept beside
  them (`FamilyName`, `FamilyListedName`): once the two themselves are deleted, any set of those names in the profile
  stands in. With no
  namesake left, or names that no longer lead to sets, the rule's own names serve. A rule file without the memory
  takes the rule's own templates at its first change, so one that holds the pair the other way round keeps it that way;
  the way out is to pick the two in the dropdowns as they are meant and hold the row.
- **What is offered.** An ending is offered only when the profile holds exactly one template of that name for each of
  the two, and two different ones; for one template named for both, its namesake, again for both; for one template with
  nothing beside it, its namesake alone.
- **A template without any edit** (by Customize+'s own test for a bone it applies) that is no member of a set is a
  choice by itself, before the sets, under its own name: the rule names it for both kinds of leg gear, so it stays
  ticked and nothing is switched, which shows the body as the game makes it. A rule that names it with nothing beside
  it (the form until 2026-12-02, which unticked and ticked it at every change between the two kinds of leg gear) is
  shown as this choice and is rewritten by a press on its chip or by the way back; to a saved setup the two forms are
  two rules. Two such templates of one name are not offered, and none is while no template of the profile has an edit.
- **Marked sets.** A right-click on a set's chip marks it, and another takes the mark off; a marked chip carries a
  star. While sets of the list are marked, the two arrows keep to them: each goes to the next marked set that way and
  on round the list, so one arrow passes through them all without the cursor moving; with one marked set both arrows
  go to it, and they rest while it is in use. Without a mark the arrows go round the whole list (below). The marks
  are the sets' labels in the character's rule file (`Marked` in `legs-<content id>.json`), so they last and belong
  to that character. A
  mark changes no template and is no difference to a saved setup; it stays through set presses, the way back, the
  dropdowns (also into another profile and back), the switch and the gear list, and a mark whose set has left the
  profile is passed over and counts again when the set is back. An older build that writes the rule drops the marks. The row's text says what a press, a right-click and the arrows do as things stand
  (`LegRules.SetsHint`). The player's request of 2026-12-05, design left to me: a right-click because a chip's press
  is taken, and round the list because that is what lets one arrow do it all. Tested by rule (`LegRuleTests.cs`) and
  in a run of 4,000 marks, arrows and presses on a profile in memory (`LegRuleProfileTests.cs`); one independent
  review, no blocker. Not seen in the game when this was written: the right-click and the star above all.
- **Arrows and the way back.** Two arrows step one choice down or up the list and go round at either end: up from
  the last choice is the first, down from the first is the last (the player's wish of 2026-12-05; until then they
  stopped at the ends). They rest while no chip is filled and while the list has one choice, and a resting arrow
  has no tooltip. An arrow's tooltip says where its press goes, "Round to the first choice" at the end of the list
  (`LegRules.Arrow`). Not seen in the game when this was written: the round at the ends. "Back
  to ..." trades the templates for the ones in use before the last change (`BeforeTemplate`, `BeforeListed`), so the
  same spot pressed again goes back and forth between two choices; the button keeps one width for a given list.

The memory fields are hints: text that is no template id is dropped from the id fields when the file is read, and none
of them is part of what a saved setup compares, though a saved setup's copy of the rule carries them. A press made while the rule is
switched off changes which templates the rule names and no row: the ones it named before stay as they are ticked, and
are unticked at the first look after the rule is switched on, also when the user ticked one of them by hand in the
meantime. Until 2026-12-02 they stayed ticked beside the new ones.

What the tests cover: the decisions are in `LegRule.cs`, and `LegRuleProfileTests.cs` carries them out on a profile
kept in memory with the functions the watcher calls (a press stores the rule, and the look that follows switches the
rows and unticks what the rule let go of; the tests also leave that look out, so that several presses pile up before
one). After every press of a chip, an arrow, the way back, a dropdown or that held row, with the rule switched off and
on and the leg gear changing in between, the ticked rows are exactly the template that `LegRules.Choices`, which fills
the two dropdowns, gives for the leg gear drawn. The sets keep their arrangement unless a name from outside them is
picked or the row is held, also when the remembered set is deleted. A run of 6,000 random steps over two families of
names checks both. Not run there: the drawing of the window, the watcher's own path (`SetupWatcher.cs`: its calls to
Customize+, a call that fails, a look that cannot read the leg gear). Those run only in the game, where each look
reads the rows back and says so when they are not as the rule wants them.

Seen in the game: the set dropdown that came before the chips (2026-12-01); the chips, the arrows and the way back over
120 changes, every template let go of unticked (2026-12-02); a rule that names one template for both, ten of them set
without a fault line and no call made at a change to listed leg gear; and, after the sets became fixed names, a chip
putting the pair back three times from one template held in both dropdowns (both 2026-12-02, from the diagnostic
log). Not seen when this was written: how the row of chips draws, a chip putting right a pair held the other way
round, and the held row.

A rule made there starts switched off, so that one click cannot change how the character looks; the switch turns it
on, and off again without losing it (the rows then stay as they are ticked). A dropdown of a rule that is on swaps
rows: once the rule's own rows are as it wants them, the one it let go of is unticked. Left ticked it would stay in force
beside the new one, since Customize+ gives a bone that two ticked templates edit to the one lower in the profile's
list (`Armature.RebuildBoneTemplateBinding`, read in Customize+ 2.2.1.3). Apart from the removal, a change acts at
once and asks nothing: it shows in the info bar when a setup is saved, and nowhere when none is. The rule is a file per character in the config folder (`legs-<content id>.json`:
`On`, `Profile`, `Template`, `Listed`, `Models`, and the memory fields of the template sets), read again when it
changes on disk.

With a rule on, the setup indicator checks that the rule works, not that one template is in use:

- the saved setup holds the rule and both bodies (the bone edits under other leg gear and under the listed leg gear),
  and each look compares both, whichever is in use;
- a rule that changed, was switched off or was removed reads as `Setup changed`, like any other difference, until the
  setup is saved again; so does a setup saved before the rule existed, with a line that gives the size of both bodies;
- a row that is not as the rule wants it after the switch was asked for is said with the leg model and Customize+'s
  answer (`the leg gear rule did not take ...`); while no leg gear can be read, the rows must still be ticked as for
  one of the two bodies;
- a row the rule let go of that is still ticked when its rows are read back is said by name with Customize+'s answer
  (`the leg gear rule no longer names ...`), and unticking it is tried again at every look that carries the rule out;
- a rule that cannot be carried out (another profile in use, a template no longer in it, the default profile, no
  profile on, Customize+ not loaded) is said so: in the window ("Not carried out right now: ..."), and in the info bar as `Setup
  changed` when something else differs as well and as `Setup ?` when nothing does;
- the info bar names the ticked rows, as without a rule.

Limits: one rule per character. A rule that is switched off, removed or moved to another profile leaves its former
templates as they were last ticked. The rows a rule let go of while it was off are kept in memory only: after a reload
of the plugin, a restart of the game, a change of character or a change of the rule's file on disk in between, a
former template is still ticked beside the new one once the rule is on, and is unticked in Customize+ by hand. A
profile that several of one's own characters use (assigned to each, or Customize+'s profile for "any character you are
logged in with") is switched all the same, and the others then wear the body the last leg gear left. A switch reaches
other players a moment after the gear does, since the two travel apart. Two game windows that have the
same profile loaded each write its file from their own copy, so the ticks on disk are those of the last writer; the
next look after a start puts them right. The saved setup is format 2 since the rule; a file of format 1 is read as one
without a rule. The decisions and the wording are in `LegRule.cs` and `SetupWatch.cs` and tested. The reading and the
switch in `SetupWatcher.cs` ran in the game on 2026-12-01: over 17 minutes 30 leg changes were each switched in the
frame they came, every call answered with code 0, and Customize+'s own log shows the right tick and untick pair
within 50 ms of each of the 30; the setup saved before the rule read as changed with the two expected lines and as
`Setup OK` after a save, and switching the rule off and on in the window was reported and cleared. Model 0 was among
the leg models read (taken to be an empty slot). With
the rule a look costs what it did before (mean 1.5 to 2.0 ms). A paired player saw the body change at a switch
(2026-12-01). The swap of rows after a dropdown pick ran in the game that evening: over 31 changes of the
rule in the window, 22 rows were let go of, each unticked with code 0 and none left ticked. Not seen yet: the leg
model under a body piece that takes the leg slot, and a row that could not be let go of. Every switch asked for goes to the diagnostic log with
Customize+'s answer (`legs: model N drawn (listed), rows set for it (leg gear changed; code 0)`), as do the rule as
loaded, every change made in the window and every row let go of (`legs: template <id> unticked, the rule no longer
names it (code 0)`).
(2026-12-01)

## Job rankings

The "Job rankings" page lists the jobs by damage as [FF Logs](https://www.fflogs.com) has them, and an info bar entry
names the two best of each role. The numbers are in `job-ranks.json` in the plugin's config folder, and there are two
ways they get there: the plugin asks FF Logs' API with the player's own key, or the file is made by hand from the
site's statistics page. The window and the info bar follow the file either way: when the plugin loads, at every login,
when this window's own reading from FF Logs ends, and within five seconds of the file changing.

**With a key the plugin reads FF Logs itself.** At every login, when it loads on a character already in the game, and
when "Refresh" on the page is pressed. FF Logs' pages answer a program with a check for a human, which this plugin
does not answer; its API (v2) is made for programs and wants a client of the player's own:

1. Open <https://www.fflogs.com/api/clients/> and create a client. Name: `XIV Helper`, redirect URL:
   `http://localhost` (any other name does too; nothing here uses the redirect).
2. Put the client id on the first line of `fflogs-key.txt` in the plugin's config folder and the client secret on the
   second. FF Logs' ids are UUIDs (36 characters) and its secrets forty letters and digits, and the plugin takes the
   first word of each shape wherever it stands: labels, quotes, punctuation around a value, notes, a web address and
   the order of the two do not matter. An older key left in the file above the new one would be the one taken. Should
   FF Logs change those shapes, the first two lines that hold a word of 16 characters or more made of letters, digits,
   `-` and `_` are taken, the last such word of each.

The key is read from that file at each refresh. The token FF Logs gives for it is kept in memory only, and neither
reaches the log, the page or the rankings file (tested). The page says within five seconds whether the file holds a
key, and "Refresh" is greyed out with the reason while it does not.

**What is asked.** One opening question, then one question a boss:

- The opening question gets FF Logs' zones, its jobs and what the key has spent this hour. The tier is the newest zone
  that has a difficulty named "Savage" for eight players. That is not simply the newest zone with a savage difficulty:
  The Forked Tower has one for 48 players and the criterion and deep dungeons for four (FF Logs' list, 2026-12-03).
  So a new tier is followed without a new build, and the page names the tier it shows.
- For each boss of the tier, every job's leaderboard by aDPS: `characterRankings(specName: ..., metric: dps,
  difficulty: <savage>, partition: <the first default one>)`. `dps` is aDPS: for fights that are on both the `dps` and
  the `rdps` list the amount is the aDPS the other list gives and not the raw number, and the site's "Rank by aDPS"
  page for one job and boss showed the same first, middle and last amounts as the API (both checked 2026-12-03). The
  first default partition is the one of the JP, NA, EU and OC servers ("Standard Comps (7.5)"); the other two default
  ones hold the Chinese and Korean servers (the regions of their rows, the same day).
- A job FF Logs gives no list for on any boss is left out and named in the line under the button; it answers a job
  its leaderboards do not have with `Invalid class and spec specified.` (seen for a made-up job, 2026-12-03). A job
  it gives a list for on one boss and none on another ends the reading: the ranking would be made of half its bosses.
  A list with a row that has no amount above zero counts as no list, since part of a list would move its middle.

**The score.** A leaderboard's first page is a job's 100 best parses on that boss. The job's number for the boss is
the middle one of them (the median), measured against the best job's middle, which counts 100. The score in the list
is the average of that over the bosses the job is listed on, and "aDPS" is the average of the middles themselves. A
boss nobody is listed on counts for nothing, and the line under the tier's name says how many bosses count. A job no
boss lists is left out. In a tier's first weeks a job may have parses on some bosses only; its score is then the
average over those, and the "aDPS" column is left out for every job until each is listed on every boss that counts,
since averages over different bosses are no column to compare.

This ranks the jobs by what their best players do. It is not the statistics page's measure (a percentile of all
parses of two weeks), so the two can order the jobs differently: on 2026-12-03 the page had the Sage ahead of the
White Mage and the leaderboards the other way round. A job many people play has its 100 best parses drawn from more
of them, which should lift it a little against a job few play (how a top 100 behaves; not measured here).

**The allowance.** FF Logs counts a key's use by the hour: 1000 points, of which 250 may be leaderboard reads, for a
new key without a subscription (the API's own `rateLimitData`, 2026-12-03). A refresh is one read per job and boss,
105 for 21 jobs and five bosses (measured: one read, one point), so two fit in an hour. Four things keep to that:

- Before the first read the plugin compares what is left with what the refresh takes, and when it does not cover it
  nothing is read. That is no failure and gets no banner: the line under "Refresh" says "Not asked", how much is
  left, and the time of day from which the allowance is whole again (the minute after, so a press at that time is
  covered). Until the evening of 2026-12-03 it was said as a failure, which is how a reload looked in the game.
- A login within 30 minutes of the reading in the file does not ask again, so two game windows that log in together
  ask once. "Refresh" always asks.
- A reading that fails once the bosses are being read (a tier without parses yet, a boss that cannot be read, no
  answer in time) is not made again by a login in the next 30 minutes, in either window: FF Logs has counted reads by
  then, or may have. The page says so with the reason of that failure, and "Refresh" asks. A failure before that (no
  connection, the key, the opening question) has spent nothing and is tried again at the next login, and so is a
  refresh the allowance did not cover.
- One window reads at a time: it holds `job-ranks.lock` in the config folder open meanwhile. The other waits for it,
  up to two minutes, and then takes what the first made of it: its numbers, or the reason it failed. A press that
  waited does not read again for numbers that are seconds old; when the first came to nothing (it was unloaded, or
  failed before any read) the one that waited reads. The lock file stays in the folder, and its text is the time and
  the reason of the failure that is remembered, or nothing. A window that ends, however it ends, lets go of it with
  everything else it has open, so there is nothing to clear away. That one window's open file keeps the other out is
  how Windows shares files and how the tests see it on macOS. Under Wine it was tried outside the game on 2026-12-03:
  this code in two Windows processes on the launcher's Wine (11.17) with the game's own .NET runtime (10.0.14), in a
  Wine prefix of their own, against a stand-in for FF Logs. The second open is refused as a file in use
  (`IOException`, 0x80070020). Of two that pressed, and of two that logged in, while one was reading or a hundredth
  of a second apart, one read and the other waited and asked nothing; when the reading one was killed, the one that
  waited read within about a second. A move onto the rankings file while another process had it open was refused as
  no access (`UnauthorizedAccessException`, 0x80070005) and went through on a later try once that process closed it;
  held longer than the five tries, the reading failed with that reason, the old file stayed and no draft was left.
  Both game windows are served by one Wine server (one `wineserver` process and one server folder, seen with two
  windows open that day), which is what makes this hold between them.

An answer says what was spent before its own question. The second refresh of 2026-12-03 ended on an answer that said
84 reads were used, and a question twenty minutes later said 105; the first had ended 21 short in the same way. So the
line under the button adds the last boss's lists to what its answer says: every list FF Logs sent, also one that
could not be used. Whether a job it refuses with an error costs a read is not known, and that is not counted.

**When it fails.** The file is replaced only when the tier, every boss, every job's list and the scores were read;
otherwise it stays as it was, the page shows a banner with the reason and the time, and the numbers below are the
earlier ones. The banner goes when newer numbers are on the page, which is the other window's reading. The reasons are
worded for the player: the key was not accepted (`invalid_client`), the allowance when FF Logs itself refuses for it
(HTTP 429, with the time it is whole again), FF Logs' HTTP status with its message, a check for a human (not answered,
and not tried again), no answer within 40 seconds, FF Logs out of reach, an answer that is not what the API gives, or
numbers that could not be written. A token FF Logs no longer knows is asked for once more (it answers such a token with
HTTP 404). A window that reads the file in the moment it is replaced holds the replacing up; that is tried five times,
a tenth of a second apart (macOS, where the tests run, never refuses it; under Wine it was tried, see "One window reads
at a time" above). An unload in the middle ends the reading, lets the lock go and is no failure: the next login reads.

**What is kept of an answer.** The leaderboards name players. The plugin takes each parse's amount and counts the
regions for its log line, and nothing else of an answer is kept, logged or written (tested with a name in the fake
answers).

**The file by hand.** Without a key, or to show the statistics page's own numbers: open the statistics page in a
browser, set its filters, and run this in the browser's console. It puts the file's text on the clipboard; save that
as `job-ranks.json` in the plugin's config folder. With a key in place the next reading from the API replaces it.

```js
(() => {
  const text = e => e ? e.textContent.trim().replace(/\s+/g, ' ') : '';
  const number = e => Number(text(e).replace(/,/g, ''));
  const pick = key => text(document.getElementById(`filter-${key}-text`));
  const table = document.querySelector('table.summary-table');
  const max = [...table.querySelectorAll('thead th')].map(text).indexOf('Max');
  const jobs = [...table.querySelectorAll('tbody tr')].map(row => {
    const cells = [...row.querySelectorAll('td')];
    const job = { Job: text(cells[0]), Score: number(row.querySelector('td.primary')) };
    if (max >= 0 && number(cells[max]) > 0) job.Max = number(cells[max]);
    return job;
  });
  if (!jobs.length || jobs.some(job => !job.Job || !(job.Score > 0)))
    throw new Error('the table did not read as expected; nothing was copied');
  const metric = text(document.querySelector('#dps-type-selector a.selected')).replace('Rank by ', '');
  const view = [metric, ...['boss', 'dataset', 'sample', 'region', 'aggregate'].map(pick)].filter(Boolean).join(', ');
  copy(JSON.stringify({
    Version: 1, Source: location.href, Title: `${text(document.querySelector('.zone-name'))} (${pick('difficulty')})`,
    View: view, Read: new Date().toISOString(), Jobs: jobs,
  }, null, 2));
})()
```

The numbers are the page's own. "Score" is the column the page sorts by: with "All Percentiles" chosen that is the
75th percentile, the upper edge of each job's box in the chart (read in the page's script, 2026-12-02). "Max" is the
page's highest number for the job and may be left out. `View` holds the filters as the page words them and `Read` the
moment of the reading, in UTC (a time without `Z` or an offset is taken as this computer's own). The script stops
without copying anything when a job has no name or no score above zero, so a page laid out differently does not give a
file of zeros. It ran on the live page on 2026-12-02, and the plugin's own code read what it made. The file looks like
this (numbers made up); one from the API has `Dps` in place of `Max`:

```json
{
  "Version": 1,
  "Source": "https://www.fflogs.com/zone/statistics/73?class=Any&dpstype=pdps",
  "Title": "AAC Heavyweight (Savage)",
  "View": "aDPS, All Bosses, All Percentiles, Over a Range of 2 Weeks",
  "Read": "2026-12-02T15:40:26.253Z",
  "Jobs": [
    { "Job": "Viper", "Score": 90.5, "Max": 95.25 },
    { "Job": "Dark Knight", "Score": 60.75 }
  ]
}
```

A file that cannot be trusted is not used at all, and the page says why: no jobs, no time of reading, a job named
twice or not at all, a job without a score, no format number or another one. Half a list would rank the wrong jobs
first. While the file cannot be read it is read again every five seconds, also when its time on disk has not moved (a
file caught half written), and the reason goes to the log once.

**The page.** "Best of each role" names the first two DPS, tanks and healers. "All jobs" is the whole list from the
highest score down: the place among all jobs, the job, its role with its place in the role, the score, and the aDPS (a
reading from the API) or the max (one by hand). "Where the numbers are from" gives the tier with what was read of it,
when it was read in everyday words ("Today at 12:00 AM", "Yesterday at 11:40 PM", "Nov 28 at 9:15 PM" with its age),
the "Refresh" button with how this window's last reading went ("Read today at 5:59 PM: 21 jobs on 5 bosses of ...; 137
of this hour's 250 leaderboard reads are used."), and a button that opens the site's own aDPS rankings of the tier in
the computer's browser (only a web address is handed over). That line is said over the reading's own numbers: once
others are on the page (the other window's reading, a file put there by hand) it says when FF Logs is asked instead,
and without a key it says why FF Logs cannot be asked, whatever went before. A reading of fourteen days or more gets a
warning. "Info bar" holds the entry's switch and its style.

**The explanation.** Under "All jobs" a card "How the score is worked out" opens and closes by a press on its header
and is closed when the plugin loads (the player's request of 2026-12-05: a step by step explanation to expand and
collapse, "as detailed as possible" with examples, the form left to me; a card on the page so that it stays beside the
list it explains, and the library's own collapsible card). A dropdown picks the job the examples are shown for, the
best one first. Then, each with that job's own numbers of the reading:

1. what FF Logs lists (the bosses with parses, the leaderboard);
2. the middle of the job's list on each boss, as a table (parses, highest, the two around the middle, the middle,
   lowest) and one sentence a boss ("the 50th highest is ... and the 51st is ...; halfway between them: ...");
3. the percent against the best job on each boss, as a table and a sentence ("46,052.9 ÷ 46,439.4 (Samurai) × 100 =
   99.17", or that the job has the highest middle number there and counts 100);
4. the sum that gives the Score, ending in the very number the list shows, with "That is the ... under Score in the
   list above";
5. the sum that gives the aDPS, with "Rounded, that is the ... under aDPS in the list above";
6. the job's place among all jobs and in its role.

After the steps: what "parse", "aDPS", the other three measures and "middle" mean (the measures as FF Logs' own guide
defines them, read 2026-12-05), and four things to know (fewer than 100 parses, a boss without a parse of the job,
rounded numbers, no names kept). Amounts are shown with one decimal here, so that a sum checked on a calculator comes
out; where the rounded parts of a sum still give another result than the one shown, a line under the sum says what
they give by hand and that the plugin adds the unrounded ones. The words are in `Ranks/RanksExplain.cs`, the drawing in
`DrawRanksHow`.

For this a reading keeps what its scores were made of: `Bosses` in `job-ranks.json`, per boss and job the count of
parses, the highest and the lowest amount, the two around the middle and the middle (`Fflogs.Detail`). Amounts only,
as before. The part is optional and can only cost the explanation, never the list: a file by hand has none, an older
build reads a file with it and ignores it, and a part that is damaged (a number missing, out of order or of the wrong
kind, a boss without jobs, a middle that is not halfway between the two around it, a job twice on a boss) is dropped
when the file is read (`LenientBosses`, `JobRanks.FromJson`). Without the part, or with one that names none of the
list's jobs, the card shows a made-up example and says so, with where real numbers come from: "Refresh" with a key, a
reading the plugin makes itself without one. Numbers by boss that do not give the list's score or aDPS (a file put
together from two readings) get a warning under the sum. With one boss counted there is no sum: the sentence gives the
boss's number, and where that reads otherwise alone (a score exactly on a half), the unrounded number and what the
list rounds it to.

Tested (`RanksExplainTests.cs`): hand-worked lists; in 300 random sets of leaderboards every job's numbers by boss give
the score and the aDPS of the list through the file, and the two sums end in the numbers the list shows; the sentences
for one parse, two, an odd and an even count, the best job, a job level with it and a boss without a parse; 29 kinds
of damage to the part; the by-hand line, also worked out apart from the code's own arithmetic in the random run; a
score and a damage exactly on a half; the made-up example. 62 deliberate breaks of the code were run against the tests
on a copy and each fails one now (eight did not at first and got a test). Two independent reviews: the first found a
blocker (a part of the wrong kind took the list down) and rounding that could show two numbers for one, the second
none; the points of both are in. Checked against FF Logs on 2026-12-05 with one real reading by this code outside the game: 21 jobs on 5 bosses, 100
parses each, every job's numbers by boss gave the score and the aDPS the game's own file of an hour before held, and
that reading was then put in place as the file. Not seen in the game when this was written: the card itself.

**The info bar entry.** `D:VPR|BLM, T:DRK|PLD, H:SGE|WHM`: for DPS, tanks and healers the best job, then the second.
The other style drops the letters and colours each pair by its role, red for DPS, blue for tanks and green for healers
(UIColor rows 539, 526 and 570, each one colour on every theme): `VPR|BLM DRK|PLD SGE|WHM`, eight characters shorter.
A role with one job names one, a role with none is left out, and without any job of the game there is no entry. The
tooltip names the tier and says when it was read in the same words; the log keeps the date and time in full. A click
opens the window on the page. The switch and the style are kept in `settings.json` (`RanksInBar`, `RanksBar`), so
every game window follows.

Jobs are matched by name however it is spaced ("Dark Knight", "DarkKnight"). Roles and three-letter names come from
the game's own job table, read in English whatever the client's language, so a job the file names and the game does
not list is shown without a role and counts for none. Jobs of one score keep the file's order.

**Where the code is, and what was checked.** The ranking, the entry's text and the checks on the file are in
`JobRanks.cs` (tested: one test makes 400 random lists and compares the entry, the window's lines and every row's
place with places worked out from the scores alone). `RanksReader.cs` follows the file and says what the entry is
(tested on files in a folder: a file that turns up, changes, breaks, is mended or goes, a login, the switch and the
style, and a run of 300 random states). `Fflogs.cs` holds what is asked and what is made of the answers (tested on FF
Logs' own opening answer of 2026-12-03 cut down to thirteen zones, on answers with errors, and on 300 random sets of
leaderboards against scores worked out in the test). `FflogsClient.cs` sends the questions and `RanksRefresher.cs`
runs a reading; both are tested against a stand-in for FF Logs that takes only the right key, token, measure,
difficulty and partition: 40 random sets of leaderboards end in the file and the info bar entry they give, one set
worked out on paper ends in the scores worked out, and the cases above (no key, a wrong one, the allowance, each kind
of failure at the opening question and at a boss, a job without a list on every boss or on one, the login gap, a
failure that is remembered and one that is not, two windows (the second
waits and takes the first's numbers or its failure, reads when the first came to nothing, and gives up when its
patience is over), a lock file left behind, an unload) each leave the file and the folder as they should. The page's
lines (the banner, the line under the button, what is said without a key and over newer numbers) are made in
`RanksRefresher.cs` and tested there; the drawing itself is not. Breaking the code one way at a time (123 ways)
was noticed by the tests every time.

The plugin's own code read the real service outside the game twice on 2026-12-03, into a scratch folder: ten and seven
seconds, 2100 parses a boss, the same order of the jobs both times (`D:SAM|VPR, T:DRK|PLD, H:WHM|SGE`), and a login
right after the second asked nothing. `RanksWatcher.cs` (the game's job table, the login, the look at the file the
moment a reading ends, the entry itself, and Dalamud's own way of connecting for the requests) and the drawing of the
page run only in the game. The file route ran in the game on 2026-12-03 (diagnostic log): the entry in both styles,
its switch off and on, and clicks on it. The reading from the API ran in the game that evening, in two windows (their
diagnostic logs): a login read the tier in six seconds and the entry changed with it, the other window's login eight
minutes later asked nothing, a press of "Refresh" read again in five seconds, and the other window showed those
numbers two seconds after. The reads FF Logs said were used went 0, 105 and 210, and the numbers were those read
outside the game. Two windows asking in the same seconds were not tried in the game (under Wine outside it they
were, see "One window reads at a time" above). A reload at 8:49 PM and a press at 8:51 PM, with 40 of the hour's
reads left, each ended after the opening question and spent nothing; both were shown as failures, which was changed
that evening. The change ran in the game at 9:12 PM: a reload's reading and one press used 210 reads, and two more
presses were each not asked, with the line under the button naming 10:12 PM and no banner (diagnostic log and
screenshots). The page was checked against four screenshots of that evening (the banner of before, the three cards,
the table, the "Refresh" row, the info bar's settings, the entry in the info bar in role colours) and is drawn as
meant.

Each load of the file, each change of the entry's text, its hiding and each click goes to the diagnostic log (`ranks:
21 jobs read on 3 Dec 2026, 17:59 (login); bar D:SAM|VPR, ...`), and so does each step of a reading (`ranks api:
started (login)`, the tier with the allowance, a line a boss with its parses, time, size and regions, and how it
ended). (2026-12-03)

## Seal Rock

A page for one goal: the Field Commander's Coat, the reward of the achievement "Between a Rock and a Hard Place V"
(100 Seal Rock wins, whichever Grand Company they are won with). It says when Seal Rock is the day's Frontline map
and how many wins the achievement has. Everything is on the page: no info bar entry, no chat line, no standing note
(the player's choice, 2026-12-04). The page is meant to go once the coat is there: take `SealRockPage` out of
`SettingsFile.Pages` with its case in `HelperWindow`, and the `Pvp` folder with its tests and its wiring in
`Plugin.cs`; a saved page order that still names the page is read without it.

**The schedule is the game's own.** The Duty Finder offers one Frontline map a day and the player cannot pick it. The
game's tables hold the schedule (read on 2026-12-04): each Frontline duty in `ContentFinderCondition` points at a row
of `ContentCloseCycle`, and those rows count one-day slots from 2018-01-27 15:00 UTC (1517065200), eight to a round,
with a flag for each slot the duty is open in. Seal Rock has slots 0 and 4, The Fields of Glory slot 1, Onsal Hakair
2 and 6, Worqor Chirteh 3 and 7, The Borderland Ruins (Secure) slot 5. So the map changes every day at 15:00 UTC
(11:00 PM in the Philippines), Seal Rock comes every fourth day, and the day after it belongs to The Fields of Glory
and The Borderland Ruins in turns. `SealRock.cs` carries that round and the epoch as constants. The Frontline
matches in the plugin's diagnostic logs fit it. They fall on seven of the game's days, each beginning at 11:00 PM in
the Philippines (2026): The Fields of Glory on the day from Nov 26, Onsal Hakair from Nov 27, Worqor Chirteh from
Nov 28, Seal Rock from Nov 29, Onsal Hakair from Dec 1, Worqor Chirteh from Dec 2, Seal Rock from Dec 3. The
Borderland Ruins has not been entered yet; its next day by the table starts on Dec 8 at 11:00 PM. Earlier the same afternoon the page had
a round of four days, taken from those matches alone, which gave the Borderland Ruins' days to The Fields of
Glory. The community wiki's formula for the day's map has the same round one day early (its edit of 2026-04-28, read
on 2026-12-04). A patch can change the tables: read them again after one that touches Frontline.

**The page.** "Frontline" card: "Seal Rock" with "On now" and "Until today at 11:00 PM, 9 hours left." or "In 2 days
13 hours" and "Starts on Dec 7 at 11:00 PM."; "After that", the start of the Seal Rock day after; "Schedule
check", the last match entered and whether its map was the schedule's (until 2026-12-04 "Last match entered", whose
line the player could not make sense of). "The coming days": today's map and the next eight changes, a whole round. "Field Commander's Coat": "Seal
Rock wins" ("37 of 100", "63 to go. Read today at 9:05 PM."), "At your record" (how many more matches the PvP
profile's share of first places over every Frontline map comes to; only with thirty matches or more on record), and
"Refresh".

**The count is the achievement's own progress.** The plugin asks the game for it as the Achievements window does
(`Achievement.RequestAchievementProgress`): the first time the page is on screen after a login or a load of the
plugin, the next time it is on screen after a Seal Rock match was left, and at a press on "Refresh". Never with the
page closed, never while a zone loads, not in the first ten seconds of a login, and at least five seconds apart. The
game keeps one slot for such answers and its Achievements window uses it too. Read in the game's code on 2026-12-04:
the request marks the slot as waiting before it returns, and the answer writes the achievement's number, the count
and the goal together and marks the slot loaded. So an answer is taken only once the slot was seen waiting, and only
if it names this achievement (`SealRockAsk.cs`). A question without an answer after fifteen seconds is asked once
more, and after the second the page says "The game did not answer; Refresh asks again." A call this game build does
not have is said on the page and not tried again in that session. When the game's list of finished achievements is
loaded and has this one, the page says it is done whatever the progress answer holds. The count and the record are
dropped at logout: they are a character's own, and the record is not read in the first ten seconds of a login.

**The schedule is checked against the matches entered.** Each Frontline zone the player enters is held against the
schedule and kept in `frontline-seen.txt` in the config folder: the last match, and the last one the schedule did not
have (a time and a zone number, nothing of the character). A match entered between five minutes before a daily
change and thirty minutes after it is left out: one that began before the change is still entered after it (a
rejoin, a place in a running match). A match the schedule did not have stays until a build whose schedule has it,
and while there is one the page opens with "The game ran ... where this schedule has ..., so the times here are not
to be trusted until the plugin is updated." Both game windows write the file; each takes what is newer in it when
its page comes on screen and before it writes.

Every question, answer, press and entered map goes to the diagnostic log (`sealrock:` and `frontline:` lines).

**Checked.** The schedule, the words, the file and the asking are in `SealRock.cs` and `SealRockAsk.cs` (tested: the
seven logged days, the table's slots over 4,000 days, the turn of the year, zones other than this computer's and
one with summer time, and the asking through logins, presses, a match, answers that are old or about another
achievement, and a game that does not answer). 43 deliberate breakages of that code, of the page order's rule and of the button's rule by job,
one at a time, each failed a test. An independent review read the change before the first commit; from it came the half
hour after the daily change, the hour of the change in zones with summer time, the wait after a login, the second
question and the wording of three lines. Ran in the game on 2026-12-04 (diagnostic log): the count came with the first look at the page, a tenth of a second
after the question; two presses on "Refresh" a second apart were each answered, the second question held back until
five seconds after the first; the PvP profile's record was read. Not seen there yet: a Frontline match held against
the schedule, and the estimate row, which needs thirty matches on record. Not known: what the game answers for an achievement that is already done, and whether a question
asked while the Achievements window shows another achievement's progress disturbs that window.
