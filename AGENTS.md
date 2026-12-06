# EuroWrapper (EW)

Lays out one EuroScope 3.2.3.2 window per airport around a main window on the user's 3440×1440 ultrawide, at one common scale (px per metre). Pieces: `EWLayout.psm1` (engine), `Start-EuroScopeLayout.ps1` (CLI), `EW-Toolbar.ps1` (WinForms toolbar), `plugin/` (C++ EuroScope plug-in), `patcher/` (C# WPF app, `EWPatcher.exe`, that patches `EuroScope.exe` so its window resizes; the user applies it). Tasks: `mise tasks`. Each tool lives in its own top-level folder with its own build; new tools get one too.

## The user's EuroScope session is live

The user runs their own EuroScope instances and their own EW session (toolbar, EW windows, `%APPDATA%\EuroScope\EW *` files) while you work. A test once closed their EW session and deleted their files.

- Touch only processes and files you created in the current step: record EuroScope PIDs and existing `EW*` files first (`Get-EWInstance`, `Get-ChildItem "$env:APPDATA\EuroScope" -Recurse -Filter 'EW*'`), and close or delete only what is new.
- Ask before every live test that opens EuroScope windows; an approval covers that one test.
- Prefer offline checks: `mise run test` starts nothing and writes nothing under `%APPDATA%` (it uses a sandbox copy of the profile folder). `mise run stop` closes the user's EW windows too.
- Drive the engine through the module (`Invoke-EWLayout`) in live tests: `Start-EuroScopeLayout.ps1 -Airports` overwrites the user's `EW airports.txt`.
- Leave `EuroScope.exe` as it is; the user applies the patch with `EWPatcher.exe`. Patcher tests and checks read it and write only temp copies (`EWPatcher.exe --apply <mode> --path <copy>` runs headless without UAC; it exits 2 while any EuroScope runs, as during the user's session).

## Live-test techniques

- Nothing needs admin: `Start-EWEuroScope` starts EuroScope with `__COMPAT_LAYER=RunAsInvoker` (EuroScope then logs a harmless `ipaddr.txt` error). Windows strips that variable from child processes, so a script cannot detect it.
- Screenshots: `Graphics.CopyFromScreen` works; `PrintWindow` returns black for the radar.
- Plug-in output (`.ew status`) appears in the "EuroWrapper" chat tab, which is not selected by default: post `WM_LBUTTONDOWN/UP` to the tab label (no cursor move), then screenshot.
- The toolbar writes `EW state.json` (expanded state, position, options): back it up before starting a test toolbar and restore it after.
- The plug-in answers on a channel: `[EwLayout]::SendChannel([EwLayout]::FindChannel(<pid>), '.ew ready', 2000)` returns 1 once its ASR is loaded (codes in `plugin/src/Protocol.h`).
- UI Automation sees every WinForms control as a Pane; drive the toolbar with `WM_SETTEXT` on its EDIT child and `BM_CLICK` on its BUTTON children (find them by class and text).

## Traps

- EuroScope files are ANSI: read and write them as Latin-1 (`[Text.Encoding]::GetEncoding(28591)`).
- PowerShell code runs in both 5.1 and 7 (`mise run test:layout` checks both): no `[IO.Path]::GetRelativePath`, no `[Convert]::FromHexString`, `-Encoding Default` differs, `-File` passes `A,B` as one string, `ConvertFrom-Json` turns ISO dates into `DateTime` in 7 (store ticks instead).
- `'X' + (array) -join ':'` joins after concatenating; parenthesise the `-join`.
- Claude Code's PowerShell guard blocks any command whose text contains `#Requires`; edit such lines with the file tools.
- C# in `EWLayout.psm1` is loaded with `Add-Type` and cannot be reloaded in a process: test changes in a fresh `pwsh`. When adding a method, update the version guard after the `Add-Type` block to check for it.
- The plug-in DLL is locked while EW windows run; `Install-EWPlugin` keeps the old copy and warns.

## How EuroScope behaves (found by testing)

- `GetRadarArea()` excludes the toolbar and chat lines; only the chat tab labels (one row per message handler) overlap its bottom, hence `ChatTabsHeight`.
- `.dcenter <ICAO>` sets the projection centre, not just the view: without it an airport far from the previous centre is drawn distorted. Every airport window needs it, before `.ew view` (it moves the view).
- Lists: EuroScope's own (SIL, SEL, DEP, ARR, FP, CONFLICT, PILOTING) have `m_Visible`/`m_X`/`m_Y` per section in the files the profile's `Settingsfile<LIST>` lines name; plug-in lists (TopSky's SECTOR LIST etc.) are `<plug-in>:ACList/<title>/m_Visible` lines in `SettingsfilePLUGINS`; the METAR, controller and aircraft panels are flags in `SettingsfileSCREEN`. The SDK cannot show or hide them, so EW windows get edited copies (`Write-EWListSettings`).
- The SDK has no call for `.dcenter` or any EuroScope command: the plug-in types into its own command line (`CommandLine.cpp`).
- `SetDisplayArea` makes the view cover the given area, growing it to the view's aspect; an area computed with the radar area's exact aspect therefore maps one-to-one.
- Without the plug-in, the startup ASR's area is widened to the dialog's initial shape and kept, so the layout reopens the ASR through fast key 1 (`F1`, then `WM_CHAR '1'`) after sizing the window. Reverse-engineering notes (addresses, fast-key path, `.dcenter`) live in the comments of `Start-EuroScopeLayout.ps1`, and the resize patch's in `patcher/src/EWPatcher.Core/PatchSites.cs`.
- A window's border can still change after the first move during startup; `PlaceClient` re-measures and the layout re-checks every window at the end.
- EW windows are recognised by command line: `EuroScope.exe "<profile folder>\EW <ICAO>.prf"`, and `EW main.prf` for the main window (a copy of the main profile opening `MainAsr`, `Norway RADAR.asr`). Main windows started by older versions used the unchanged profile and are matched by the PID and start time in `EW state.json`.

## Code style

- C++: latest standard MSVC offers (`/std:c++latest`) under `/W4 /WX /permissive-`; strong unit types (`Units.h`), `std::variant` and `std::expected` (monadic `and_then`/`transform`) over flags and error codes; the SDK requires a screen to `delete this` in `OnAsrContentToBeClosed`, the only manual ownership; SDK-free core (`Geo`, `Command`) with unit tests in `plugin/tests`, thin SDK adapters. Comments say why, never what.
- C#: .NET 10, latest C#, nullable and warnings as errors (`patcher/Directory.Build.props`); UI-free core (`EWPatcher.Core`) with xUnit v3 tests, thin WPF app using the Fluent theme's resource keys (`DynamicResource`). WPF leaves `System.IO` out of implicit usings. `patcher/nuget.config` supplies nuget.org because the user's global NuGet config has no sources.
- Every generated file and folder is prefixed `EW`.

## Git

Local repository, no remote. The user decides when work merges to `main`.

Commits follow Conventional Commits with the tool as scope (`feat(patcher): …`, `fix(toolbar): …`, `docs: …`): release-please reads them to choose each tool's next version and write its changelog.

## Releases (release-please)

- Config in `.github/`: `release-please-config.json` (one package per tool folder), `.release-please-manifest.json` (each tool's current version), `workflows/release-please.yml`. They take effect once the repository is on GitHub, with Actions allowed to create pull requests.
- Each tool has `version.txt` in its folder, written only by release-please (`release-type: simple`). The tool reads it at build time (the patcher's `Directory.Build.props` puts it into the assembly version, plus `+<commit>`). Tags are `<component>-v<version>`, e.g. `patcher-v1.1.0`. Each tool gets its own release PR and `CHANGELOG.md`.
- To add a tool, for example the toolbar once it moves into `toolbar/`: create `toolbar/version.txt`, add `"toolbar": { "release-type": "simple", "component": "toolbar", "changelog-path": "CHANGELOG.md" }` to the config and `"toolbar": "<version>"` to the manifest, and add a job to the workflow that builds the tool and uploads it to the release (`steps.release.outputs['toolbar--release_created']`).
