# EuroWrapper (EW)

Lays out one EuroScope 3.2.3.2 window per airport around a main window on the user's 3440×1440 ultrawide, at one common scale (px per metre). Pieces: `toolbar/` (C# .NET 10: `EWLayout.Core` engine, `EWToolbar.exe` WPF toolbar, `EWLayout.exe` command line), `plugin/` (C++ EuroScope plug-in, built by `plugin\build.cmd`), `patcher/` (C# WPF app, `EWPatcher.exe`, that patches `EuroScope.exe` so its window resizes; the user applies it), `logo/` (SVG sources of `EW-logo`, `EW-patcher` and `EW-toolbar`, the small-size variant; `mise run logo` renders the committed `.png`/`.ico` with resvg). Tasks: `mise tasks` (they run in `cmd`; the project has no PowerShell). Each tool lives in its own top-level folder with its own build; new tools get one too.

## The user's EuroScope session is live

The user runs their own EuroScope instances and their own EW session (toolbar, EW windows, `%APPDATA%\EuroScope\EW *` files) while you work. A test once closed their EW session and deleted their files.

- Touch only processes and files you created in the current step: record EuroScope PIDs and existing `EW*` files first (`Get-CimInstance Win32_Process -Filter "Name='EuroScope.exe'"` shows each command line; `Get-ChildItem "$env:APPDATA\EuroScope" -Recurse -Filter 'EW*'`), and close or delete only what is new.
- Ask before every live test that opens EuroScope windows; an approval covers that one test.
- Prefer offline checks: `mise run test` starts nothing and writes nothing under `%APPDATA%` (its tests use temp folders and a temp copy of the user's profile). `mise run stop` closes the user's EW windows too.
- Run live tests against a sandbox: `EWLayout.exe --settings <file>` and `EWToolbar.exe --settings <file>` with an `EW settings.json` whose `Profile` is a copy in a temp folder. Every generated file, `EW airports.txt` and `EW state.json` then land there, and EW windows started that way have their own command lines, so `--stop` and Apply never touch the user's EW windows. Without `--settings`, `EWLayout.exe <ICAO ...>` overwrites the user's `EW airports.txt`.
- Leave `EuroScope.exe` as it is; the user applies the patch with `EWPatcher.exe`. Patcher tests and checks read it and write only temp copies (`EWPatcher.exe --apply <mode> --path <copy>` runs headless without UAC; it exits 2 while any EuroScope runs, as during the user's session).

## Live-test techniques

- Nothing needs admin: `EuroScopeProcesses.Start` starts EuroScope with `__COMPAT_LAYER=RunAsInvoker`, in the profile folder (`%APPDATA%\EuroScope`, the user's "Run in folder"): in its program folder it logs errors creating `ipaddr.txt` and other files. Windows strips that variable from child processes, so a test cannot detect it.
- Screenshots: `Graphics.CopyFromScreen` works; `PrintWindow` returns black for the radar.
- Plug-in output (`.ew status`) appears in the "EuroWrapper" chat tab, which is not selected by default: post `WM_LBUTTONDOWN/UP` to the tab label (no cursor move), then screenshot.
- The toolbar writes `EW state.json` (expanded state, position, options): give a test toolbar `--settings` with a sandbox profile, or back the file up and restore it.
- The plug-in answers on a channel (`PluginChannel` in `toolbar/src/EWLayout.Core/Native.cs`): `.ew ready` returns 1 once its ASR is loaded (codes in `plugin/src/Protocol.h`).
- UI Automation sees the toolbar's WPF controls: set the ICAO box through `ValuePattern`, press buttons through `InvokePattern` (find them by `HelpText`, their tooltip). Posted mouse messages don't reach WPF, so clicking or dragging the "EW" button needs real input.

## Traps

- EuroScope files are ANSI: read and write them as Latin-1 (`Latin1` in `Files.cs`, `Encoding.Latin1`). The C# engine was checked byte for byte against the PowerShell engine it replaced.
- Positions are physical pixels: both exes are per-monitor DPI aware (`toolbar/src/app.manifest`), and the toolbar places itself through Win32 (`WindowBounds`), not WPF's device-independent `Left`/`Top`.
- The plug-in DLL is locked while EW windows run; `ProfileFiles.InstallPlugin` keeps the old copy and warns. `toolbar/src/Plugin.targets` copies `plugin/bin/EWPlugin.dll` beside the exes, where `PluginPath` looks by default.
- `*.cmd` files need CRLF line endings (`.gitattributes`): `cmd` misreads labels otherwise.
- CommunityToolkit.Mvvm 8.4.0 generated nothing for `[ObservableProperty]` partial properties under C# 14; 8.4.2 does.

## How EuroScope behaves (found by testing)

- `GetRadarArea()` excludes the toolbar and chat lines; only the chat tab labels (one row per message handler) overlap its bottom, hence `ChatTabsHeight`.
- `.dcenter <ICAO>` sets the projection centre, not just the view: without it an airport far from the previous centre is drawn distorted. Every airport window needs it, before `.ew view` (it moves the view).
- Lists: EuroScope's own (SIL, SEL, DEP, ARR, FP, CONFLICT, PILOTING) have `m_Visible`/`m_X`/`m_Y` per section in the files the profile's `Settingsfile<LIST>` lines name; plug-in lists (TopSky's SECTOR LIST etc.) are `<plug-in>:ACList/<title>/m_Visible` lines in `SettingsfilePLUGINS`; the METAR, controller and aircraft panels are flags in `SettingsfileSCREEN`. The SDK cannot show or hide them, so EW windows get edited copies (`ProfileFiles.WriteSettingsCopies`), which also apply `AirportSettings`.
- The chat area: the SDK can only read it (`GetChatArea`), and plug-ins draw before it. Its handlers' display levels are the 17 `m_*Level` lines of the plain `Settingsfile` (`General.txt`). Airport windows default to 0, but tested live, that doesn't keep the chat closed: it opens at startup on the selected "Message" handler, and level 0 only drops confirmation (an Error at level 4 is marked unconfirmed, at 0 not). Esc collapses it, posted as `WM_KEYDOWN VK_ESCAPE` to the command edit (id 1003). A plug-in message with `ShowHandler` adds a tab but leaves a collapsed chat collapsed. Unknown commands (and `.dcenter` with an unknown ICAO) stay in the command line and post no message. 3.2.3.2 has no setting for its height. `m_MetarListX`/`m_MetarListY` in `SettingsfileSCREEN` place the METAR panel.
- The SDK has no call for `.dcenter` or any EuroScope command: the plug-in types into its own command line (`CommandLine.cpp`).
- `SetDisplayArea` makes the view cover the given area, growing it to the view's aspect; an area computed with the radar area's exact aspect therefore maps one-to-one.
- Without the plug-in, the startup ASR's area is widened to the dialog's initial shape and kept, so the layout reopens the ASR through fast key 1 (`F1`, then `WM_CHAR '1'`) after sizing the window. Notes on the fast-key path and `.dcenter` live in the comments of `toolbar/src/EWLayout.Core/LayoutRunner.cs` and `Native.cs`, and the resize patch's in `patcher/src/EWPatcher.Core/PatchSites.cs`.
- A window's border can still change after the first move during startup; `PlaceClient` re-measures and the layout re-checks every window at the end.
- EW windows are recognised by command line: `EuroScope.exe "<profile folder>\EW <ICAO>.prf"`, and `EW main.prf` for the main window (a copy of the main profile opening `MainAsr`, `Norway RADAR.asr`). Main windows started by PowerShell versions from before `EW main.prf` are no longer recognised; close them by hand.

## Code style

- C++: latest standard MSVC offers (`/std:c++latest`) under `/W4 /WX /permissive-`; strong unit types (`Units.h`), `std::variant` and `std::expected` (monadic `and_then`/`transform`) over flags and error codes; the SDK requires a screen to `delete this` in `OnAsrContentToBeClosed`, the only manual ownership; SDK-free core (`Geo`, `Command`) with unit tests in `plugin/tests`, thin SDK adapters. Comments say why, never what.
- C#: .NET 10, latest C#, nullable and warnings as errors (each tool's `Directory.Build.props`); UI-free cores (`EWPatcher.Core`, `EWLayout.Core`) with xUnit v3 tests, thin WPF apps using the Fluent theme's resource keys (`DynamicResource`). WPF leaves `System.IO` out of implicit usings. Each tool's `nuget.config` supplies nuget.org because the user's global NuGet config has no sources.
- Design: SOLID, applied pragmatically. Pure logic stays concrete (`Packer`, `Planner`, `PendingChanges`, `ProfileFiles`); interfaces sit only at seams with side effects or a second implementation (`ILayoutRunner`, `IInstanceFinder`, `IConfirm`), and each app composes its objects by hand (`App.OnStartup`, `Program.cs`), with no container. Refactor as the system grows or shrinks: split a class when it gets a second reason to change, add an interface when a second implementation or a test needs one, and fold an interface or class back in when it no longer earns its place. The toolbar is MVVM (CommunityToolkit.Mvvm); its view model holds no WPF types.
- Every generated file and folder is prefixed `EW`.

## Git

Local repository, no remote. The user decides when work merges to `main`.

Commits follow Conventional Commits with the tool as scope (`feat(patcher): …`, `fix(toolbar): …`, `docs: …`): release-please reads them to choose each tool's next version and write its changelog.

## Releases (release-please)

- Config in `.github/`: `release-please-config.json` (one package per tool folder), `.release-please-manifest.json` (each tool's current version), `workflows/release-please.yml`. They take effect once the repository is on GitHub, with Actions allowed to create pull requests.
- Each tool has `version.txt` in its folder, written only by release-please (`release-type: simple`). The tool reads it at build time (each tool's `Directory.Build.props` puts it into the assembly version, plus `+<commit>`). Tags are `<component>-v<version>`, e.g. `patcher-v1.1.0`. Each tool gets its own release PR and `CHANGELOG.md`.
- To add a tool: create `<tool>/version.txt`, add `"<tool>": { "release-type": "simple", "component": "<tool>", "changelog-path": "CHANGELOG.md" }` to the config and `"<tool>": "<version>"` to the manifest, and add a job to the workflow that builds the tool and uploads it to the release (`steps.release.outputs['<tool>--release_created']`). The toolbar's job publishes with `dotnet` directly: `build:toolbar` builds the plug-in first, which needs EuroScope's SDK, and the runner has none, so the release carries no `EWPlugin.dll`.
