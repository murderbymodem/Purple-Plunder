# Purple Plunder – Handoff Notes

Notes for anyone (person or AI assistant) picking up work on Purple Plunder: what is in scope, how the
project is built and released, and the decisions that shaped it. User-facing documentation is in
[README.md](README.md).

## Platform scope

| Platform | Status |
|---|---|
| Windows 10/11, Windows Server (x64) | **Primary platform.** Self-contained single-file `PurplePlunder.exe` + `ffmpeg.exe` in a zip. |
| Linux (x86_64) | **Supported as an AppImage**, built and tested with **KDE Plasma** in mind (X11 and Wayland/XWayland). |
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
- FFmpeg is not stored in git. Both scripts pin a version and SHA-256:
  Windows: gyan.dev "essentials" build from the GyanD/codexffmpeg GitHub archive. Linux: John Van Sickle's static
  build, downloaded from the byte-identical copy in the eugeneware/ffmpeg-static GitHub releases, with
  johnvansickle.com as a fallback. That site sometimes refuses GitHub's runners or serves other content, so
  release builds must not depend on it.
- After changing NuGet dependencies, regenerate `THIRD-PARTY-NOTICES.md` with
  `scripts/generate-third-party-notices.py` (after `dotnet restore ... -r win-x64`).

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
