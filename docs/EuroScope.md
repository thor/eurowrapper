# What EuroWrapper knows about EuroScope

EuroScope 3.2.3.2 is closed source, and its plug-in SDK (`EuroScopePlugIn.h`) covers only part of what EuroWrapper needs. This page collects what was found by testing EuroScope and by reading its machine code. Everything here is specific to 3.2.3.2.

- [Behaviour found by testing](#behaviour-found-by-testing)
- [Reading EuroScope's code](#reading-euroscopes-code)
- [The map projection](#the-map-projection)
- [EuroWrapper's stereographic projection](#eurowrappers-stereographic-projection)

## Behaviour found by testing

### Radar area and display area

- `GetRadarArea()` excludes the toolbar and chat lines. Only the chat tab labels (one row per message handler) overlap its bottom, hence `ChatTabsHeight`.
- `SetDisplayArea` makes the view cover the given area, growing it to the view's aspect, so an area with the radar area's exact aspect maps one-to-one ([how](#how-the-display-area-is-set)).
- Without the plug-in, the startup ASR's area is widened to the dialog's initial shape and kept. So the layout reopens the ASR through fast key 1 (`F1`, then `WM_CHAR '1'`) after sizing the window. Notes on the fast-key path and `.dcenter` live in the comments of `toolbar/src/EWLayout.Core/LayoutRunner.cs` and `Native.cs`, and the resize patch's in `patcher/src/EWPatcher.Core/BorderlessPatch.cs`.
- A window's border can still change after the first move during startup. `PlaceClient` re-measures, and the layout re-checks every window at the end.

### Commands

- The SDK has no call for `.dcenter` or any other EuroScope command. The plug-in types into its own command line (`CommandLine.cpp`): `WM_SETTEXT` on the command edit (id 1003), then a posted Enter. Two commands typed in a row both run the second: the second `WM_SETTEXT` replaces the text before the first Enter is handled.
- `.dcenter <ICAO>` sets the projection centre, not just the view. Without it, an airport far from the previous centre is drawn distorted. Every airport window needs it, before `.ew view`, because `.dcenter` also moves the view. It also accepts a position, as two sector-file coordinates separated by a comma: `.dcenter N059.11.38.040,E011.06.01.440`.
- Unknown commands (and `.dcenter` with an unknown ICAO) stay in the command line and post no message.

### Lists, panels and the chat area

- EuroScope's own lists (SIL, SEL, DEP, ARR, FP, CONFLICT, PILOTING) have `m_Visible`/`m_X`/`m_Y` per section in the files the profile's `Settingsfile<LIST>` lines name. Plug-in lists (TopSky's SECTOR LIST etc.) are `<plug-in>:ACList/<title>/m_Visible` lines in `SettingsfilePLUGINS`. The METAR, controller and aircraft panels are flags in `SettingsfileSCREEN`. The SDK cannot show or hide them, so EW windows get edited copies (`ProfileFiles.WriteSettingsCopies`), which also apply `AirportSettings`.
- The chat area: the SDK can only read it (`GetChatArea`), and plug-ins draw before it. Its handlers' display levels are the 17 `m_*Level` lines of the plain `Settingsfile` (`General.txt`). Airport windows default to 0, but tested live, that doesn't keep the chat closed: it opens at startup on the selected "Message" handler, and level 0 only drops confirmation (an Error at level 4 is marked unconfirmed, at 0 not). Esc collapses it, posted as `WM_KEYDOWN VK_ESCAPE` to the command edit; the plug-in does so once per window, on the first refresh after its ASR loads (`Plugin::collapseStartupChat`), and tested live the chat then stays collapsed through the startup messages. A plug-in message with `ShowHandler` adds a tab but leaves a collapsed chat collapsed. 3.2.3.2 has no setting for its height. `m_MetarListX`/`m_MetarListY` in `SettingsfileSCREEN` place the METAR panel.
- The plug-in's messages appear in a "EuroWrapper" chat tab, which is not selected by default.

#### Removing the bottom strip (machine code, not built or tested)

Read offline from the installed (resize-patched) `EuroScope.exe`; VAs at image base 0x400000. Spot-checked: the bytes at 0x43DA9C, 0x43DAB0, 0x43582D and 0x449089 match.

- Dialog 130 has five controls: 1002 "Prompt" (static), 1003 the command edit, 1004 "Message" (static), 1007 (static hosting the radar `CChxWindow`), 1102 (hidden edit). OnSize (0x449010) lays them out from the client size W×H and the edit's height Ah on every WM_SIZE: 1007 and the active radar window get `0,0,W,H−Ah−1`, the three controls the bottom row (edit from x = Prompt's width to W/3, "Message" from W/3). Win32 moves are therefore undone by the next resize.
- The chat is painted in the radar window: 0x43D990 sets the SDK's chat top (screen+0x3D0) to `height − 5`, and, if the dialog's chat-open byte (+0xB0) is set, `height − 4·lineheight − 10`, then draws 4 hard-coded lines. The dialog constructor (0x4462E6) sets that byte, so the chat opens at startup; Esc clears it (0x44B5C0, 0x449643); incoming messages set it again (0x46D3FB, 0x46D45B). The handler tabs (0x435780) are drawn whatever the byte, upward from the chat top. Nothing here reads a setting.
- A plug-in could remove the whole strip in its own process only by patching 14 bytes in memory (verify each original byte first; RVA = VA − 0x400000, ASLR): chat 0x43DA9C `83 E8 05`→`83 E8 00`, 0x43DAB7 `0F 84 D8 19 00 00`→`90 E9 D8 19 00 00`, tabs 0x43582D `0F 84 93 00 00 00`→`E9 CD 02 00 00 90`; command bar in OnSize 0x449089 `8B 45 F0`→`31 C0 90`, 0x449092 `2B 45 F8`→`90 90 90`, 0x449098 `48`→`90`, 0x4490B6 `8B 4D F0 2B 4D F8`→`31 C9 90 90 90 90`, 0x4490BE `49`→`90`, 0x4490E9 `8B 45 F0 2B 45 F8`→`31 C0 90 90 90 90`, 0x449113 `2B 7D F8`→`2B FF 90`, 0x449143 `2B 75 F8`→`2B F6 90`; then send the dialog a WM_SIZE. Risk: the chat is hidden, not closed, so text typed without "." could go to a chat handler unseen; Esc on reopening, or patching 0x46D3FB/0x46D45B, would prevent that. Unverified: that input still reaches the edit placed below the client area.

#### Hiding the command row or the whole strip, switchable from the plug-in

EWPatcher's "Hideable status line" patch (`HideableStatusLine`, `HideableStatusLinePatch.cs`; it requires Borderless, whose pre-hook its WindowProc entry chains to, and keeps its caves at the end of Borderless's 0x400 bytes of `.esrsz`), switched by the plug-in's `.ew statusline shown|chatonly|hidden` (`plugin/src/StatusLine.cpp`) and the toolbar's `AirportStatusLine`. Used instead of the in-memory patch above. It has two levels: hide only the command row (Prompt, edit, "Message"), or the whole strip (also the chat lines and handler tabs). Read offline from the installed exe like the section above, with the same addresses. The bytes below were written into a running, resize-patched sandbox EuroScope (base + RVA, each original byte checked first) and tested there; see the last bullet.

- **Move the row out of view; don't hide it.** `CEuroScopeDlg::PreTranslateMessage` handles Tab, Home, Esc, Insert, the arrows and PgUp/PgDn (0x449428–0x449C20) only while `IsWindowVisible(edit)` (`[dlg+0x308]`). 0x44A5D0 shows Prompt, edit and "Message" with `ShowWindow(SW_SHOW)` and focuses the edit whenever Prompt is hidden; it runs on F7 (0x4497D5) and from 0x445AE0. So an `SW_HIDE`d row loses those keys and comes back on F7. A visible edit placed outside the client area keeps the focus and receives keys, and it is still the control that `WM_SETTEXT` + Enter (`CommandLine.cpp`) reach. EuroScope uses MFC from `mfc140.dll` by ordinal; 0x53C304, 0x53C310 and 0x53C4A8 are its thunks for `CWnd::MoveWindow`, `ShowWindow` and `SetFocus`. `SetFocus` is not in the exe's own imports.
- **No other site.** An ASR switch (0x466B80) sizes the new screen window from `GetClientRect` of control 1007 (`[dlg+0x188]`, 0x466C0B), which OnSize placed.
- **Mode flag.** One dword per process at 0x5CFE20. It sits past `.data`'s VirtualSize (0x15E20) in the section's last page, so it is zero at load, writable and unreferenced (no instruction addresses 0x5CFE20–0x5CFFFF). Raise `.data`'s VirtualSize to 0x15E24 (file offset 0x268) to claim it. Values: 0 = the patcher's default (a byte in `.esrsz`), 1 = show all, 2 = hide the command row, 3 = hide the strip. The caves read it position-independently (`call`/`pop`, like the existing hooks).
- **Plug-in switch.** The dialog answers private message 0xBE57 (in the WM_APP range EuroScope compares only 0x8003…, 0x80FE, 0x8100… and 0x8CF9): it stores `wParam` as the mode and returns 0x5745 ("EW"), so the plug-in can tell a patched exe (an unpatched dialog returns 0). A new entry at `.esrsz`+0x3A0 handles it and jumps to the existing pre-hook at +0x00 for every other message; the vtable WindowProc slot 0x57AF10 points to the entry (0x78D3A0 instead of 0x78D000; the loader relocates it). The plug-in then sends the dialog `WM_SIZE` with its client size and redraws the radar. It finds the dialog as `GetParent` of the command edit, which `CommandLine.cpp` already finds.
- **Hook sites** (`.esrsz` has 0x110 bytes free at +0x2F0; each cave ends with `ret`):
  1. Command row, OnSize 0x449089: `8B 45 F0 8D 8B 68 01 00 00` (`mov eax,[ebp-10h]` / `lea ecx,[ebx+168h]`) → `call cave` + 4 × `90`. If the mode hides the row, the cave adds Ah + 1 (`[ebp-8] − [ebp-10h] + 1`) to H in both `edi` and `[ebp-2Ch]`, then runs the two replaced instructions. OnSize then gives 1007 and the radar `0,0,W,H` and puts the row at y = H+1 (edit) and H+2 (Prompt, "Message"), below the client area, at its usual size. The cave may clobber `edx` and `esi` (reloaded at 0x449095); `ebx` is the dialog.
  2. Chat lines, 0x43DAB0: `80 B8 B0 00 00 00 00 0F 84 D8 19 00 00` (`cmp byte [eax+0B0h],0` / `je 43F495h`) → `call cave`, `0F 84 DA 19 00 00`, `90 90`. `eax` is the dialog (`AfxGetApp()->m_pMainWnd`). For mode 3 the cave sets the chat top to the full height (`ecx = [ebp-154h]`, `[ecx+3D0h] = [edi+4]`) and returns with ZF set; otherwise it returns the original `cmp`'s flags. `eax`, `ecx` and `edx` are reloaded on both paths.
  3. Handler tabs, 0x435826: `80 B8 40 01 00 00 00 0F 84 93 00 00 00` → `call cave`, `0F 84 95 00 00 00`, `90 90`. For mode 3 the cave adds 0x2D4 to its return address (0x43582B → 0x435AFF, the function's epilogue, which the original also reaches when there are no handlers); otherwise it returns the original `cmp`'s flags. `[ebx+500h]` (set to 0 at 0x435811) then stays 0.
- **Assembled** (keystone, at the VAs given; `.esrsz` = 0x78D000):
  - getMode +0x2F0 (mode in `eax`, keeps the rest): `52E8000000005A8B822A2BE4FF85C075070FB682060100005AC3`
  - OnSize cave +0x310: `E8DBFFFFFF83F802720C8B45F82B45F04001C70145D48B45F08D8B68010000C3`
  - chat cave +0x340: `50E8AAFFFFFF83F8035875148B8DACFEFFFF528B57048991D00300005A31C9C380B8B000000000C3`
  - tabs cave +0x370: `50E87AFFFFFF83F803587508810424D4020000C380B84001000000C3`
  - entry +0x3A0: `817C240457BE00000F8552FCFFFFE8000000005A8B44240889826D2AE4FFB845570000C20C00`
  - default mode +0x3FC: one byte, left `00` (shown) by the patcher, so windows without the EW plug-in keep their status line
  - hooks: 0x449089 `E882423400 90909090`; 0x43DAB0 `E88BF83400 0F84DA190000 9090`; 0x435826 `E8457B3500 0F8495000000 9090`.
- **EW layout.** The strip is part of EW's framing: `CommandBarHeight` (21) in `Packer`/`ProfileFiles`, and `ChatTabsHeight` (40), which `.ew view` gets. Windows in mode 2 need `CommandBarHeight` 0, and in mode 3 also `ChatTabsHeight` 0 (`LayoutSettings.AirportCommandBarHeight`/`AirportChatTabsHeight`). Switching the mode changes the radar height; the plug-in's screen re-applies its view whenever the radar area changes, so nothing else is needed.
- **Risks.** In modes 2 and 3 the typed text is invisible. Text without "." still goes to the selected chat handler on Enter, unseen (in mode 3 even the chat that incoming messages reopen is not drawn). A plug-in could switch to mode 1 while the edit holds text (`GetWindowTextLength` on each timer) and back when it empties; each switch resizes the radar.
- **Tested live** (one sandbox `EW ENGM` window, bytes written in memory, mode set by `SendMessage` + `WM_SIZE`): every mode switch returned 0x5745. Mode 3 drew neither chat nor tabs, 1007 and the radar filled the client area (1133×1385), and the row sat at y 1386–1407 with every control still `WS_VISIBLE`; mode 2 kept the tabs at the very bottom; mode 1 restored the original layout exactly (radar 0..1364, edit at 1365). With the strip hidden: the edit kept the focus while the window was active; `WM_SETTEXT` + Enter ran `.ew status` and `.ew view` (the view re-framed); posted characters arrived as in mode 1, and Esc cleared them (its `IsWindowVisible` gate passed); a posted click on the radar, F7, and fast-key ASR switches (to the same ASR, and to another, which created a new screen window at 1133×1385) left the row hidden and the focus on the edit. Not tested: real keyboard input (only posted messages), incoming chat messages in mode 3.

### The loading screen and EWPatcher's loading notification

Read offline from copies of `EuroScope.exe.orig` and the installed exe (same bytes at every site below); VAs at image base 0x400000, file offset = VA − 0x400C00 in `.text`. `EuroScope.pdb` names the class (`CSplashScreen`, `SplashScreen.cpp`, global `theSplashScreen`); the addresses come from the exe.

- **The full-screen overlay is the main dialog, maximized.** `CEuroScopeDlg::OnInitDialog` (0x4486C0) calls `ShowWindow(SW_MAXIMIZE)` at 0x448717 (`6A 03`, file 0x47B17), so dialog 130 fills its monitor with its background, 0x1C1C1C (its `WM_CTLCOLOR` handler, 0x448600). `InitInstance` then calls `ShowWindow(SW_SHOW)` and `UpdateWindow` at 0x4451F3 (`6A 05`, file 0x445F3). It loads everything with no message loop running, then (0x4459A5) `ShowWindow(SW_SHOW)` again, destroys the splash (0x4459BD), and calls `MoveScreenToNewPosition` (0x4459DE), which `ShowWindow(SW_RESTORE)`s (0x43C620) and `MoveWindow`s (0x43CA9B) to the profile's preset. The template is 320×201 dialog units, without `WS_VISIBLE`, so the dialog stays hidden until `OnInitDialog` shows it. Nothing else moves the main window: `CWnd::MoveWindow` has no other caller in the dialog's code, and the exe imports neither `SetWindowPos` nor `MoveWindow`.
- **The pop-up is `CSplashScreen`**, a `CWnd` (0x90 bytes, vtable 0x58E260, the global at 0x5CDA68). `InitInstance` creates it at 0x4452FF with `CWnd::Create(NULL, "EuroScope Splash", WS_VISIBLE, rect, dlg, 1)` (thunk 0x53BF14, mfc140 ordinal 3258), which adds `WS_CHILD`: an 800 × (400 + 2·text height) child centred in the dialog's client area, the height measured with `GetTextExtentPoint32A("XXXX")`.
  - `OnCreate` (0x5048F0) loads bitmap 134 (800×400) into +0x84. `OnPaint` (0x504930) blits it at (0, 0) (`BitBlt`, width and height pushed at 0x5049D7 and 0x5049D2), adds 400 to the client rect's top (0x5049F9), fills the rest with 0x1C1C1C, and `TextOut`s the message at x = 0, centred vertically in that strip (0x504A65–0x504A70), in 0x4A4A4A on 0x1C1C1C (0x504A0D), in the DC's default font. Its frame: the `CPaintDC` at `ebp−74h` (`m_hDC` at `ebp−70h`), the client rect at `ebp−20h`.
  - `SetMessage(const char*)` (0x504AB0): if `IsWindow`, stores the text in the `CString` at +0x80, `InvalidateRect`, `UpdateWindow` (which paints synchronously, so it works without a message loop). Its only caller is the startup log function 0x444DA0(level, text), which also writes each line to the "Message" chat handler: "Loading settings from %s file ...", "Loading sectorfile from %s file ..." and so on. It shows only the latest line; there is no percentage or progress bar.
  - Message map 0x58E3E0: `WM_CREATE` → 0x5048F0, `WM_PAINT` → 0x504930. Its only other references are its destructor at exit (0x404A40) and `UpdateWindow` at 0x4455AC.
  - MFC's `CWnd::CreateEx(exStyle, class, name, style, x, y, w, h, hWndParent, hMenu, lpParam)` is vtable slot +0x64: mfc140's `CWnd::Create` calls that slot after OR-ing in `WS_CHILD`.

EWPatcher's **Loading notification** patch (`LoadingNotification`, `LoadingNotificationPatch.cs`, caves in `patcher/caves/LoadingNotification.asm` at `.esrsz` + 0x600; independent of the other patches) replaces both:

- **Hidden until placed.** The three `ShowWindow` calls before `MoveScreenToNewPosition` pass `SW_HIDE` (file 0x47B17, 0x445F3, 0x44DA5). Its `SW_RESTORE` call (0x43C628) goes to `restoreIfShown`, which skips it while the window is hidden. InitInstance's call to `MoveScreenToNewPosition` (0x4459DE) goes to `showAfterPlacing`, which calls it and then shows the main window (`AfxGetModuleState()->[+4]->m_pMainWnd`) if it is still hidden. A profile that maximizes the window has already shown it by then.
- **The notification.** The `Create` call (0x4452FF) goes to `createNotification`. It drops `Create`'s seven arguments (`ret 1Ch`) and calls `CreateEx` with `WS_POPUP | WS_VISIBLE | WS_BORDER` and `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`, owned by the dialog. The window is 640 px wide and as high as the splash's text strip (the rect's height − 400), 12 px in from the right and bottom of `SystemParametersInfoA(SPI_GETWORKAREA)`. Its slot is the lowest one that no visible "EuroScope Splash" window occupies (`FindWindowExA`, through `GetProcAddress`), 6 px apart. A slot is read from each window's `GetWindowRect`, so freed slots are reused.
- **Painting.** In `OnPaint`, the `BitBlt` width and height become 0, the text strip starts at the top, and the text colour is 0xC8C8C8. The `TextOut` call and the pushes before it (0x504A65) call `paintText`, which uses `DrawTextA` with `DT_PATH_ELLIPSIS | DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX`, 10 px in from each side. A long path then keeps its start and its file name ("Loading sectorfile extension fro...\ENOR-Norway-NC_…ese file ...").
- **ASLR.** The caves call EuroScope with rel32 and read the IAT relative to a `call`/`pop` base. Only `mov ecx, offset theSplashScreen` before the `Create` call is relocated, and the patch leaves it alone. `RelocationTests` checks every in-place site of every patch against the exe's base relocations (Borderless's vtable slot is the one site meant to be relocated).
- **Tested live** on 2026-12-07 in a sandbox: a patched copy of the EuroScope folder (Borderless, HideableStatusLine, LoadingNotification), and the profile copied with `m_AutoProxyMode:0`.
  - Started directly, one window or three at once: no full-screen window. The notifications sat at (2788,1348)-(3428,1380), then 38 px apart above it, in start order, even for processes started within half a second of each other. Each had the expected styles, and kept them while the copied profile's sector-file prompt ("New sectorfile … is loaded. Do you want to make it the active sectorfile?") stood above the hidden dialog. After "No", the main window appeared at its preset (2293,0)-(3440,1392).
  - Through `EWLayout --settings` (main, ENGM, ENBR, ENVA), with a WinEvent hook logging every show and move: each notification hid, then the hidden dialog moved to its preset, then it was shown there. No window was ever shown at the template's position or maximized. EW then placed and framed each window as before, and the layout took 10 s.
  - Captured with `PrintWindow`: light grey text on 0x1C1C1C with a 1 px border, and the path elided in the middle.
  - `IsHungAppWindow` turns true after 5 s of loading (no message loop), as it does for the maximized dialog without the patch. No ghost window appeared.
  - Not tested: real mouse and keyboard input during loading, a second monitor (the work area is the primary monitor's), and DPI scaling other than 100%.

### Processes

- EW windows are recognised by command line: `EuroScope.exe "<profile folder>\EW\<ICAO>.prf"`, and `EW\main.prf` for the main window (a copy of the main profile opening `MainASR`, `Norway RADAR.asr`). The user's profile gives paths with a leading backslash, relative to its folder; EW's profiles sit one folder down, so they carry every path in full. Their ASRs name the sector file EW measured the airport in: an ASR naming another makes EuroScope ask at start-up which one to make active, which stalls the layout.
- A profile copied elsewhere still connects: a test window started from a sandbox copy of the main profile came up connected through the user's running session, with live traffic.

## Reading EuroScope's code

`EuroScope.exe` is a 32-bit MFC program. Its map drawing lives in `CacheXDll.dll` (classes named `CChx...`). Both ship with PDB files in the EuroScope folder, and so does `EuroScopePlugInDll.dll`, the SDK's side of the plug-in interface.

- `CacheXDll.pdb` and `EuroScopePlugInDll.pdb` match their DLLs.
- `EuroScope.pdb` is from a **different build** than the installed 3.2.3.2: its addresses are off by a delta that changes through the file (+0x2120 around `EuroScopeCoord.obj`, about +0x19B0 at `CEuroScopeDlg::OnSize`). Function names can still be matched to the exe by their length: a run of functions from one object file keeps its sequence of lengths.
- `EuroScope.exe` is built for ASLR (`DllCharacteristics` 0x8140, with DYNAMIC_BASE). Addresses below are virtual addresses at the preferred base 0x400000; at run time, use the module base plus the RVA (address − 0x400000).
- Read only a copy. The user's EuroScope is usually running, and `EWPatcher.exe` is what changes the installed exe.

## The map projection

### EuroScope draws on a flat plane

Positions are `CEuroScopeCoord`: `double lon` at +0, `double lat` at +8 (degrees), `bool valid` at +0x10. The map plane is `CChxCoord`: `double x, y` in nautical miles east and north of the projection centre. A `CChxTrans` from `CacheXDll` (move, magnify, rotate) then maps the plane to pixels.

| Function | Address | What it does |
|---|---|---|
| `CEuroScopeCoord::UseAsReference` | 0x440E70 | `refLon = lon`, `refLat = lat`, `kx = 60·cos(refLat)` |
| `CEuroScopeCoord::GetAsChxCoord` | 0x440700 | `x = (lon − refLon)·kx`, `y = (lat − refLat)·ky`; (0, 0) when not valid |
| `CEuroScopeCoord::LoadFromScreenCoord` | 0x440940 | the inverse; sets `valid` |

The globals are `refLon` 0x5BF8B0, `refLat` 0x5BF8B8, `kx` 0x5BA090 and `ky` 0x5BA098 (always 60). That makes EuroScope's projection **equirectangular**: one degree of latitude is 60 NM, and longitude is scaled for the centre's latitude only. Meridians are vertical and parallel everywhere.

- Only these three functions read or write the four globals: nothing has the formula inlined. `GetAsChxCoord` has 124 callers and `LoadFromScreenCoord` 32. They include the SDK's `ConvertCoordFromPositionToPixel` and `ConvertCoordFromPixelToPosition`, which TopSky and other plug-ins use. So these two functions are the whole projection.
- `UseAsReference` is called by `.dcenter` (`CEuroScopeDlg::_CompileDisplayCenterCommand`, 0x44CC00), and when a sector file or ASR loads.
- The globals are per process, so each EuroScope window has its own projection centre.

### Map geometry is cached projected

`.dcenter` calls `UseAsReference`, then `CAirspaceSectors::RebuildChxElements` (0x422820) and `CSectorFileRadarSection::RebuildChxElements` (0x4C3EC0). The sector map is kept as plane coordinates, computed once. A projection change therefore needs a `.dcenter` for the map to follow; aircraft and plug-in drawings follow at once.

### Distances, bearings and vectors are already spherical

| Function | Address | Formula |
|---|---|---|
| `CEuroScopeCoord::DistanceTo` | 0x4405C0 | haversine, Earth radius 3438 NM |
| `CEuroScopeCoord::AngleTo` | 0x440480 | initial great-circle bearing (atan2), true, 0–360 |
| `CEuroScopeCoord::Move` | 0x440CF0 | the direct problem: position at a bearing and distance |
| SDK `CPosition::DistanceTo`, `DirectionTo` | in `EuroScopePlugInDll.dll` | spherical; `DirectionTo` then asks EuroScope to apply magnetic variation |

- Speed vectors and leader lines (`_DrawLeaderLineStraightNM` and `...Min`) compute the end point with `Move`, then project it. They follow whatever projection is in place.
- Range rings (`_ShowRings`) project the centre and draw a GDI `Arc` whose radius is `ConvertLength(NM)`: a true circle in the plane.
- `CAngleUtils::PointAndEdgeDistance` finds the foot point in the plane, then measures with `DistanceTo`.
- Lines between two map points are straight in the plane.

So EuroScope's numbers are right, and only the drawing is distorted. With the centre at ENGM, the flat projection draws:

| Airport | Distance from ENGM | Worst heading error | East–west scale |
|---|---|---|---|
| ENVA | 196 NM | 3.1° | +11% |
| EKCH | 279 NM | 3.7° | −12% |
| ENBO | 433 NM | 7.2° | +29% |
| ENTC | 602 NM | 10.2° | +43% |

An EW airport window is centred on its airport, so it stays within about 1° near the airport.

### How the display area is set

The SDK's `SetDisplayArea` (0x49D310) turns each corner into a `CEuroScopeCoord` with `LoadFromFloatValues` (0x440900), projects both with `GetAsChxCoord`, and gives the plane rectangle to `CChxView::SetDisplayArea`. `LoadFromFloatValues` adds two more globals, 0x5BF8C0/C8. They are written only by a typed command (0x4BA4C0), and are normally 0. `GetDisplayArea` converts back with `LoadFromScreenCoord`.

The flat `.ew view` (`Geo.cpp`) spans longitude with the view's own latitude, but EuroScope's flat plane scales longitude by the projection centre's. A view far from the centre therefore gets a box too wide for its window, and `SetDisplayArea` grows the height to match: 5° north of the centre (65.5° N around ENGM) the window shows about 1.2 times too much. EW never meets this: airport windows are `.dcenter`ed on their airport, and the main window gets no view. The stereographic framing lays the frame out in the plane and has no such error.

The plane rectangle is what EuroScope keeps. A lat/lon box is a rectangle in the plane only under the flat projection, so under any other projection a display area must be laid out in the plane first, and its corners converted back.

## EuroWrapper's stereographic projection

EWPatcher's **Stereographic** patch ("Globe-correct map", with or without Borderless) makes `EuroScope.exe` draw with a stereographic projection centred on the `.dcenter` point, in every window started from it, EW or not, from the first frame. Nothing switches at run time: the code is in the exe. `patcher/caves/Stereographic.asm` is the source (`mise run caves` assembles it and prints the bytes `StereographicPatch.cs` carries), `plugin/src/Projection.cpp` the same maths in C++ (SDK-free, unit-tested), and `plugin/src/ExeProjection.cpp` how the plug-in tells which projection the exe has.

**Why stereographic.** It is conformal: headings and angles are true everywhere on the map, and circles stay circles. Real radar displays use it. The scale grows away from the centre by `1/cos²(c/2)` for an angular distance `c`: +0.2% at 300 NM, +0.8% at ENTC from ENGM. The cost: north tilts across the map, because meridians converge (about 7° at Tromsø with the centre at ENGM). That is how the Earth looks from above the centre.

**How it works.**

- **Entry points.** `GetAsChxCoord` (0x440700, file offset 0x3FB00) and `LoadFromScreenCoord` (0x440940, file offset 0x3FD40) start with `E9 rel32` to two caves at `.esrsz` + 0x800 and + 0x8B0. Every projection in EuroScope goes through them (above), so the sector cache built at load, aircraft, tags, vectors, the SDK's `ConvertCoordFromPositionToPixel`/`...PixelToPosition` (TopSky and every other plug-in), `SetDisplayArea`/`GetDisplayArea` and mouse clicks are all stereographic. `UseAsReference` is unchanged: it still sets `refLon`/`refLat`, which the caves read; `kx`/`ky` go unused. A `.dcenter` re-projects the cached map around the new centre, as it always did.
- **Relocations.** The originals' absolute operands (offsets 26/34/51/59 and 20/28/40/48) have base relocations; the 5-byte jumps at offset 0 stay clear of them. The caves use no absolute addresses (`.esrsz` has no relocations): they reach `refLon`/`refLat` and their constants from a `call`/`pop` base. `mise run caves` refuses output that needs relocations.
- **Maths.** x87 only: `fsincos`, `fpatan` (atan2, and asin as `atan2(v, √max(0, 1−v²))`, which also clamps), `fsqrt`, `fprem1` (the IEEE remainder that `std::remainder` is). No imports, no writable state: the centre's sin/cos are recomputed on every call, so nothing can go stale. The constants are the bit patterns `Projection.cpp` uses: Earth radius 60·180/π NM (the flat projection's scale at the centre, so the zoom is the same), points beyond 170° drawn as if 170° away (keeps pixels inside GDI's range), longitudes in (−180°, 180°]. Calling convention as the originals: `__thiscall`, `ret 4`; forward gives (0, 0) for an invalid position, the inverse sets `valid`.
- **Section.** Each patch owns a fixed range of `.esrsz` (`PatchSection.cs`): Borderless +0x000…+0x3FF (the strip design above claims +0x2F0…+0x3FC of it), LoadingNotification +0x600…+0x7CB, Stereographic +0x800…+0xB50. The section ends with the highest range in use, rounded to the 0x200 file alignment: 0x400 with Borderless alone, as before, 0x800 with LoadingNotification, 0xC00 with Stereographic. `SizeOfImage` already covers the page.
- **The centre follows a drag.** A drag only shifts the bitmap (above). The patch re-centres on the view's centre on release, and the **FollowDrag** patch (FollowDragPatch.cs, needs Stereographic) also while dragging:
  - The re-centre runs `.dcenter`'s sequence on the view's centre: corners saved, `UseAsReference`, both rebuilds, `0x467710(0)`, corners projected again. Then it gives the view its own size back, centred on (0, 0), through `SetDisplayArea` (vtable slot 2). `.dcenter`'s corner round trip alone would grow the area: under the new centre north tilts, and `SetDisplayArea` widens the box around the tilted corners to the window's shape. A first version without this hopped and zoomed out a little with every re-centre. `Refresh` and `SetDisplayArea` only invalidate, so the window shows the dragged bitmap until a single repaint. Without a sector file (`[0x5C79F4]` = 0), nothing happens.
  - While dragging, with FollowDrag: the mouse move's `jmp 0x443329` after `SetMainBitmapOffset` (0x442BE7, file offset 0x41FE7) jumps to a cave. Its code is in Stereographic's range, unused without FollowDrag, whose own range is empty. It re-centres when the cursor is 16 px or more from the drag's anchor, and 100 ms or more have passed since the last re-centre ended. Then it anchors the drag on the cursor, as the wheel zoom does mid-drag (0x44354A): `handler+0x20` gets the pixel, and `handler+0x10` the plane point from the view's pixel → plane transformation (`view+0x208`). The time is the low dword of `KUSER_SHARED_DATA.InterruptTime` (0x7FFE0008, 100 ns), kept in the last dword of `.data`'s last page (0x5CFFFC). The loader maps that page whole, writable and zeroed, but `.data`'s VirtualSize ends at 0x5CFE20, or 0x5CFE24 with HideableStatusLine; `.esrsz` is read-only.
  - On release: `movups xmm0, [esi+70h]` and `push 0` (0x4442B1, file offset 0x436B1) jump to a cave before EuroScope's `SetMainBitmapOffset(area, 0, 0)` and `Refresh`. The cave re-centres, then redoes the two instructions.
  - None of the replaced instructions is relocated.
- **Plug-in.** `ExeProjection` reads the two entry points once: the original code (`Flat`), the patcher's jumps (`Stereographic`) or anything else (`Unrecognised`, framed flat). `.ew view` lays the frame out in that plane. `.ew status` shows the projection, its centre and a pixel → position → pixel round trip, which runs both functions as a mouse click on the map does. Without the plug-in the map is still stereographic; only EW's framing needs it.

**Tested offline.** The patcher's tests write patched copies and run `plugin/bin/EWPluginTests.exe --exe <copy> flat|stereographic`, which loads the copy with `LoadLibraryExW(DONT_RESOLVE_DLL_REFERENCES)` (mapped and relocated away from 0x400000, nothing run), sets `refLon`/`refLat` as `.dcenter` would, and calls both functions through their original addresses for 4 750 points around five centres (Gardermoen, Tromsø, Sydney, the antimeridian, 88° N), the origin and an invalid position. Both agree with `Stereographic` to 1e-9; thousands of calls in a row show no x87 register is left behind. Swapping one `fsubrp` for `fsubp` fails 4 752 checks. Borderless and original copies are recognised as flat and match `Equirectangular`.

**Tested live** on 2026-12-07 with the patch, in a sandbox: a copy of the EuroScope folder with both patches, and the profile copied with `m_AutoProxyMode:0`. `EWLayout --settings` opened main, ENGM and ENTC from it; every window was borderless and resizable, came up framed, and answered the channel. Read from the processes' memory: `GetAsChxCoord` starts with the jump (`E9FBCC3400`) in each, the original code in a Borderless-only copy, and the centre is ENGM in the main windows and ENTC in its own. The same main profile in the two copies, each sent `.ew view` on the projection centre at the same scale, draws the area around the centre identically; further out the stereographic one shows meridians and boundaries converging and northern Norway without its east–west stretch.

Earlier, on 2026-12-06, with the plug-in's run-time hook, which had the same maths, with TopSky, in a window showing all of Norway and one framed on Tromsø, with live traffic: TopSky's maps, EuroScope's sector map, tags, speed vectors and history dots all switched together; the round trip returned the same pixel; at Tromsø, the airspace around ENTC lost its 43% east–west stretch, and the runway centrelines lined up with the runways. Not tested yet with the patch: live traffic and TopSky (the sandbox ran without a connection), `.ew status` (its chat line stays hidden while the chat is collapsed), and clicking and measuring with TopSky's own tools.

**Limits.**

- Only EuroScope 3.2.3.2. The mode covers every EuroScope started from that exe; switching back means re-patching with EuroScope closed. A plug-in that hooks the same two functions conflicts with it.
- Plug-ins that draw at a fixed screen angle, assuming north is straight up, are off by the north tilt away from the centre.
- Lines between two map points are chords, not great circles (calculated, not measured). A great circle is straight if it passes through the centre, otherwise a circle of radius 2R/sin δ, where δ is its closest angular distance to the centre, so a chord of length L misses it by at most `L²·sin δ / (16R)` (R = 3438 NM). A line visible in a window passes within the window's half-size of its centre, which bounds the error: 300 NM at δ = 8° (the edge of a Norway-wide main window) is 0.23 NM, about 0.3 px at that zoom; 400 NM passing 30 NM from an airport window's centre is 46 m, under a pixel there. The flat projection misses by NM (a 300 NM east–west line at 65° N: 6.8 NM). Two ways to remove it, not taken:
  - Densify when the map is built: it is `CChxLine` (`AddCoord(CChxCoord, int)`) and `CChxPolygon` objects in `CacheXDll.dll` (exported names), filled with projected points by `RebuildChxElements`. Splitting where the error exceeds 0.005 NM gives a 200 NM line at δ = 10° 5 pieces, most sector lines none. Needs reverse-engineering of the build loops or a patch to `CacheXDll.dll`, and leaves TopSky's maps (projected per vertex, drawn in pixels), route lines and other live drawings as chords.
  - Gnomonic instead of stereographic: every straight line is a great circle, for EuroScope and every plug-in, by changing only the caves' formula. It is not conformal: at 600 NM headings are off by up to 0.9° and the radial scale by +3%.
- The cache follows the centre (read from the exe's calls, 2026-12-07). Only `UseAsReference` writes `refLon`/`refLat`. It has four callers. Three of them call both `RebuildChxElements` right after: `.dcenter` (0x44CC3C) and the two sector-file loaders, 0x4B7D05 ("Last loaded sectorfile", at start-up) and 0x4BA570 ("Last loaded sector file"). The fourth, 0x4BCD30, is the sector file's `[INFO]` line parser (a virtual call, with a line counter at `this+0x64` and a switch on it). On the longitude line it parses the centre into `this+0x28` and calls `UseAsReference`, unless the global 0x5C7A2C is 2 or more (no code writes it directly). The loaders run that parser (0x4B8260), then set the centre again from the sector's stored centre (`sector+0x98`) and rebuild. So the parser's call is overwritten, with one exception: 0x4BA570 re-centres only if the file it loaded is the active sector (`[0x5C79F4]`). Loading a sector that isn't active can therefore move the centre without a rebuild. The other rebuilds leave the centre alone: the settings dialog (0x471DB2), the `.ese` loader (0x4B7F20) and 0x50A4B5.
- `.dcenter` keeps each view's area. Before the re-centre, 0x467E90 runs over every screen in the list at 0x5C3EA8 and stores the two corners of its display area as positions (0x467F10: `LoadFromScreenCoord` into `screen+0x168` and `+0x180`). After the rebuilds, 0x466630 projects them again with the new centre and passes them to the view's `SetDisplayArea` (vtable slot 2 of `screen+0x1BC`). Under the stereographic patch, re-centring on the view's own centre therefore changes only the map's distortion, not what the window shows.
- Panning is a bitmap shift. While the mouse drags, the window is in pan state (`[edi+44] == 5` in 0x443360/0x443EE0) and only moves the bitmap it already drew (`CChxView::SetMainBitmapOffset`). On release (0x4442B1) it resets the offset and redraws once (`CChxView::Refresh`).
- Measured on 2026-12-07, in the UI thread's CPU cycles, with the main window's client area at 2279×1385 showing all of Norway, with TopSky and the ENOR sector file (11 MB), and with no connection: a redraw (`.ew view`) took about 50 ms, and `.dcenter` (rebuild plus redraw) about 70 ms. Rebuilding the map costs about 20 ms, and the redraw costs the rest. A centre that follows the mouse during a drag would therefore manage about 14 frames per second at that zoom.
