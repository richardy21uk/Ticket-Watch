# TicketWatch

**Get told the moment your game support ticket changes.** TicketWatch sits in the Windows system tray and checks your support tickets every 15 minutes. When a status changes it alerts you with a notification, a sound of your choice, and (optionally) a push to your phone through ntfy, Telegram, Pushover or Discord. No more refreshing the page.

Built for the tickets that matter: ban and suspension appeals, hacked-account recovery, missing purchases.

![TicketWatch window showing a Steam support ticket with status Open](docs/screenshots/main-window.png)

| Tray menu | Notification |
|---|---|
| ![TicketWatch tray menu with last and next check times and the support centre's local time](docs/screenshots/tray-menu.png) | ![Windows notification: TicketWatch is watching, Steam Support: Open](docs/screenshots/notification.png) |

## Works with

Built-in starting pages for:

| | | |
|---|---|---|
| Blizzard / Battle.net | Riot Games | Steam |
| Epic Games | EA | Rockstar Games |
| Ubisoft | Activision | Xbox / Microsoft |
| Bethesda | Bungie | Discord |
| Jagex | **Any other site** | |

There are no per-site page layouts to keep up to date. TicketWatch reads tickets in three ways:

1. **Status words.** It recognises statuses such as *Open*, *Awaiting your reply*, *Waiting for player* or *Solved* in 22 languages (including Russian, Turkish, Japanese, Korean, Chinese and Arabic), and pairs each with its ticket number (`EU107708348`, `#1234567`, `HT-ABCD-1234-EF56`, `253361987`) or title.
2. **Ticket numbers.** Where a site's ticket-number format is known (e.g. Blizzard), it also reads each numbered row.
3. **Point at status.** If a page is unusual, you click the status on the page once and TicketWatch watches that spot. This works on any website and in any language.

You can watch several pages at once, e.g. a Blizzard appeal and a Steam refund.

## Features

- Tray icon shows the state at a glance: blue (watching), orange (changed), red (signed out), grey (paused)
- Windows notifications, plus **8 alert sounds** (fog horn, ship's bell, klaxon, siren, alarm clock, gong, retro jingle, gentle chime) or your own `.wav`, with a volume setting and quiet hours
- **Phone alerts** via ntfy (free), Telegram, Pushover or Discord: urgent for changes and problems, quiet for every-check and daily "still watching" posts
- **Ticket history**: each ticket's status timeline, e.g. *Opened (first seen 3 Dec) → Answered (14 Dec 09:12)*
- **Settings window** (Tickets, General, Alerts, Phone & Discord, History) and **dark mode**
- Detects when a site signs you out and asks you to log in again
- Alerts on new replies and updates too, not only status changes
- Notifications with Open ticket / Open in browser buttons, and one-click updates checked against the release checksum
- Checks off-screen without taking focus, and by default **waits while a full-screen game is running**, then checks as soon as you leave it
- Light on the PC: the background browser skips images, fonts and video, and the check time varies slightly (up to 2 minutes) so it isn't robotically regular. All three are on by default and can be turned off in Settings
- Checks 1 minute after the PC wakes from sleep, and retries a failed check after 2 minutes
- Clock(s) showing the local time where each company's support team works, matched to your region (e.g. Blizzard EU tickets: Cork, Ireland; US: Austin, Texas), or its HQ where no support centre is known
- **Report a detection problem**: makes a privacy-safe outline of a page for a GitHub issue. You see it before anything is shared.
- Optional update check (off by default)
- One small `.exe`. Run it straight from your download, or let it **install itself** (no admin rights) with a Start menu shortcut, start with Windows and keep its icon visible in the tray. Uninstall from Settings or Windows Settings > Apps. Needs Windows 10/11 (.NET Framework 4.8 and Edge WebView2 are built in)

## Install

1. Download `TicketWatch.exe` from [Releases](https://github.com/richardy21uk/Ticket-Watch/releases) and put it somewhere permanent (e.g. `Documents\TicketWatch`).
2. Optionally, check the download (see *Verify your download* below).
3. Run it. Windows SmartScreen may say "Windows protected your PC" because the exe isn't code-signed. Click **More info > Run anyway**.
4. On first run it downloads Microsoft's WebView2 SDK (`Microsoft.Web.WebView2`) from nuget.org into `%LOCALAPPDATA%\TicketWatch\lib`.
5. In the window: choose your site in **Go to**, log in, open your tickets list, then click **Watch this page** (or **Point at status**).
6. Close the window. TicketWatch keeps running in the tray. In **Settings > General**, tick *Start TicketWatch when I log in to Windows*.

For phone alerts, open **Settings > Phone & Discord**. The easiest option is ntfy: install the ntfy app, subscribe to a topic name only you know, and type the same name into TicketWatch.

## Verify your download

Release builds are made by [GitHub Actions](.github/workflows/build.yml) from the tagged commit. No one uploads them by hand. Each release lists the exe's SHA-256 checksum and carries a signed build-provenance attestation.

- **Checksum (PowerShell):** `(Get-FileHash .\TicketWatch.exe).Hash` must match the checksum in the release notes (capitals don't matter).
- **Provenance (GitHub CLI):** `gh attestation verify TicketWatch.exe -R richardy21uk/Ticket-Watch` confirms the file was built by this repository's workflow.

## Privacy and security

Please read this before trusting any tool with a login.

- **Your password goes to the support site, not to TicketWatch.** You log in on the real site inside an embedded Microsoft Edge (WebView2) browser. TicketWatch never reads, stores or sends form fields. It runs three short, readable scripts, only on pages you chose:
  - `src/grab.js` reads ticket statuses
  - `src/pick.js` is the click-to-pick helper
  - `src/outline.js` builds the problem report, and only when you click *Report it*
- **What's stored, locally only:**
  - `%LOCALAPPDATA%\TicketWatch\WebView2`: the browser profile (cookies and login sessions), the same as any browser. **Settings > General > Log out of all sites** deletes it.
  - `%APPDATA%\TicketWatch\settings.json`: watched page addresses, last-seen statuses and your settings, including any phone/Discord keys you enter.
  - `%APPDATA%\TicketWatch\ticket-history.json` and `history.log`: status history and a log (capped in size).
- **Network:**
  - the support pages you add (every 15 minutes by default)
  - nuget.org (WebView2 SDK, first run only)
  - the alert services you set up (ntfy / Telegram / Pushover / Discord), only when there's something to send
  - api.github.com once a day, only if you turn on the update check
  - nothing else: no analytics, telemetry or crash reporting
- **Problem reports are never sent automatically.** You see the full text and choose whether to copy it.
- **Be gentle with the sites.** The default 15-minute interval is lighter than refreshing by hand. Automated checking of your own account pages may still not be explicitly allowed by every site's terms, so it's your call.
- **Report a vulnerability:** see [SECURITY.md](SECURITY.md).

## Build from source

The build compiles against the .NET Framework 4.8 reference assemblies. WebView2 is loaded at run time, so no NuGet packages are needed to build.

**Linux/macOS with Mono** (used by the release workflow; `build.sh` is for these, not Windows):
```sh
./build.sh            # -> out/TicketWatch.exe
tests/run.sh          # C# unit tests + page-reader tests (needs Node for the jsdom tests)
```

**Windows, nothing to install:** double-click `build.cmd`. It uses the C# compiler that ships with the .NET Framework in Windows 10/11 and writes `out\TicketWatch.exe`.


**Windows with the .NET SDK or Visual Studio:**
```sh
dotnet build TicketWatch.csproj -c Release
```

The source is in `src/`:

| File | What it does |
|---|---|
| `App.cs` | Tray, checks, alerts, history recording |
| `MainWindow.cs` | The window, Go to, Watch this page, Point at status, Report |
| `SettingsWindow.cs` | The Settings window and the report preview |
| `Lang.cs`, `lang/*.txt` | The app's own text in 22 languages; follows Windows or the Settings choice; log stays English |
| `TicketParser.cs` | Status words, "... ago" times and error banners in 22 languages, ticket numbers, change detection (no Windows code; unit-tested) |
| `Sites.cs` | Site profiles: starting page, hint, ticket-number format, support centres and their time zones |
| `Notifier.cs` | ntfy / Telegram / Pushover / Discord messages |
| `History.cs` | Status timelines |
| `Sound.cs` | Alert sounds |
| `Theme.cs` | Light/dark |
| `Updates.cs` | Project link and the opt-in update check |
| `Infra.cs` | Settings, logging, WebView2 loading |
| `grab.js`, `pick.js`, `outline.js` | The page scripts |
| `sounds/` | The alert sounds, made by `assets/make_sounds.py` (synthesised for this project, no third-party audio) |

`Project.Repo` in `src/Updates.cs` names this repository. It's used for the update check and the "open a GitHub issue" button, so change it if you fork.

**Releasing:** bump `AssemblyVersion` in `src/AssemblyInfo.cs` and update `CHANGELOG.md`. Then either publish a release on GitHub (Releases > Draft a new release > new tag `v3.1.0` > Publish), or push a tag (`git tag v3.1.0 && git push origin v3.1.0`). Either way the workflow builds the exe and attaches it, with its checksum, to the release. It fails if the tag and version don't match.

**Adding a site:** add a `SiteProfile` to `Sites.cs`. A starting page is enough, because detection is generic. Add an `IdPattern` only if the site's ticket numbers have a distinctive format.

**Adding a language:** add its status words to `TicketParser.StatusPattern` and a test in `tests/Tests.cs`.

**Translations:** TicketWatch's own text is in the same 22 languages and follows Windows (Settings > Install & app > Language). Each language is `src/lang/<code>.txt`, one line per phrase: the English, a tab, then the translation (`\n` is a new line; keep `{0}`, `{1}` as they are). `python3 tests/lang_strings.py` checks every file has every phrase; `--list` prints the English phrases for a new language. To add one, add its file and its name to `L.Languages` in `src/Lang.cs`.

## FAQ

**It found the wrong things / nothing on my site.** Use **Point at status** and click the status. Then please click *"Wrong or no tickets found? Report it"* and open an issue with the report, so detection can be improved.

**I keep getting signed out.** Some sites keep logins only while a browser is open. TicketWatch notices this and keeps a hidden browser running from then on (about 150 MB of memory). You can also turn this on in **Settings > General**.

**Can I use my own sound?** Yes: **Settings > Alerts > Choose .wav file...**

## Disclaimer

TicketWatch is an independent project. It is not affiliated with, endorsed by or supported by Blizzard Entertainment, Riot Games, Valve, Epic Games, Electronic Arts, Rockstar Games, Ubisoft, Activision, Microsoft, Bethesda, Bungie, Discord, Jagex, ntfy, Telegram, Pushover or any other company named here. All trademarks belong to their owners.

## License

MIT - see [LICENSE](LICENSE).
