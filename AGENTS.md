# EuroWrapper (EW)

Lays out one EuroScope 3.2.3.2 window per airport around a main window on the user's 3440×1440 ultrawide, at one common scale (px per metre). Pieces: `toolbar/` (C# .NET 10: `EWLayout.Core` engine, `EWToolbar.exe` WPF toolbar, `EWLayout.exe` command line, `Updater`), `toolbar/plugin/` (C++ EuroScope plug-in, built by `toolbar\plugin\build.ps1`, PowerShell 7; released with the toolbar under its version), `patcher/` (C# WPF app, `EWPatcher.exe`, that patches `EuroScope.exe` so its window resizes and, optionally, its map is stereographic; the user applies it; machine-code sources in `patcher/caves`, assembled by `mise run caves`), `logo/` (SVG sources of `EW-logo`, `EW-patcher` and `EW-toolbar`, the small-size variant; `mise run logo` renders the committed `.png`/`.ico` with resvg). Tasks: `mise tasks` (they run in `cmd`; scripts are PowerShell 7, `pwsh`). New tools get their own top-level folder and build.

## The user's EuroScope session is live

The user runs their own EuroScope instances and their own EW session (toolbar, EW windows, `%APPDATA%\EuroScope\EW *` files and `EW\` folder) while you work. A test once closed their EW session and deleted their files.

- Touch only processes and files you created in the current step: record EuroScope PIDs and existing `EW*` files first (`Get-CimInstance Win32_Process -Filter "Name='EuroScope.exe'"` shows each command line; `Get-ChildItem "$env:APPDATA\EuroScope" -Recurse -Filter 'EW*'`), and close or delete only what is new.
- Ask before every live test that opens EuroScope windows; an approval covers that one test.
- Prefer offline checks: `mise run test` starts nothing and writes nothing under `%APPDATA%` (its tests use temp folders and a temp copy of the user's profile). `mise run stop` kills the user's EW airport windows too (it refuses while their EW main window runs; EW never closes a main window, which can hold a session recording or settings).
- Run live tests against a sandbox: `EWLayout.exe --settings <file>` and `EWToolbar.exe --settings <file>` with a settings file whose `Profile` is a copy in a temp folder. Every generated file, `EW\airports.txt` and `EW\state.json` then land there, and EW windows started that way have their own command lines, so `--stop` and Apply never touch the user's EW windows. Without `--settings`, `EWLayout.exe <ICAO ...>` overwrites the user's `EW\airports.txt`.
- Leave `EuroScope.exe` as it is; the user applies the patch with `EWPatcher.exe`. Patcher tests and checks read it and write only temp copies (`EWPatcher.exe --apply <patches> --path <copy>`, patches `None`, `Borderless`, `Stereographic` or `Borderless,Stereographic`, runs headless without UAC; it exits 2 while any EuroScope runs, as during the user's session).

## Live-test techniques

- Nothing needs admin: `EuroScopeProcesses.Start` starts EuroScope with `__COMPAT_LAYER=RunAsInvoker`, in the profile folder (`%APPDATA%\EuroScope`, the user's "Run in folder"): in its program folder it logs errors creating `ipaddr.txt` and other files. Windows strips that variable from child processes, so a test cannot detect it.
- A sandbox copy of the profile keeps `m_AutoProxyMode:1`, so its windows connect as proxy clients to the user's running EuroScope (they show live traffic). To avoid that, set it to 0 in the sandbox's copied `General.txt` (main window) and in the sandbox settings file's `AirportSettings` (airport windows). The user's own windows also sit under the sandbox's screen positions: check a screenshot's title before trusting it.
- Screenshots: `Graphics.CopyFromScreen` works; plain `PrintWindow` returns black for the radar. `PrintWindow` with `PW_RENDERFULLCONTENT` (2) captures the window even when others cover it, but often mid-repaint (grey radar or band): retry until the title bar and radar are painted. Other jobs' sandbox windows open at the same EW positions with the same titles, so prefer it over a screen grab.
- Plug-in output (`.ew status`) appears in the "EuroWrapper" chat tab, which is not selected by default: post `WM_LBUTTONDOWN/UP` to the tab label (no cursor move), then screenshot.
- The toolbar writes `EW\state.json` (expanded state, position, options): give a test toolbar `--settings` with a sandbox profile, or back the file up and restore it.
- At startup the toolbar asks GitHub for newer releases, and its menu's update replaces the exes and `EWPlugin.dll` in its own folder: set `EW_NO_UPDATE_CHECK=1` for a test toolbar, and never press its update items. `UpdateTests` cover the updater offline.
- The plug-in answers on a channel (`PluginChannel` in `toolbar/src/EWLayout.Core/Native.cs`): `.ew ready` returns 1 once its ASR is loaded (codes in `toolbar/plugin/src/Protocol.h`).
- UI Automation sees the toolbar's WPF controls: set the ICAO box through `ValuePattern`, press buttons through `InvokePattern` (find them by `HelpText`, their tooltip). Posted mouse messages don't reach WPF, so clicking or dragging the "EW" button needs real input.
- Send the test window only `.ew` commands; before posting mouse messages, check that the window under the point belongs to the test's PID (`WindowFromPoint`, `GetWindowThreadProcessId`). A test started from your own script needs the sandbox as working folder too, or EuroScope writes `ipaddr.txt`, `version.txt` and more into the current folder.

## Traps

- EuroScope files are ANSI: read and write them as Latin-1 (`Latin1` in `Files.cs`, `Encoding.Latin1`). The C# engine was checked byte for byte against the PowerShell engine it replaced.
- Positions are physical pixels: both exes are per-monitor DPI aware (`toolbar/src/app.manifest`), and the toolbar places itself through Win32 (`WindowBounds`), not WPF's device-independent `Left`/`Top`.
- The plug-in DLL is locked while EW windows run; `ProfileFiles.InstallPlugin` keeps the old copy and warns. `toolbar/src/Plugin.targets` copies `toolbar/plugin/bin/EWPlugin.dll` beside the exes, where `PluginPath` looks by default.
- CommunityToolkit.Mvvm 8.4.0 generated nothing for `[ObservableProperty]` partial properties under C# 14; 8.4.2 does.

## How EuroScope works

Read `docs/EuroScope.md` before changing how EW windows are started, framed, centred or projected, or which settings files they get, or the patches. It holds what testing and EuroScope's machine code showed. Add new findings there.

## Code style

- C++: latest standard MSVC offers (`/std:c++latest`) under `/W4 /WX /permissive-`; strong unit types (`Units.h`), `std::variant` and `std::expected` (monadic `and_then`/`transform`) over flags and error codes; the SDK requires a screen to `delete this` in `OnAsrContentToBeClosed`, the only manual ownership; SDK-free core (`Geo`, `Command`) with unit tests in `toolbar/plugin/tests`, thin SDK adapters. Comments say why, never what.
- C#: .NET 10, latest C#, nullable and warnings as errors (each tool's `Directory.Build.props`); UI-free cores (`EWPatcher.Core`, `EWLayout.Core`) with xUnit v3 tests, thin WPF apps using the Fluent theme's resource keys (`DynamicResource`). WPF leaves `System.IO` out of implicit usings. Each tool's `nuget.config` supplies nuget.org because the user's global NuGet config has no sources.
- Design: SOLID, applied pragmatically. Pure logic stays concrete (`Packer`, `Planner`, `PendingChanges`, `ProfileFiles`); side effects stay concrete too (`LayoutRunner`, `EuroScopeProcesses`; the toolbar's confirmation is a `Func`) until a second implementation or a test needs an interface, and each app composes its objects by hand (`App.OnStartup`, `Program.cs`), with no container. Refactor as the system grows or shrinks: split a class when it gets a second reason to change, add an interface when a second implementation or a test needs one, and fold an interface or class back in when it no longer earns its place. The toolbar is MVVM (CommunityToolkit.Mvvm); its view model holds no WPF types.
- Every generated file and folder is prefixed `EW`; files inside an `EW` folder need no prefix (EuroWrapper's own `EW\settings.json`, `EW\state.json`, `EW\airports.txt`).

## Git

The user decides when work merges to `main`.

Commits follow Conventional Commits with the tool as scope (`feat(patcher): …`, `fix(toolbar): …`, `docs: …`): release-please reads them.

## Releases (release-please)

- Config in `.github/`: `release-please-config.json` (one package per tool folder), `.release-please-manifest.json` (each tool's current version), `workflows/release-please.yml`. They take effect once the repository is on GitHub, with Actions allowed to create pull requests.
- Each tool has `version.txt` in its folder, written only by release-please (`release-type: simple`). The tool reads it at build time (each C# tool's `Directory.Build.props` puts it into the assembly version, plus `+<commit>`; `toolbar/plugin/build.ps1` passes the toolbar's to the plug-in as `EW_VERSION`). Tags are `<component>-v<version>`, e.g. `patcher-v0.1.0`. Each tool gets its own release PR and `CHANGELOG.md`. Before 1.0 (`bump-minor-pre-major`), features and breaking changes bump the minor version, fixes the patch.
- To add a tool: create `<tool>/version.txt`, add `"<tool>": { "release-type": "simple", "component": "<tool>", "changelog-path": "CHANGELOG.md" }` to the config and `"<tool>": "<version>"` to the manifest, and add a job to the workflow that builds the tool and uploads it to the release (`steps.release.outputs['<tool>--release_created']`). The toolbar's job builds the plug-in too and attaches `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll`: the names `Releases.ToolbarFiles` downloads. That job and `workflows/ci.yml` (every component's tests and builds, on pull requests and `main`) take EuroScope's SDK through `.github/actions/euroscope-sdk`: the 3.2.3.2 installer from `euroscope.hu`, cached, pinned by SHA-256 and unpacked with `msiexec /a`, with `EUROSCOPE_DIR` pointed at the SDK (the installer's `PlugIn` folder) and `EuroScope.exe` and `EuroScopePlugInDll.dll` copied beside it for the patcher's and the plug-in's tests.
