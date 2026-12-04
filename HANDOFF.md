# Purple Plunder – Handoff Notes

Notes for anyone (person or AI assistant) picking up work on Purple Plunder: what is in scope, how the
project is built and released, and the decisions that shaped it. User-facing documentation is in
[README.md](README.md).

## Platform scope

| Platform | Status |
|---|---|
| Windows 10/11, Windows Server (x64) | **Primary platform.** Self-contained single-file `PurplePlunder.exe` + `ffmpeg.exe` in a zip. |
| Linux (x86_64) | **Supported as an AppImage**, built for **KDE Plasma** (X11 and Wayland/XWayland). **Main targets: Bazzite and CachyOS.** The AppImage bundles .NET and FFmpeg, so it does not depend on distribution packages. |
| GNOME | **Out of scope.** No GNOME-specific support, workarounds or extensions (e.g. for tray icons). The app may run there, but issues that only affect GNOME are not worked on. |
| macOS | Not supported. |

Platform-specific features:

- **System tray icon and "minimize to tray when closed"**: Windows only.
- **Start at sign-in**: Windows (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`) and Linux (XDG autostart,
  `~/.config/autostart/purple-plunder.desktop`, honored by KDE Plasma).
- **Keep the PC awake while recording**: Windows (`SetThreadExecutionState`) and Linux (systemd-logind
  inhibitor, honored by KDE Plasma's power management).

## Repository layout

- `PurplePlunder/` – .NET 10 solution (`PurplePlunder.sln`), Avalonia UI
  - `PurplePlunder` – app entry point (`Program.cs`, `App.axaml`)
  - `PurplePlunder.Gui` – views, view models, dialogs, tray icon
  - `PurplePlunder.Services` – Twitch API, downloads/live capture, channel monitor, preferences, autostart
  - `PurplePlunder.Core` / `PurplePlunder.Shared` – models and helpers
  - `Resources/Icon/purple-plunder.svg` – icon source; `PurplePlunder.Gui/Assets` has the rendered `.ico`/`.png`
- `packaging/linux/` – AppRun, `.desktop` file, AppStream metadata
- `scripts/` – `get-ffmpeg.ps1` (Windows FFmpeg), `get-ffmpeg-linux.sh`, `build-appimage.sh`,
  `generate-third-party-notices.py`
- `.github/workflows/release.yml` – builds on pull requests, publishes releases for `v*` tags

## Build and release

- Pull requests: the workflow builds the Windows zip and the AppImage as artifacts (no release).
  Both jobs are expected to finish with **0 warnings**.
- Release: bump `AssemblyFileVersion` in `PurplePlunder/GlobalAssemblyInfo.cs`, merge, push a tag `vX.Y.Z`.
  If a release build fails, release the fix as the next patch version rather than moving a published tag, and
  delete any GitHub release that was created without files (the update checker would point users to it).
  The workflow sets the version from the tag and publishes `PurplePlunder-vX.Y.Z-win-x64.zip` and
  `PurplePlunder-X.Y.Z-x86_64.AppImage` in one GitHub release. The in-app update checker compares against the
  latest non-prerelease release, so the tag must be higher than the previous one.
- **FFmpeg** (see the section below) is not stored in git; builds download the pinned builds from this
  repository's `ffmpeg-mirror` release.
- After changing NuGet dependencies, regenerate `THIRD-PARTY-NOTICES.md` with
  `scripts/generate-third-party-notices.py` (after `dotnet restore ... -r win-x64`).

## FFmpeg builds

Purple Plunder ships FFmpeg as a separate program, from providers listed on https://ffmpeg.org/download.html:

- Windows: gyan.dev "essentials" build (from gyan's permanent GitHub archive, GyanD/codexffmpeg)
- Linux: BtbN FFmpeg-Builds, `linux64-gpl` static build. Only needs glibc 2.28+, so it runs on Bazzite, CachyOS
  and any current distribution. Distribution packages were not used: the AppImage has to work on Fedora-based
  (Bazzite) and Arch-based (CachyOS) systems alike.

How it is kept reliable:

1. `packaging/ffmpeg.json` pins each build: file, upstream URL, SHA-256 and the paths inside the archive.
2. Our copy: the `ffmpeg-mirror` pre-release in this repository holds the pinned files (the in-app update checker
   ignores pre-releases). `scripts/ffmpeg.py fetch linux` and `scripts/get-ffmpeg.ps1` download from it first and
   only fall back to the upstream URL; every download is checked against the SHA-256.
3. The `ffmpeg-mirror` job of the release workflow uploads any pinned file the mirror is missing, so a fresh
   pin is mirrored on the next release or manual run.
4. `.github/workflows/ffmpeg-update.yml` runs weekly (and manually): if gyan.dev or BtbN has a newer FFmpeg
   version, it verifies the build, adds it to the mirror, updates the pins on a branch, starts a build of that
   branch and opens a pull request. Nothing changes for releases until that pull request is merged. Opening the
   pull request needs **Settings → Actions → General → "Allow GitHub Actions to create and approve pull
   requests"**; without it the workflow leaves the branch and a link in its summary.

Why: upstream files disappear or change (gyan.dev keeps only its newest build, BtbN rebuilds `latest` daily and
prunes old dated builds, johnvansickle.com refused GitHub's runners), which broke the v4.3.0 release.

## Key decisions

- **Name and branding**: no "Twitch" in product names, namespaces or identifiers (trademark). Mentions of Twitch
  only describe the service (API hosts, "connect your Twitch account", disclaimer) or credit the original projects.
- **Licensing**: MIT, keeping the Twitch Leecher and TwitchLeecher-DX copyright lines in `LICENSE`. FFmpeg (GPLv3)
  ships as a separate program with its license and source information.
- **Twitch application**: own client ID (`Constants.ClientId`, public client type). Tokens issued to the old
  TwitchLeecher-DX client ID are revoked and the user logs in again. The public client type allows a device code
  ("log in with a code") flow, which is not implemented yet.
- **1440p**: Twitch hides the 1440p HEVC source from VOD playlists; it is probed in the VOD's `chunked` folder and
  its resolution read from the fMP4 init segment.
- **Live capture**: VODs of monitored channels are downloaded while the stream is live, because Twitch deletes
  the original audio of muted chunks shortly after the stream ends. Chunks are appended to a crash-safe
  `<name>.recording.mp4` that is recovered on the next start if the app stops unexpectedly.
- **Chapters**: category chapters come from Twitch's GQL `moments` (`VIDEO_CHAPTER_MARKERS`), are written to an
  FFmpeg metadata file and added during the remux (`-map_chapters`). For MP4 the app passes `-movie_timescale 1000`:
  since FFmpeg 9.0 the MP4 muxer derives the movie timescale from the streams and chapter lengths are 32-bit, so
  chapters longer than ~13 hours (MPEG-TS sources, 1/90000 s) or ~1.6 hours (fMP4 1440p source and live recordings,
  1/720000 s) would be corrupted. `scripts/test-chapters.py` runs in CI
  against the bundled FFmpeg and fails the build if long chapters come out wrong (also guards FFmpeg update PRs).
  Twitch returns no `moments` for a stream that stayed in one category; the video's `game` is then used as a single
  chapter (`VideoDetails.FromChapterMarkers` is false then). Live captures refresh the details every minute and
  fetch them again after the stream has ended. Right after a stream ends Twitch can briefly return no markers (a
  v4.3.2 recording of a two-category stream got no chapters), so the final fetch is retried 3 × 20 s and then falls
  back to the markers from the recording; markers are never replaced by the single-category fallback. A failure to get chapters never fails a download.
- **Jellyfin mode** (`DownloadJellyfin`): `<folder>/<channel>/Season <year>/s<year>.e<MMdd> - <channel> - [<date>]
  <title>`, matching Red Rip's "season by year, episode by month+day" scheme and its embedded-only metadata mode:
  no `.nfo` files. Tags written during the remux: `title`, `show`, `episode_id` (text: MP4's numeric
  season/episode tags hold only 0-255), `date`, `synopsis`/`description`, `genre` (categories), `network`. MP4 gets
  Twitch's thumbnail as `attached_pic` cover (Matroska would make it a second video track, so not for MKV). Files next to
  it, as in Red Rip: `<video>-thumb.jpg` (Twitch thumbnail, or a frame grabbed with FFmpeg for live recordings) and
  `poster.*` (channel picture) in the show folder. The flag is stored per download
  (`DownloadParameters.JellyfinMetadata`). Interrupted-recording recovery searches two folder levels deep so it
  finds recordings in `Season` folders; recovered recordings get no chapters or tags.
- **Channel subfolders, no favorites**: downloads and recordings always go to `<download folder>/<channel display
  name>/` (`FilenameService.GetChannelFolder`). The inherited Favourite Channels list, its search tab and the
  "subfolders for favourite channels" option were removed; the search dialog's channel box suggests the monitored
  channels, and Preferences keeps a single "Default Channel" (also used by "Search on Startup").
- **No re-encoding**: FFmpeg only remuxes (`-c copy`), so GPU encoding (AMF, NVENC) would not help.
- **Start at sign-in, not a Windows service**: services run without a desktop session, so the GUI app can't run as
  one. Unattended machines combine "Start with Windows" with Windows automatic sign-in.
- **Closing the window (Windows)**: hides to the tray by default so the monitor keeps recording; quitting from the
  tray asks for confirmation while downloads or recordings run. Windows shutdown/sign-out is never blocked.

## Known follow-ups

- Move `WebClient` (obsolete, warning SYSLIB0014 suppressed) to `HttpClient`.
- Update Avalonia to ≥ 11.3.16, then remove the `Tmds.DBus.Protocol` pin in `PurplePlunder/Directory.Build.props`.
- Encrypt stored tokens in `runtime.xml` (DPAPI on Windows, KDE Wallet / Secret Service on Linux).
- "Log in with a code" (Twitch device code flow).

## Testing notes

- UI changes can be checked headless: Avalonia.Headless renders views to PNG, and the AppDir can be run under
  Xvfb with a window manager (e.g. Openbox) to check window properties (`xprop`, `wmctrl`).
- Windows-only behavior (registry autostart, tray icon) needs a real Windows machine.
