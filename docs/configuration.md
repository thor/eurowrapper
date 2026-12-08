# Configuration

EuroWrapper reads `EW\settings.json` in your EuroScope folder (`%APPDATA%\EuroScope\EW\settings.json`). Add only what you want to change; everything else keeps its default. Paths may use variables such as `%APPDATA%`. Both the toolbar and `EWLayout.exe` accept `--settings <file>` to read another file instead.

```json
{
  "Profile": "%APPDATA%\\EuroScope\\My GND.prf",
  "FallbackGroundASR": "%APPDATA%\\EuroScope\\ASR\\Ground.asr",
  "MarginMeters": 150,
  "AirportLists": ["METAR", "DEP"]
}
```

## Settings

| Setting | What it changes |
|---|---|
| `Profile` | The profile airport windows start from. Its folder gets every file EuroWrapper writes. The only required setting; the toolbar sets it the first time. |
| `SectorProfile` | The profile whose sector file EuroWrapper measures airports with. Default: `Profile`. |
| `FallbackGroundASR` | The ASR an airport window starts from when the airport has no ASR of its own. An airport's own ASR is `<ICAO> GROUND.asr` or `<ICAO> GND.asr` in this ASR's folder; its window keeps that ASR's display type, plug-in settings and visible items. Either way, EuroWrapper sets the frame, keeps it north-up and uses the profile's sector file. Default: `MainASR`. |
| `MainProfile`, `MainASR` | The radar window's profile and ASR. `MainProfile` defaults to `Profile`, and `MainASR` to the ASR on the main profile's first fast key, or else the one it opened last. |
| `Mode` | `Fill` or `Compact`: how the screen is shared. `EWLayout.exe` only; the toolbar uses its menu. |
| `NoMain` | `true` leaves out the radar window. `EWLayout.exe` only; the toolbar uses its menu. |
| `MarginMeters` | Extra space around each airport. Default: 100. |
| `MainWidthFraction` | The radar window's width in *Compact* mode, and its minimum width in *Fill* mode (0.1 to 0.9). Default: 0.4. |
| `AirportLists` | The lists airport windows show: EuroScope lists (such as `DEP` or `SIL`), screen panels (`METAR`, `CONTROLLERS`, `AIRCRAFT`) and plug-in list titles (such as `SECTOR LIST`). Default: `["METAR"]`. |
| `AirportSettings` | EuroScope settings airport windows change, per airport (see below). |
| `NoPlugin` | `true` frames airport windows without the plug-in. |
| `AirportStatusLine` | `Shown` (default), `ChatOnly` or `Hidden`: EuroScope's status line below airport windows. The toolbar starts from it, then keeps its menu choice. |
| `EuroScope`, `PluginPath` | Where `EuroScope.exe` and `EWPlugin.dll` are. By default, `C:\Program Files (x86)\EuroScope\EuroScope.exe` and next to the toolbar. |

EuroWrapper reports a misspelt setting instead of ignoring it.

## Airport window settings

Airport windows use copies of your profile's settings files, so they can differ from the radar window, which keeps your own settings. `AirportSettings` lists the changes: `"*"` applies to every airport window, and an ICAO adds changes for one airport (`null` keeps your profile's own value). Inside, each file is named by its key in the profile: `GENERAL` for the `Settingsfile` line, then `SCREEN`, `PLUGINS`, `TAGS` and so on. Each `"name": "value"` replaces the file's `name:value` line, or adds it.

By default, EuroWrapper:

- sets every chat handler's display level in `GENERAL` (`m_MessageInfoLevel`, `m_FreqMessageLevel`, `m_PrivateMessageLevel` and the rest) to `0`, so messages need no confirmation and don't flash,
- sets `m_NeverCloseFreqChat` to `0`,
- puts the METAR panel in the top right corner with `m_MetarListX` `10000` and `m_MetarListY` `24` in `SCREEN`.

The chat area still opens when a window starts; the plug-in collapses it once, as soon as the window is ready. After that the chat is yours.

Setting `AirportSettings` replaces the whole default, so copy the parts you want to keep. This example keeps only the METAR position for every airport, and lets ENGM's window show frequency chat:

```json
{
  "AirportSettings": {
    "*":    { "SCREEN": { "m_MetarListX": "10000", "m_MetarListY": "24" },
              "GENERAL": { "m_PrivateMessageLevel": "0" } },
    "ENGM": { "GENERAL": { "m_PrivateMessageLevel": null, "m_FreqMessageLevel": "4" } }
  }
}
```

## Window measurements

`ToolbarHeight`, `MessageAreaHeight`, `CommandBarHeight`, `ChatTabsHeight`, `MinWidth`, `MinHeight`, `Gap`, `TopReserve` and `StartupTimeoutSeconds` tune how EuroWrapper measures and waits for EuroScope's windows. [`LayoutSettings.cs`](../toolbar/src/EWLayout.Core/LayoutSettings.cs) documents them.

## Files EuroWrapper writes

All in your profile's folder, all starting with `EW`:

- `EW\airports.txt` (your airport list) and `EW\state.json` (the toolbar's choices), kept between runs,
- `EW\<ICAO>.prf` and `EW\main.prf`, a profile per window, rewritten on every Apply,
- `EW\` beside your ASRs and settings files: an ASR per airport and copies of your settings files, and `EW\EWPlugin.dll` in the profile's folder, rewritten on every Apply. Only EW's windows load it; your own profiles don't.
