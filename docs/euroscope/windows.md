# Starting and framing EuroScope windows

What testing showed about EuroScope's windows, its command line, its lists and chat, and its processes. Part of [What EuroWrapper knows about EuroScope](README.md).

## Radar area and display area

- `GetRadarArea()` excludes the toolbar and chat lines. Only the chat tab labels (one row per message handler) overlap its bottom, hence `ChatTabsHeight`.
- `SetDisplayArea` makes the view cover the given area, growing it to the view's aspect, so an area with the radar area's exact aspect maps one-to-one ([how](projection.md#how-the-display-area-is-set)).
- Without the plug-in, the startup ASR's area is widened to the dialog's initial shape and kept. So the layout reopens the ASR through fast key 1 (`F1`, then `WM_CHAR '1'`) after sizing the window. Notes on the fast-key path and `.dcenter` live in the comments of `toolbar/src/EWLayout.Core/LayoutRunner.cs` and `Native.cs`, and the resize patch's in `patcher/src/EWPatcher.Core/BorderlessPatch.cs`.
- A window's border can still change after the first move during startup. `PlaceClient` re-measures, and the layout re-checks every window at the end.

## Commands

- The SDK has no call for `.dcenter` or any other EuroScope command. The plug-in types into its own command line (`CommandLine.cpp`): `WM_SETTEXT` on the command edit (id 1003), then a posted Enter. Two commands typed in a row both run the second: the second `WM_SETTEXT` replaces the text before the first Enter is handled.
- `.dcenter <ICAO>` sets the projection centre, not just the view. Without it, an airport far from the previous centre is drawn distorted. Every airport window needs it, before `.ew view`, because `.dcenter` also moves the view. It also accepts a position, as two sector-file coordinates separated by a comma: `.dcenter N059.11.38.040,E011.06.01.440`.
- Unknown commands (and `.dcenter` with an unknown ICAO) stay in the command line and post no message.

## Lists, panels and the chat area

- EuroScope's own lists (SIL, SEL, DEP, ARR, FP, CONFLICT, PILOTING) have `m_Visible`/`m_X`/`m_Y` per section in the files the profile's `Settingsfile<LIST>` lines name. Plug-in lists (TopSky's SECTOR LIST etc.) are `<plug-in>:ACList/<title>/m_Visible` lines in `SettingsfilePLUGINS`. The METAR, controller and aircraft panels are flags in `SettingsfileSCREEN`. The SDK cannot show or hide them, so EW windows get edited copies (`ProfileFiles.WriteSettingsCopies`), which also apply `AirportSettings`.
- The chat area: the SDK can only read it (`GetChatArea`), and plug-ins draw before it. Its handlers' display levels are the 17 `m_*Level` lines of the plain `Settingsfile` (`General.txt`). Airport windows default to 0, but tested live, that doesn't keep the chat closed: it opens at startup on the selected "Message" handler, and level 0 only drops confirmation (an Error at level 4 is marked unconfirmed, at 0 not). Esc collapses it, posted as `WM_KEYDOWN VK_ESCAPE` to the command edit; the plug-in does so once per window, on the first refresh after its ASR loads (`Plugin::collapseStartupChat`), and tested live the chat then stays collapsed through the startup messages. A plug-in message with `ShowHandler` adds a tab but leaves a collapsed chat collapsed. 3.2.3.2 has no setting for its height. `m_MetarListX`/`m_MetarListY` in `SettingsfileSCREEN` place the METAR panel.
- The plug-in's messages appear in a "EuroWrapper" chat tab, which is not selected by default.
- The strip under the radar (command row, chat lines, handler tabs) and the patch that hides it: [status-line.md](status-line.md).

## Processes

- EW windows are recognised by command line: `EuroScope.exe "<profile folder>\EW\<ICAO>.prf"`, and `EW\main.prf` for the main window (a copy of the main profile opening `MainASR`, `Norway RADAR.asr`). The user's profile gives paths with a leading backslash, relative to its folder; EW's profiles sit one folder down, so they carry every path in full. Their ASRs name the sector file EW measured the airport in: an ASR naming another makes EuroScope ask at start-up which one to make active, which stalls the layout.
- A profile copied elsewhere still connects: a test window started from a sandbox copy of the main profile came up connected through the user's running session, with live traffic.
- Traffic without a VATSIM connection: EuroScope 3.2.3.2's connect modes are VATSIM, proxy, Sweatbox and playback. "Direct to VATSIM" with "Connect to VATSIM" unchecked connects to whatever the selected server entry names, on port 6809. Entries come from `ipaddr.txt`, which EuroScope rewrites at startup, and `myipaddr.txt` (`<address> <name>` per line), which it keeps: a sandbox `myipaddr.txt` with `127.0.0.1 EWLOCAL` and `LastSession server EWLOCAL` in the profile make it connect locally. Typing an address into the server box does not work: it uses the selected entry, which was AUTOMATIC (VATSIM). A server that sends `$DI` is refused as VATSIM ("VATSIM server found while non-VATSIM server was requested", 0x503554), so the stand-in sends only `@N` and `$FP` lines.
