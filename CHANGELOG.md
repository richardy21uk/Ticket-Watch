# Changelog

## 3.6.0

- **TicketWatch speaks your language.** Every window, menu, notification and phone/Discord alert is now available in the same 22 languages it reads: English, German, French, Spanish, Portuguese, Italian, Polish, Dutch, Russian, Ukrainian, Turkish, Czech, Swedish, Danish, Norwegian, Finnish, Japanese, Korean, Chinese (Simplified and Traditional), Vietnamese, Thai and Arabic. It follows your Windows language; change it in Settings > Install & app > Language. Arabic windows read right to left. Days and dates use your language too.
- Translations are new; improvements are welcome as a pull request to `src/lang/<language>.txt`.
- The log stays in English, so it reads the same for everyone when reporting a problem.

## 3.5.2

- **More languages.** Support pages are now read in 22 languages: English, German, French, Spanish, Portuguese, Italian, Polish, Dutch, plus Russian, Ukrainian, Turkish, Czech, Swedish, Danish, Norwegian, Finnish, Japanese, Korean, Chinese (Simplified and Traditional), Vietnamese, Thai and Arabic. That covers status words, closed/resolved, "... ago" times and today/yesterday, dates, column headings and error banners.
- Fixed: on pages in languages other than the original 8, a "3 hours ago"-style time could have looked like a new reply every time it ticked over. On Japanese, Chinese and Thai pages, a ticket's title (written without spaces) could be passed over for a short label.
- Fixed: a small memory leak each time the tray menu showed a closed ticket. `build.cmd` now tells the Windows compiler the source is UTF-8, so non-English words are built correctly.
- **Closed tickets:** when every ticket on a watched page is Closed, Resolved or Solved, TicketWatch offers to stop watching it: a **Stop watching** button on the notification, and "... is closed - stop watching?" at the top of the tray menu (with **Keep watching** to stop asking). It always asks before removing anything, and asks again if the ticket reopens and closes later.
- When a ticket is quietly renamed after an update, its history moves to the new name too, so Ticket history shows one timeline instead of two.

## 3.5.1

- Fixed: on a page with one ticket, TicketWatch could take the site's error banner (Steam's "An error occurred... Try Again") as the ticket's name, and count page furniture as ticket details. A ticket's row now stops at a real row, before headings and column titles, and error banners are never used. Tickets named wrongly by 3.5.0 get their proper name back quietly, with no false alert.
- Fixed: a harmless error logged when the old copy closed during an update.
- Notifications with buttons: if Windows hasn't registered the Start menu shortcut yet (right after installing or updating), TicketWatch tries again a couple of minutes later instead of using tray balloons until restart.

## 3.5.0

- **New replies and updates.** TicketWatch now also alerts you when a ticket gets a new reply or update while its status stays the same. It notices a changed last-updated date or reply count, and a "... ago" time that jumps back (for example from "1 week ago" to "2 hours ago"). You can turn this off in Settings > Alerts.
- **Better ticket names.** Tickets without a ticket number are named by their title (for example a Steam request's subject) instead of a short label like "Steam Support". Watches set up before 3.5 switch over quietly, with no false alert.
- **One-click updates.** When an update is out, click the notification (or Update in the tray menu, or Settings > Install & app > Check now). TicketWatch downloads it from GitHub, checks it against the release's SHA-256 checksum and version number, swaps it in and restarts.
- **Notifications with buttons** (installed copy): Open ticket and Open in browser on changes, Sign in when you're signed out, Update now for updates. They stay in Windows' notification centre, and each "no change" notification replaces the last one. Switch back to classic tray balloons in Settings > Alerts.
- **Main window restyled** to match the Settings window.
- Settings > Phone & Discord: **Clear** buttons beside each address, token and key, and Ctrl+A now works in the hidden boxes, so details can be removed reliably.
- The log now records each check's result and no longer notes a muted sound after every check during quiet hours. Versions now show all three numbers (3.5.0).

## 3.4.2

Fixes from a full review:

- **Test > Simulate a status change** no longer leaves the orange "!" icon on: it goes back after 20 seconds. A real change's orange "!" now also clears once you've opened the tray menu and seen the statuses, not only when you open the window.
- **Check now** always responds: when checking is paused it offers to resume, when nothing is watched it opens the window, and when a check is already running it says so.
- A ticket added (or Check now pressed) while a check is running is now checked straight after it, instead of waiting for the next scheduled check.
- When a signed-out or unreachable page works again you get a "back to normal" notification, and a phone/Discord message if problems are sent there.
- Turning off Pause checking in Settings now checks straight away, like the tray menu does.
- Renaming a watched ticket keeps its history together.
- Quiet hours with the same start and end time are caught when saving.
- The main window opens at a size that fits smaller or scaled screens.

## 3.4.1

- Settings pages now scroll, so everything below the window's edge (volume, quiet hours, your own sound, and more on other pages) can be reached. The window also opens taller when the screen has room.

## 3.4.0

- **New Settings window.** Pages down the left (Tickets, Checking, Alerts, Phone & Discord, Install & app, History) and one setting per row with a switch or control on the right, in light or dark. Fixes the sound lists and volume slider that weren't showing, and the "Phone _Discord" tab name.
- **Install on this PC** (offered the first time you run TicketWatch, or in Settings > Install & app): copies TicketWatch to `%LOCALAPPDATA%\Programs\TicketWatch`, adds a Start menu shortcut (and a desktop one if you like), and lists it in Windows Settings > Apps so it can be uninstalled from there. No admin rights needed. Running a newer download offers to update the installed copy.
- **Always show the icon in the system tray** (on by default): keeps the TicketWatch icon next to the clock instead of under the ^ arrow on Windows 11.
- Starting TicketWatch while it's already running now offers to close the running copy and start the new one (handy for updates).

## 3.3.0

- **Vary the check time** (Settings > General, on by default): each check comes up to 2 minutes earlier or later than the set interval (at most 20% of it), so checks aren't robotically regular.
- **Don't check while a full-screen game or app is running** (on by default): scheduled checks wait, then run as soon as you leave full screen. Covers exclusive full screen, borderless full-screen windows and presentation mode. "Check now" always runs straight away. The tray menu shows "Next check: after the full-screen app closes" while waiting.
- **Lighter checks** (on by default): the background browser skips images, fonts and video, so each check downloads less. Falls back to normal loading if the WebView2 version doesn't support it.
- GitHub build updated to Node.js 24 actions (upload-artifact v6, attest-build-provenance v3).

## 3.2
- The clock now shows the local time where each company's support team works, by region: Blizzard (Cork / Austin), EA (Galway / Austin), Ubisoft (Newcastle / Cary), Riot (Dublin / Los Angeles), Activision (El Segundo), Rockstar (New York); other sites show their HQ, labelled as such
- The region comes from the support site's address (e.g. eu.support.blizzard.com), otherwise from your PC's time zone
- Fixed: the window's clock always showed Blizzard; it now follows the site you're on

## 3.1
- 8 alert sounds (fog horn, ship's bell, klaxon, siren, alarm clock, gong, retro jingle, gentle chime) or your own .wav, with a volume setting; separate sounds for changes and every check
- Phone alerts via ntfy, Telegram and Pushover, alongside Discord
- Status words in German, French, Spanish, Portuguese, Italian, Polish and Dutch
- Settings window (Tickets, General, Alerts, Phone & Discord, History) replaces the pop-up boxes
- Ticket history: a status timeline per ticket (imported from the log on first run)
- "Report a detection problem": a privacy-safe page outline for GitHub issues, previewed before sharing
- Dark mode (follows Windows, or choose light/dark)
- Optional daily update check (off by default)
- Releases are built by GitHub Actions with a SHA-256 checksum and build-provenance attestation

## 3.0
- Works with any support site: built-in starting pages for 13 gaming support sites, generic status detection, and "Point at status" for anything else
- Watch several pages at once
- HQ clocks for the companies you watch
- Settings and saved statuses from 2.0 carry over (your ticket becomes the first watched page)

## 2.0
- Single-file Windows exe (was a PowerShell script)
- Test menu (simulate a change), quiet hours, wake-from-sleep check, retry after failure, daily Discord post, history capped at 1,000 lines

## 1.x
- PowerShell tray script for a Blizzard support ticket, with notifications, fog horn and Discord alerts
