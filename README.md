<p align="center"><img src="logo/EW-logo.png" alt="EuroWrapper logo" width="128"></p>

# EuroWrapper

EuroWrapper turns one wide monitor into a ground controller's workstation for EuroScope. It opens a main radar window in the middle and one window per airport around it, sizes every window to fit its airport, and keeps them all at the same scale. A small toolbar lets you change the set of airports at any time.

> [!NOTE]
> EuroWrapper is highly experimental, and your mileage may vary. Please [report the issues](https://github.com/thor/eurowrapper/issues) you run into, and take care: it patches `EuroScope.exe` and drives EuroScope from the outside. If you're controlling on the network, keep an unmodified EuroScope session (no patch, no EuroWrapper) ready to fall back to.

## What you get

- **One window per airport.** Each airport window shows that airport's ground layout, framed tightly around its runways, taxiways and aprons.
- **One common scale.** Every airport window uses the same pixels per metre, so taxiways and aircraft look the same size everywhere. EuroWrapper picks the largest scale at which all your airports fit.
- **No wasted screen.** In *Fill* mode (the default), the airport windows tile the sides of the screen and the main window takes all the remaining width. In *Compact* mode, the main window keeps a fixed width and each airport window is only as large as its airport.
- **A radar main window.** The main window opens your radar ASR and uses the full screen height.
- **Clean airport windows.** Airport windows show only the METAR list. Your own list settings stay untouched.
- **Windows that stay framed.** Move or resize an airport window and it keeps its airport centred at the same scale.
- **A toolbar to steer it all.** Add and remove airports, apply the layout, and close everything from one place.
- **Your own EuroScope stays yours.** EuroWrapper only moves and closes the windows it started. It never needs administrator rights to run.

## Use cases

- **Covering several fields at once.** Watch your three busiest airports side by side while you work the radar in the middle.
- **Changing the set mid-session.** Traffic moves elsewhere? Add one airport, remove another, and press Apply. EuroWrapper closes, opens and rearranges only what changed.
- **Starting a session in one step.** Press Apply once and every window opens in its place, framed and ready.
- **Ending a session in one step.** Click × on the toolbar to close every EuroWrapper window and the toolbar itself.

## Requirements

- Windows.
- EuroScope 3.2.3.2.
- The .NET 10 Desktop Runtime, for the programs. If it's missing, Windows offers to download it the first time you open one.

Each part also has its own needs:

| Part | Needs | Good to know |
|---|---|---|
| Toolbar (`EWToolbar.exe`) and command line (`EWLayout.exe`) | A EuroScope profile with a sector file. | Lays out its windows on your widest monitor, so it pays off most on an ultrawide. Works without the plug-in and the patches, with less: see the rows below. |
| Plug-in (`EWPlugin.dll`) | The toolbar: EuroScope loads it only in EuroWrapper's windows. | Keeps airport windows framed when they resize, lets the toolbar talk to EuroScope directly, and is needed to hide the status line. |
| Patcher (`EWPatcher.exe`) | Administrator approval and EuroScope closed, each time you apply. | Changes `EuroScope.exe` itself, so a patch applies to every EuroScope you start, EuroWrapper's or not. Each patch has its own requirements: see [Setup](#setup). |

## Setup

1. **Download EuroWrapper.** From the [releases page](https://github.com/thor/eurowrapper/releases), download `EWPatcher.exe` from the latest patcher release, and `EWToolbar.exe` and `EWLayout.exe` from the latest toolbar release. Put the toolbar and `EWLayout.exe` in the same folder.

2. **Add the plug-in.** Put `EWPlugin.dll` next to `EWToolbar.exe`. The releases don't include it yet; [CONTRIBUTING.md](CONTRIBUTING.md) shows how to build it. EuroWrapper also works without the plug-in, but framing is slower and doesn't survive resizing.

3. **Patch EuroScope.** Open `EWPatcher.exe`. It shows whether `EuroScope.exe` is patched; if EuroScope isn't in `C:\Program Files (x86)\EuroScope`, pick its `EuroScope.exe`. Close EuroScope, tick the patches you want and press Apply, then approve the Windows administrator prompt. Each patch stands on its own, except where it says otherwise:
   - **Borderless window.** EuroScope's main window becomes resizable to any size, with no Windows title bar; you drag it by EuroScope's own title bar.
     - *Needs:* nothing else.
     - *Useful for:* anyone who wants to size EuroScope freely, and EuroWrapper's windows: without it, EuroScope's own toolbar doesn't stretch to their width.
   - **Hideable status line.** Lets the EuroWrapper plug-in hide the command row, or the whole status line, below a window. EuroScope looks unchanged until the plug-in asks, so your other profiles keep theirs.
     - *Needs:* Borderless window, and the plug-in to switch it.
     - *Useful for:* airport windows, which get the space (see [Hiding the status line](#hiding-the-status-line)).
   - **Globe-correct map (stereographic).** Every EuroScope window draws a stereographic map instead of a flat one.
     - *Needs:* nothing else.
     - *Useful for:* anyone covering a large area, or far from the map's centre point, EuroWrapper or not (see [Globe-correct map](#globe-correct-map)).
     - *Watch out:* it can't run alongside a plug-in that hooks the same two map functions, and plug-ins that draw assuming north is straight up are off by the map's slight north tilt away from the centre.
   - **Loading notification.** EuroScope no longer covers the screen while it loads. Its progress shows in a small notification in the lower-right corner, one above the other when several windows start at once, and each window appears when it is ready, already in place.
     - *Needs:* nothing else.
     - *Useful for:* anyone who starts EuroScope while working in other windows, and EuroWrapper, which starts several at once. It applies to every EuroScope window, EuroWrapper's or not.
     - *Watch out:* the notifications sit on the primary monitor.

   Untick all and Apply to put back the original.

   The patcher only changes the original 3.2.3.2 file, or one it patched itself. The first time it patches, it keeps the original as `EuroScope.exe.orig`.

4. **Choose your profile.** The first time you open `EWToolbar.exe`, it asks for the EuroScope profile its windows start from, and saves your choice in `EW settings.json` in your EuroScope profile folder. EuroWrapper takes the rest from that profile: its sector file, and for the main window the ASR on its first fast key (or the one it opened last). Airport windows start from the same ASR, unless an airport has its own `<ICAO> GROUND.asr` beside it. To start them from a ground ASR instead, set `Asr` (see [Configuration](#configuration)):

   ```json
   {
     "Profile": "%APPDATA%\\EuroScope\\My GND.prf",
     "Asr": "%APPDATA%\\EuroScope\\ASR\\Ground.asr"
   }
   ```

   If EuroScope isn't in `C:\Program Files (x86)\EuroScope`, add `"EuroScope"` with the path to its `EuroScope.exe`.

## Everyday use

Start `EWToolbar.exe`. You can pin it to the taskbar.

The toolbar sits on top of the screen as a small **EW** button.

- **Click EW** to expand or collapse the toolbar. **Drag EW** to move it. **Right-click EW** for more options.
- **Type an ICAO code** and press Enter to add an airport. EuroWrapper checks the code against your sector file.
- **Click ×** on an airport to remove it.
- **Press Apply** to make the windows match your list. Amber airports open, struck-through airports close, and every window moves into its new place.
- **Click × at the right end** to close every EuroWrapper window and the toolbar.

Airport colours tell you what Apply will do:

| Colour | Meaning |
|---|---|
| White | The window is open. |
| Amber | The window opens when you press Apply. |
| Red, struck through | The window closes when you press Apply. Click + to keep it. |

The right-click menu lets you:

- turn the main window on or off,
- switch between *Fill* and *Compact* layouts,
- centre airports on their reference point instead of framing their layout,
- draw every window with a globe-correct map (see the next section),
- hide the status line below the airport windows (see [Hiding the status line](#hiding-the-status-line)),
- close all EuroWrapper windows but keep the toolbar (it asks you to close the main window yourself first, as EuroScope may ask to save its session recording or settings; the airport windows then close),
- put the toolbar back in its default place,
- exit the toolbar and leave the windows open.

EuroWrapper remembers your airports and toolbar settings between sessions.

### Globe-correct map

EuroScope draws the map flat: it stretches everything east–west the further you are north or south of the map's centre point, so headings, angles and range rings drift. With the centre at Oslo Gardermoen, a heading at Tromsø can be drawn 10° off, and the airspace there is 43% too wide.

In the patcher, tick **Globe-correct map (stereographic)** and press Apply, with EuroScope closed. Every EuroScope window, EuroWrapper's or not, then draws a stereographic map from the moment it opens: headings and angles are true everywhere, circles stay circles, and distances are within 1% across all of Norway with the centre at Gardermoen. North tilts slightly away from the centre point, as on a real radar display. Untick it and Apply to get EuroScope's own map back. The EuroWrapper plug-in frames airport windows in whichever map the patcher installed; `.ew status` shows which. [docs/EuroScope.md](docs/EuroScope.md) explains how it works.

### Hiding the status line

Below the radar, EuroScope keeps a status line: the command row, the chat lines and the chat tabs. In airport windows it mostly takes space. Under **Airport status line** in the right-click menu (or `--status-line`), pick:

- **Shown**: EuroScope's own.
- **Chat only**: no command row; the chat lines and tabs stay.
- **Hidden**: no command row, chat lines or tabs.

Then press Apply. The airports get the space, and commands still work: what you type in an airport window still goes to its (now invisible) command line, and the toolbar's commands too. Text without a leading "." goes to the selected chat as usual, unseen. The main window keeps its status line, where your messages arrive. This needs the plug-in and `EuroScope.exe` patched with **Borderless window** and **Hideable status line**; without that patch the status line stays and the toolbar says so.

### From the command line

`EWLayout.exe`, next to the toolbar, does the same as Apply without the toolbar:

```cmd
EWLayout.exe ENGM ENBR ENZV   # open or update the layout; saves the list
EWLayout.exe                  # use the saved airport list
EWLayout.exe --stop           # close the airport windows, once you've closed the main window
EWLayout.exe --plan ENGM ENBR # print the layout without opening anything
```

Options: `--mode Fill|Compact`, `--no-main`, `--center`, `--no-plugin`, `--status-line Shown|ChatOnly|Hidden`, and `--settings <file>` (see below). `EWLayout.exe --help` lists them.

## Configuration

EuroWrapper reads `EW settings.json` from your EuroScope profile folder (`%APPDATA%\EuroScope`). The toolbar creates it with your `Profile` on the first run; add only what you want to change, and everything else keeps its default. Paths may use variables such as `%APPDATA%`. Both the toolbar and `EWLayout.exe` accept `--settings <file>` to read another file instead.

```json
{
  "Profile": "%APPDATA%\\EuroScope\\My GND.prf",
  "MarginMeters": 150,
  "AirportLists": ["METAR", "DEP"]
}
```

| Setting | What it changes |
|---|---|
| `Profile` | The EuroScope profile airport windows start from. Its folder gets every generated file. The only required setting. |
| `SectorProfile` | The profile whose sector file EuroWrapper measures airports with. Default: `Profile`. |
| `Asr` | The ASR airport windows start from. Default: `MainAsr`. An airport with its own `<ICAO> GROUND.asr` (or `<ICAO> GND.asr`) in the same folder starts from that one instead, with its display type, plug-in settings and visible items. EuroWrapper sets its frame, keeps it north-up and uses the profile's sector file. |
| `MainProfile`, `MainAsr` | The profile and ASR of the main window. `MainProfile` defaults to `Profile`, and `MainAsr` to the ASR on the main profile's first fast key, or else the one it opened last. |
| `Mode` | `Fill` or `Compact`: how the screen is shared. |
| `NoMain` | `true` leaves out the main window. |
| `MarginMeters` | Extra space around each airport. |
| `MainWidthFraction` | The main window's width in *Compact* mode, and its minimum width in *Fill* mode (0.1 to 0.9). |
| `AirportLists` | The lists airport windows show: EuroScope list names (such as `DEP` or `SIL`), screen panels (`METAR`, `CONTROLLERS`, `AIRCRAFT`) and plug-in list titles (such as `SECTOR LIST`). Default: `["METAR"]`. |
| `AirportSettings` | EuroScope settings airport windows change, per airport (see below). Default: chat handler display levels 0, METAR panel in the top right corner. |
| `NoPlugin` | `true` frames airport windows without the plug-in. |
| `AirportStatusLine` | `Shown` (default), `ChatOnly` or `Hidden`: EuroScope's status line below airport windows (see [Hiding the status line](#hiding-the-status-line)). The toolbar starts from it, then remembers its own menu choice. |
| `EuroScope`, `PluginPath` | Where `EuroScope.exe` and `EWPlugin.dll` are. By default, `C:\Program Files (x86)\EuroScope\EuroScope.exe` and next to the toolbar. |

### Airport window settings

Airport windows use copies of your profile's settings files, so they can differ from the main window. `AirportSettings` lists the changes: `"*"` applies to every airport window, and an ICAO adds changes for one airport (`null` keeps your profile's own value). Inside, each file is named by its key in the profile: `GENERAL` for the `Settingsfile` line, then `SCREEN`, `PLUGINS`, `TAGS` and so on. Each `"name": "value"` replaces the file's `name:value` line, or adds it. The default sets every chat handler's display level in `GENERAL` (`m_MessageInfoLevel`, `m_FreqMessageLevel`, `m_PrivateMessageLevel` and the rest) to `0`, so messages there need no confirmation and don't flash. The chat area still opens when a window starts; the EuroWrapper plug-in collapses it once, as soon as the window is ready (Esc in the command line). After that the chat is yours. It also sets `m_NeverCloseFreqChat` to `0`, and puts the METAR panel in the top right corner with `m_MetarListX` `10000` and `m_MetarListY` `24` in `SCREEN`. Your main window keeps your own settings.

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

The window measurements (`ToolbarHeight`, `MessageAreaHeight`, `CommandBarHeight`, `ChatTabsHeight`, `MinWidth`, `MinHeight`, `Gap`, `TopReserve`, `StartupTimeoutSeconds`) are documented in [`LayoutSettings.cs`](toolbar/src/EWLayout.Core/LayoutSettings.cs). A misspelt setting is reported instead of ignored.

## How it works

EuroWrapper measures each airport from your sector file, then works out the largest common scale at which every airport fits beside the main window. It writes a profile and an ASR for each window and starts EuroScope with them. All generated files start with `EW`, and EuroWrapper rewrites them on every Apply. Your own profiles, ASRs and settings files are never changed.

The EuroWrapper plug-in runs inside every EuroWrapper window. In airport windows it frames the airport as soon as the window opens and keeps it framed when the window changes size. It answers the toolbar directly, so Apply doesn't have to wait or type commands.

EuroWrapper recognises its own windows by the profile they were started with. Any EuroScope you start yourself is left alone.

## Troubleshooting

- **An airport window loses its framing when you resize it.** The window runs without the plug-in. Put `EWPlugin.dll` next to `EWToolbar.exe`, close that window, and press Apply.
- **Apply reports an error.** Hover over the status text in the toolbar to see the full log.
- **The EuroScope toolbar doesn't stretch with the window.** Apply the resize patch (see [Setup](#setup)).
- **EuroScope logs that it can't write `ipaddr.txt`.** That's expected: EuroWrapper runs EuroScope without administrator rights, and EuroScope can't write into its program folder. It doesn't affect anything.

## Contributing

[CONTRIBUTING.md](CONTRIBUTING.md) covers building from source, the `mise` tasks, testing next to a running session, and how releases are made.
