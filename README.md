<img src="logo/EW-logo.png" alt="EuroWrapper logo" width="128" align="right">

# EuroWrapper

EuroWrapper turns one wide monitor into a ground controller's workstation for EuroScope. It opens a main radar window in the middle and one window per airport around it, sizes every window to fit its airport, and keeps them all at the same scale. A small toolbar lets you change the set of airports at any time.

## What you get

- **One window per airport.** Each airport window shows that airport's ground layout, framed tightly around its runways, taxiways and aprons.
- **One common scale.** Every airport window uses the same pixels per metre, so taxiways and aircraft look the same size everywhere. EuroWrapper picks the largest scale at which all your airports fit.
- **No wasted screen.** In *Fill* mode (the default), the airport windows tile the sides of the screen and the main window takes all the remaining width. In *Compact* mode, the main window keeps a fixed width and each airport window is only as large as its airport.
- **A radar main window.** The main window opens `Norway RADAR.asr` and uses the full screen height.
- **Clean airport windows.** Airport windows show only the METAR list. Your own list settings stay untouched.
- **Windows that stay framed.** Move or resize an airport window and it keeps its airport centred at the same scale.
- **A toolbar to steer it all.** Add and remove airports, apply the layout, and close everything from one place.
- **Your own EuroScope stays yours.** EuroWrapper only moves and closes the windows it started. It never needs administrator rights to run.

## Use cases

- **Covering several fields at once.** Watch Gardermoen, Flesland and Sola side by side while you work the radar in the middle.
- **Changing the set mid-session.** Traffic moves north? Add Værnes, remove Sola, and press Apply. EuroWrapper closes, opens and rearranges only what changed.
- **Starting a session in one step.** Press Apply once and every window opens in its place, framed and ready.
- **Ending a session in one step.** Click × on the toolbar to close every EuroWrapper window and the toolbar itself.

## Requirements

- Windows with an ultrawide monitor (the widest monitor is used).
- EuroScope 3.2.3.2, installed in `C:\Program Files (x86)\EuroScope`.
- The toolbar, the command line and the resize patcher need the .NET 10 Desktop Runtime. If it's missing, Windows offers to download it the first time you open one of them.
- To build the plug-in: Visual Studio 2022 Build Tools with the C++ workload. To build the toolbar and the patcher: the .NET 10 SDK (`mise install` sets it up).
- Optional: [mise](https://mise.jdx.dev) for the short task commands below.

## Setup

1. **Patch EuroScope once.** The patch lets EuroScope's main window take any size. Open the patcher:

   ```cmd
   mise run patcher
   ```

   Or run `patcher\bin\EWPatcher.exe` once `mise run build:patcher` has built it. The patcher shows whether `EuroScope.exe` is patched. Close EuroScope, tick the patches you want and press Apply, then approve the Windows administrator prompt:
   - **Borderless window**: resizable, with no Windows title bar. You drag the window by EuroScope's own title bar.
   - **Hideable status line**: with Borderless, EuroWrapper can hide the status line below its airport windows (see [Hiding the status line](#hiding-the-status-line)). EuroScope looks unchanged until EuroWrapper asks, so your other profiles keep theirs.
   - **Globe-correct map (stereographic)**: see [Globe-correct map](#globe-correct-map).
   - **Loading notification**: EuroScope no longer covers the screen while it loads. Its progress shows in a small notification in the lower-right corner, one above the other when several windows start at once, and each window appears when it is ready, already in place. It applies to every EuroScope window, EuroWrapper's or not.

   Untick all and Apply to put back the original.

   The patcher only changes the original 3.2.3.2 file, or one it patched itself. The first time it patches, it keeps the original as `EuroScope.exe.orig`.

2. **Build the plug-in.** The EuroWrapper plug-in keeps each airport window framed and lets the toolbar talk to EuroScope directly.

   ```cmd
   mise run build
   ```

   Without mise, run `plugin\build.cmd`. EuroWrapper also works without the plug-in, but framing is slower and doesn't survive resizing.

3. **Check the defaults.** EuroWrapper starts from your EuroScope profiles. Out of the box it uses the Norwegian (ENOR) setup: the `Thor ENOR GND.prf` profile, the sector file from `Norway NC.prf`, `Norway GROUND.asr` for airports and `Norway RADAR.asr` for the main window. See [Configuration](#configuration) to change them.

## Everyday use

Start the toolbar:

```cmd
mise run toolbar
```

`mise run toolbar` builds `toolbar\bin\EWToolbar.exe` and opens it. After that, you can double-click the exe or pin it to the taskbar. The plug-in is copied next to it when it's built.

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
- close all EuroWrapper windows but keep the toolbar,
- put the toolbar back in its default place,
- exit the toolbar and leave the windows open.

EuroWrapper remembers your airports and toolbar settings between sessions.

### Globe-correct map

EuroScope draws the map flat: it stretches everything east–west the further you are north or south of the map's centre point, so headings, angles and range rings drift. With the centre at Gardermoen, a heading at Tromsø can be drawn 10° off, and the airspace there is 43% too wide.

In the patcher, tick **Globe-correct map (stereographic)** and press Apply, with EuroScope closed. Every EuroScope window, EuroWrapper's or not, then draws a stereographic map from the moment it opens: headings and angles are true everywhere, circles stay circles, and distances are within 1% across Norway. North tilts slightly away from the centre point, as on a real radar display. Untick it and Apply to get EuroScope's own map back. The EuroWrapper plug-in frames airport windows in whichever map the patcher installed; `.ew status` shows which. [docs/EuroScope.md](docs/EuroScope.md) explains how it works.

### Hiding the status line

Below the radar, EuroScope keeps a status line: the command row, the chat lines and the chat tabs. In airport windows it mostly takes space. Under **Airport status line** in the right-click menu (or `--status-line`), pick:

- **Shown**: EuroScope's own.
- **Chat only**: no command row; the chat lines and tabs stay.
- **Hidden**: no command row, chat lines or tabs.

Then press Apply. The airports get the space, and commands still work: what you type in an airport window still goes to its (now invisible) command line, and the toolbar's commands too. Text without a leading "." goes to the selected chat as usual, unseen. The main window keeps its status line, where your messages arrive. This needs the plug-in and `EuroScope.exe` patched with **Borderless window** and **Hideable status line**; without that patch the status line stays and the toolbar says so.

### From the command line

`EWLayout.exe`, next to the toolbar, does the same as Apply without the toolbar:

```cmd
toolbar\bin\EWLayout.exe ENGM ENBR ENZV   # open or update the layout; saves the list
toolbar\bin\EWLayout.exe                  # use the saved airport list
toolbar\bin\EWLayout.exe --stop           # close every EuroWrapper window
toolbar\bin\EWLayout.exe --plan ENGM ENBR # print the layout without opening anything
```

Options: `--mode Fill|Compact`, `--no-main`, `--center`, `--no-plugin`, `--status-line Shown|ChatOnly|Hidden`, and `--settings <file>` (see below). `EWLayout.exe --help` lists them. `mise run layout`, `mise run stop` and `mise run plan ENGM ENBR` run the same commands.

## Configuration

EuroWrapper reads `EW settings.json` from your EuroScope profile folder (`%APPDATA%\EuroScope`) if it exists. Set only what you want to change; everything else keeps its default. Paths may use variables such as `%APPDATA%`. Both the toolbar and `EWLayout.exe` accept `--settings <file>` to read another file instead.

```json
{
  "Profile": "%APPDATA%\\EuroScope\\Thor ENOR GND.prf",
  "MarginMeters": 150,
  "AirportLists": ["METAR", "DEP"]
}
```

| Setting | What it changes |
|---|---|
| `Profile` | The EuroScope profile airport windows start from. Its folder gets every generated file. |
| `SectorProfile` | The profile whose sector file EuroWrapper measures airports with. |
| `Asr` | The ASR airport windows start from. An airport with its own `<ICAO> GROUND.asr` (or `<ICAO> GND.asr`) in the same folder starts from that one instead, with its display type, plug-in settings and visible items. EuroWrapper sets its frame, keeps it north-up and uses the profile's sector file. |
| `MainProfile`, `MainAsr` | The profile and ASR of the main window. |
| `Mode` | `Fill` or `Compact`: how the screen is shared. |
| `NoMain` | `true` leaves out the main window. |
| `MarginMeters` | Extra space around each airport. |
| `MainWidthFraction` | The main window's width in *Compact* mode, and its minimum width in *Fill* mode (0.1 to 0.9). |
| `AirportLists` | The lists airport windows show: EuroScope list names (such as `DEP` or `SIL`), screen panels (`METAR`, `CONTROLLERS`, `AIRCRAFT`) and plug-in list titles (such as `SECTOR LIST`). Default: `["METAR"]`. |
| `AirportSettings` | EuroScope settings airport windows change, per airport (see below). Default: chat handler display levels 0, METAR panel in the top right corner. |
| `NoPlugin` | `true` frames airport windows without the plug-in. |
| `AirportStatusLine` | `Shown` (default), `ChatOnly` or `Hidden`: EuroScope's status line below airport windows (see [Hiding the status line](#hiding-the-status-line)). The toolbar starts from it, then remembers its own menu choice. |
| `EuroScope`, `PluginPath` | Where `EuroScope.exe` and `EWPlugin.dll` are. |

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

The window measurements (`ToolbarHeight`, `MessageAreaHeight`, `CommandBarHeight`, `ChatTabsHeight`, `MinWidth`, `MinHeight`, `Gap`, `TopReserve`, `StartupTimeoutSeconds`) are documented in `toolbar\src\EWLayout.Core\LayoutSettings.cs`. A misspelt setting is reported instead of ignored.

## How it works

EuroWrapper measures each airport from your sector file, then works out the largest common scale at which every airport fits beside the main window. It writes a profile and an ASR for each window and starts EuroScope with them. All generated files start with `EW`, and EuroWrapper rewrites them on every Apply. Your own profiles, ASRs and settings files are never changed.

The EuroWrapper plug-in runs inside every EuroWrapper window. In airport windows it frames the airport as soon as the window opens and keeps it framed when the window changes size. It answers the toolbar directly, so Apply doesn't have to wait or type commands.

EuroWrapper recognises its own windows by the profile they were started with. Any EuroScope you start yourself is left alone.

## Troubleshooting

- **An airport window loses its framing when you resize it.** The window runs without the plug-in. Build it (`mise run build`), close that window, and press Apply.
- **Apply reports an error.** Hover over the status text in the toolbar to see the full log.
- **The EuroScope toolbar doesn't stretch with the window.** Apply the resize patch (see [Setup](#setup)).
- **EuroScope logs that it can't write `ipaddr.txt`.** That's expected: EuroWrapper runs EuroScope without administrator rights, and EuroScope can't write into its program folder. It doesn't affect anything.

## Development

| Command | What it does |
|---|---|
| `mise run build` | Builds the plug-in. |
| `mise run build:toolbar` | Builds the plug-in, then `toolbar\bin\EWToolbar.exe` and `EWLayout.exe` with the plug-in next to them. |
| `mise run build:patcher` | Builds the resize patcher into `patcher\bin\EWPatcher.exe`. |
| `mise run test` | Runs the plug-in's, the toolbar's and the patcher's unit tests. Opens no windows. |
| `mise run patcher` | Opens the resize patcher. |
| `mise run plan` | Prints a layout without opening anything. |
| `mise run toolbar` | Starts the toolbar. |
| `mise run layout` | Opens or updates the layout from the command line. |
| `mise run stop` | Closes every EuroWrapper window. |
| `mise run caves` | Assembles the patcher's machine-code sources in `patcher\caves` and prints the bytes the patch files carry. |
| `mise run clean` | Removes the plug-in, toolbar and patcher build output. |

Versions and changelogs come from [release-please](https://github.com/googleapis/release-please): each tool (the toolbar and the patcher) is released on its own, with tags like `patcher-v1.1.0`. Write commit messages as Conventional Commits with the tool as scope, for example `feat(patcher): …` or `fix(patcher): …`. The patcher shows its version in its title bar and under the ⓘ button.

`AGENTS.md` collects the details that matter when you change the code: how EuroScope behaves, known pitfalls, and how to test safely next to a running session.
