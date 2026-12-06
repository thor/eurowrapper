# What EuroWrapper knows about EuroScope

EuroScope 3.2.3.2 is closed source, and its plug-in SDK (`EuroScopePlugIn.h`) covers only part of what EuroWrapper needs. This page collects what was found by testing EuroScope and by reading its machine code. Everything here is specific to 3.2.3.2.

- [Behaviour found by testing](#behaviour-found-by-testing)
- [Reading EuroScope's code](#reading-euroscopes-code)
- [The map projection](#the-map-projection)
- [EuroWrapper's stereographic projection](#eurowrappers-stereographic-projection)

## Behaviour found by testing

### Radar area and display area

- `GetRadarArea()` excludes the toolbar and chat lines. Only the chat tab labels (one row per message handler) overlap its bottom, hence `ChatTabsHeight`.
- `SetDisplayArea` makes the view cover the given area, growing it to the view's aspect. An area computed with the radar area's exact aspect therefore maps one-to-one. How it does that is under [The map projection](#how-the-display-area-is-set).
- Without the plug-in, the startup ASR's area is widened to the dialog's initial shape and kept. So the layout reopens the ASR through fast key 1 (`F1`, then `WM_CHAR '1'`) after sizing the window. Notes on the fast-key path and `.dcenter` live in the comments of `toolbar/src/EWLayout.Core/LayoutRunner.cs` and `Native.cs`, and the resize patch's in `patcher/src/EWPatcher.Core/PatchSites.cs`.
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

#### Hiding the command row or the whole strip, switchable from the plug-in (tested live in memory; not yet in the patcher)

A patcher option instead of the in-memory patch above. It has two levels: hide only the command row (Prompt, edit, "Message"), or the whole strip (also the chat lines and handler tabs). Read offline from the installed exe like the section above, with the same addresses. The bytes below were written into a running, resize-patched sandbox EuroScope (base + RVA, each original byte checked first) and tested there; see the last bullet.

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
  - default mode +0x3FC: one byte (`03` hides the strip)
  - hooks: 0x449089 `E882423400 90909090`; 0x43DAB0 `E88BF83400 0F84DA190000 9090`; 0x435826 `E8457B3500 0F8495000000 9090`.
- **EW layout.** The strip is part of EW's framing: `CommandBarHeight` (21) in `Packer`/`ProfileFiles`, and `ChatTabsHeight` (40), which `.ew view` gets. Windows in mode 2 need `CommandBarHeight` 0, and in mode 3 also `ChatTabsHeight` 0. Switching the mode changes the radar height, so the plug-in must re-frame (`.ew view`) after it.
- **Risks.** In modes 2 and 3 the typed text is invisible. Text without "." still goes to the selected chat handler on Enter, unseen (in mode 3 even the chat that incoming messages reopen is not drawn). A plug-in could switch to mode 1 while the edit holds text (`GetWindowTextLength` on each timer) and back when it empties; each switch resizes the radar.
- **Tested live** (one sandbox `EW ENGM` window, bytes written in memory, mode set by `SendMessage` + `WM_SIZE`): every mode switch returned 0x5745. Mode 3 drew neither chat nor tabs, 1007 and the radar filled the client area (1133×1385), and the row sat at y 1386–1407 with every control still `WS_VISIBLE`; mode 2 kept the tabs at the very bottom; mode 1 restored the original layout exactly (radar 0..1364, edit at 1365). With the strip hidden: the edit kept the focus while the window was active; `WM_SETTEXT` + Enter ran `.ew status` and `.ew view` (the view re-framed); posted characters arrived as in mode 1, and Esc cleared them (its `IsWindowVisible` gate passed); a posted click on the radar, F7, and fast-key ASR switches (to the same ASR, and to another, which created a new screen window at 1133×1385) left the row hidden and the focus on the edit. Not tested: real keyboard input (only posted messages), incoming chat messages in mode 3.

### Processes

- EW windows are recognised by command line: `EuroScope.exe "<profile folder>\EW <ICAO>.prf"`, and `EW main.prf` for the main window (a copy of the main profile opening `MainAsr`, `Norway RADAR.asr`). Main windows started by PowerShell versions from before `EW main.prf` are no longer recognised; close them by hand.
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

The plane rectangle is what EuroScope keeps. A lat/lon box is a rectangle in the plane only under the flat projection, so under any other projection a display area must be laid out in the plane first, and its corners converted back.

## EuroWrapper's stereographic projection

`.ew projection stereo` makes a window draw with a stereographic projection centred on the same `.dcenter` point; `.ew projection flat` puts EuroScope's own back. The toolbar's "Globe-correct map (stereographic)" option sends it to every EW window. The code is in `plugin/src/ProjectionHook.cpp` (the hook), `Projection.cpp` (the maths, SDK-free and unit-tested) and `Screen.cpp` (switching and framing).

**Why stereographic.** It is conformal: headings and angles are true everywhere on the map, and circles stay circles. Real radar displays use it. The scale grows away from the centre by `1/cos²(c/2)` for an angular distance `c`: +0.2% at 300 NM, +0.8% at ENTC from ENGM. The cost: north tilts across the map, because meridians converge (about 7° at Tromsø with the centre at ENGM). That is how the Earth looks from above the centre.

**How it works.**

1. The plug-in checks the code of `GetAsChxCoord` and `LoadFromScreenCoord` against 3.2.3.2, byte for byte. The four absolute operands in each are first moved by the ASLR delta. A different build, or another plug-in's hook, is refused with `Unsupported` (reply 4), and the window stays flat.
2. It writes a `JMP` over the start of both functions to C++ replacements. The replacements are member functions of a struct that mirrors `CEuroScopeCoord`, so they take EuroScope's `this` in ECX and return the same way (`__thiscall`, `ret 4`).
3. The replacements read the centre from EuroScope's own `refLon`/`refLat`, so `.dcenter`, sector and ASR loading keep setting it. The Earth radius is 60·180/π NM, which keeps the scale at the centre equal to the flat projection's: switching doesn't change the zoom.
4. It types `.dcenter` with the current centre as coordinates, so the cached map is re-projected. The view is kept: `.ew view` is laid out in the plane, and a plain ASR's view is read before the switch and carried across as a plane rectangle.
5. `flat`, and unloading the plug-in, write the original bytes back.

Points more than 170° from the centre are drawn as if 170° away, which keeps their pixels inside GDI's range. `.ew status` shows the projection, its centre and a pixel → position → pixel round trip, which runs both replacements as a mouse click on the map does.

**Tested live** on 2026-12-06 with TopSky, in a window showing all of Norway and one framed on Tromsø, with live traffic:

- TopSky's maps, EuroScope's sector map, tags, speed vectors and history dots all switch together.
- Back to flat, the image is identical to the pixel.
- The round trip returns the same pixel.
- At Tromsø, the airspace around ENTC loses its 43% east–west stretch, and the runway centrelines line up with the runways.

Not tested yet: clicking and measuring with TopSky's own tools in stereo.

**Limits.**

- Only EuroScope 3.2.3.2 is recognised.
- Plug-ins that draw at a fixed screen angle, assuming north is straight up, are off by the north tilt away from the centre.
- Straight lines between two map points are not great circles, but over the length of a sector line the difference is small.
