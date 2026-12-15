# Changelog

## 3.3.0

- **Vary the check time** (Settings > General, on by default): each check comes up to 2 minutes earlier or later than the set interval (at most 20% of it), so checks aren't robotically regular.
- **Don't check while a full-screen game or app is running** (on by default): scheduled checks wait, then run as soon as you leave full screen. Covers exclusive full screen, borderless full-screen windows and presentation mode. "Check now" always runs straight away. The tray menu shows "Next check: after the full-screen app closes" while waiting.
- **Lighter checks** (on by default): the background browser skips images, fonts and video, so each check downloads less. Falls back to normal loading if the WebView2 version doesn't support it.
- `build.cmd private` builds a personal copy with your own built-in Discord details from `private\PrivateDefaults.cs` (git-ignored; a blank template is created the first time). `./build.sh private` now defaults to `./private` too.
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
