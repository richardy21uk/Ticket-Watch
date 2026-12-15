# Changelog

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
