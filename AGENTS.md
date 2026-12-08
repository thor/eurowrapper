# EuroWrapper (EW)

Lays out one EuroScope 3.2.3.2 window per airport around a main window, at one common scale. `toolbar/`: C# .NET 10 (`EWLayout.Core` engine, `EWToolbar.exe` WPF toolbar, `EWLayout.exe` command line, `Updater`). `toolbar/plugin/`: C++ EuroScope plug-in, released with the toolbar. `patcher/`: `EWPatcher.exe`, patches `EuroScope.exe` (machine-code sources in `patcher/caves`). `logo/`: SVG sources. Tasks: `mise tasks` (run in `cmd`; scripts are `pwsh`). A new tool gets its own top-level folder and build.

## The user's EuroScope session is live

The user runs their own EuroScope and EW session (toolbar, EW windows, `%APPDATA%\EuroScope\EW *` files and `EW\` folder) while you work. A test once closed their session and deleted their files.

- Touch only processes and files you created in the current step: first record EuroScope PIDs (`Get-CimInstance Win32_Process -Filter "Name='EuroScope.exe'"`) and existing files (`Get-ChildItem "$env:APPDATA\EuroScope" -Recurse -Filter 'EW*'`), then close or delete only what is new.
- Ask before every live test that opens EuroScope windows; an approval covers that one test.
- Prefer offline checks: `mise run test` starts nothing and writes nothing under `%APPDATA%`. Never run `mise run stop` (it kills the user's EW airport windows) or `EWLayout.exe <ICAO ...>` without `--settings` (it overwrites their `EW\airports.txt`).
- Run live tests in a sandbox: `EWLayout.exe`/`EWToolbar.exe --settings <file>` whose `Profile` is a temp copy of the profile, with the sandbox as working folder. A toolbar without `--settings` rewrites the user's `EW\state.json`. Set `m_AutoProxyMode` to 0 in the sandbox, or its windows join the user's session as proxy clients.
- Send test windows only `.ew` commands. Before posting mouse messages, check that the window under the point belongs to the test's PID (`WindowFromPoint`, `GetWindowThreadProcessId`).
- Leave `EuroScope.exe` as it is; the user patches it. Patcher checks write only temp copies: `EWPatcher.exe --apply <patches> --path <copy>` (headless; patch names in its usage; exits 2 while any EuroScope runs).
- Techniques for live tests (starting without admin, screenshots, the plug-in channel and chat tab, UI Automation): `docs/live-testing.md`.

## Traps

- EuroScope files are ANSI: read and write them as Latin-1 (`Files.Latin1`).
- Positions are physical pixels (per-monitor DPI aware). Place the toolbar through Win32 (`WindowBounds`), not WPF `Left`/`Top`.
- `EWPlugin.dll` is locked while EW windows run; `ProfileFiles.InstallPlugin` keeps the old copy and warns.

## How EuroScope works

Before changing how EW windows are started, framed, centred or projected, which settings files they get, or the patches, read the page of `docs/euroscope/` that its index (`docs/euroscope/README.md`) names for the task. Add new findings where the index says.

## Code style

- C++: strong unit types (`Units.h`); `std::variant` and `std::expected` (monadic) over flags and error codes; an SDK-free core (`Geo`, `Command`) unit-tested in `toolbar/plugin/tests`, with thin SDK adapters. The only manual ownership is the screen's `delete this` in `OnAsrContentToBeClosed`, which the SDK requires.
- C#: UI-free cores (`EWPatcher.Core`, `EWLayout.Core`) with xUnit v3 tests; thin WPF apps using Fluent theme resource keys (`DynamicResource`). The toolbar is MVVM (CommunityToolkit.Mvvm); its view model holds no WPF types.
- No DI container: each app composes its objects in `App.OnStartup`/`Program.cs`. Add an interface only when a second implementation or a test needs one.
- Comments say why, never what.
- Every generated file and folder is prefixed `EW`; files inside an `EW` folder are not.

## Git and releases

- The user decides when work merges to `main`.
- Conventional Commits with the tool as scope (`feat(patcher): …`, `fix(toolbar): …`, `docs: …`); release-please reads them.
- Never hand-edit `version.txt` or `CHANGELOG.md`; release-please owns them. To add a tool to releases, see `docs/releasing.md`.
