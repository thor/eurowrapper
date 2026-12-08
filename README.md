<p align="center"><img src="logo/EW-logo.png" alt="EuroWrapper logo" width="128"></p>

# EuroWrapper

EuroWrapper helps a VATSIM controller who works several airports at once in EuroScope. It turns one wide monitor into a workstation: a radar window in the middle and one window per airport around it. Each airport window shows that airport's ground layout, and every window uses the same scale, so taxiways and aircraft look the same size everywhere. A small toolbar adds and removes airports while you control.

![EuroWrapper on a 3440×1440 monitor: a radar window in the middle and 15 airport windows from Bodø northwards around it, all at one scale](docs/images/north-norway.png)

> [!WARNING]
> EuroWrapper is experimental. It patches `EuroScope.exe` and drives EuroScope from the outside. When you control on the network, keep an unmodified EuroScope ready to fall back to, and please [report the issues](https://github.com/thor/eurowrapper/issues) you run into.

## What you get

- **One window per airport**, framed tightly around its runways, taxiways and aprons.
- **One common scale.** EuroWrapper sizes the windows at the largest scale at which all your airports fit.
- **No wasted screen.** In *Fill* mode (the default), airport windows tile the sides, each zoomed in until its airport fills it, and the radar window takes the remaining width. In *Compact* mode, the radar window keeps a fixed width and every window keeps the common scale.
- **Windows that stay framed.** Move or resize an airport window and it keeps its airport centred at the same scale.
- **Less clutter.** Airport windows show only the METAR list, and can hide EuroScope's status line.
- **A globe-correct map**, if you want one: headings and distances stay true far from the map's centre.
- **Your own EuroScope stays yours.** EuroWrapper changes none of your profiles or ASRs, and only moves and closes the windows it started. It never needs administrator rights to run.

## Requirements

- Windows, ideally with an ultrawide monitor. EuroWrapper uses your widest monitor.
- EuroScope 3.2.3.2, with a profile that has a sector file.
- The EuroWrapper plug-in, for framing that survives resizing, a hideable status line and magnetic headings by position.
- The .NET 10 Desktop Runtime. Windows offers to download it the first time you open a program that needs it.

## Setup

1. **Download.** From the [releases page](https://github.com/thor/eurowrapper/releases), download `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll` from the latest toolbar release, and `EWPatcher.exe` from the latest patcher release. Put all four in one folder: the toolbar keeps them up to date there (see [Updates](#updates)).

2. **Patch EuroScope.** Close EuroScope and open `EWPatcher.exe`. If EuroScope isn't in `C:\Program Files (x86)\EuroScope`, pick its `EuroScope.exe`. Tick the patches you want, press Apply and approve the administrator prompt. The patches apply to every EuroScope you start, not only EuroWrapper's:
   - **Borderless window** lets EuroScope's window take any size, and stretches EuroScope's own toolbar with it. EuroWrapper's windows need it to look right.
   - **Hideable status line** lets the plug-in hide the status line below airport windows. It needs Borderless window. Other windows look unchanged.
   - **Stereographic projection** draws a globe-correct map instead of a flat one (see [Globe-correct map](#globe-correct-map)).
   - **Centre follows while dragging**, under it, moves the map's centre during a drag too, not just when you let go. It needs Stereographic projection.
   - **Loading notification** shows EuroScope's loading progress in a small notification on the primary monitor, instead of covering the screen. Each window appears when it is ready.

   To undo, untick all and press Apply. The patcher patches only the original 3.2.3.2 file, or one it patched itself, and keeps the original as `EuroScope.exe.orig`. Reinstalling or updating EuroScope replaces the patched file: patch it again.

   <img src="docs/images/patcher.png" alt="EWPatcher on an unpatched EuroScope, offering the Borderless window patch" width="420">

3. **Choose your profile.** Open `EWToolbar.exe`. The first time, it asks which EuroScope profile its windows start from. It takes the sector file and ASRs from that profile. To give airport windows a ground ASR, see [Configuration](#configuration).

## Everyday use

Start `EWToolbar.exe`. It sits at the top of the screen as a small **EW** button. Click it to expand the toolbar:

![The expanded toolbar with five airports waiting for Apply](docs/images/toolbar.png)

- **Click EW** to expand or collapse the toolbar. **Drag EW** to move it. **Right-click EW** for more options.
- **Type an ICAO code** and press Enter to add an airport. Press **×** on an airport to remove it.
- **Press Apply** to make the windows match your list.
- **Press × at the right end** to close every EuroWrapper window and the toolbar.

Airport colours show what Apply will do: white stays open, amber opens, and red closes (press + to keep it).

The right-click menu turns the radar window on or off, switches between *Fill* and *Compact*, centres airports on their reference point instead of framing their layout, and hides the airport status line. It also docks the toolbar above the radar window, links to this repository, and closes the windows or the toolbar. EuroWrapper never closes the radar window itself, as EuroScope may want to save a session recording or settings: close it yourself first.

EuroWrapper remembers your airports and choices between sessions.

### Globe-correct map

EuroScope draws the map flat, so it stretches the map east–west the further you are from its centre point. With the centre at Oslo Gardermoen, a heading at Tromsø is drawn 10° off and the airspace there is 43% too wide.

The stereographic patch fixes this in every EuroScope window: headings are true and circles stay circles. North tilts slightly away from the centre point, as on a real radar display. When you let go of a drag, the centre point moves to the middle of the window, so north is straight up where you look; with **Centre follows while dragging**, it also moves during the drag, about ten times a second, at some cost to smoothness. Lines along a parallel, such as the border north of Svalbard along 82° N, curve with it, as they lay along the parallel on the flat map.

With the plug-in loaded, magnetic headings come from the World Magnetic Model where they apply, instead of the sector file's one variation: in the distance tool, heading drags and popups, the simulator, magnetic north up, and for other plug-ins such as TopSky, whose headings and bearings use the variation at the aircraft or the starting point rather than the window's centre.

The patch conflicts with plug-ins that hook the same map functions, and plug-ins that assume north is straight up draw slightly off. It hasn't been tested with TopSky yet. [docs/euroscope/stereographic.md](docs/euroscope/stereographic.md) explains how it works.

### Hiding the status line

Below the radar, EuroScope shows a command row, chat lines and chat tabs. In airport windows they mostly take space. Under **Airport status line** in the right-click menu, pick *Chat only* to hide the command row, or *Hidden* to hide all of it, and press Apply. Commands you type in an airport window still work. Your messages arrive in the radar window, which keeps its status line. This needs the plug-in and the Hideable status line patch.

### From the command line

`EWLayout.exe` does the same as Apply, without the toolbar:

```cmd
EWLayout.exe ENGM ENBR ENZV   # open or update the layout, and save the list
EWLayout.exe                  # use the saved list
EWLayout.exe --stop           # close the airport windows (close the radar window first)
EWLayout.exe --plan ENGM ENBR # print the layout without opening anything
```

`EWLayout.exe --help` lists every option.

### Updates

Each time it starts, the toolbar asks GitHub whether a newer toolbar or patcher is out. If one is, a dot appears on **EW** and the right-click menu offers the update:

- **Update toolbar** downloads the new `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll` and restarts the toolbar. Open EuroWrapper windows stay open and keep the plug-in they loaded until you close them.
- **Update EWPatcher** downloads the new `EWPatcher.exe` beside the toolbar. Open it with EuroScope closed to apply your patches again. If you keep the patcher in another folder, the toolbar can't tell which version you have, and the menu offers **Get EWPatcher** without the dot.

Each file is checked against the checksum GitHub publishes for it before anything is replaced; if a download fails, nothing changes. Nothing updates without you choosing it. To skip the check, set the environment variable `EW_NO_UPDATE_CHECK` to any value.

## Configuration

EuroWrapper reads `EW\settings.json` in your EuroScope folder (`%APPDATA%\EuroScope\EW\settings.json`). Add only what you want to change. For example, to start airport windows from a ground ASR and show the departure list:

```json
{
  "Profile": "%APPDATA%\\EuroScope\\My GND.prf",
  "FallbackGroundASR": "%APPDATA%\\EuroScope\\ASR\\Ground.asr",
  "AirportLists": ["METAR", "DEP"]
}
```

[docs/configuration.md](docs/configuration.md) lists every setting, including how to change EuroScope's own settings in airport windows only.

## How it works

EuroWrapper measures each airport in your sector file and works out the largest scale at which every airport fits beside the radar window. It writes a profile and an ASR for each window, starts EuroScope with them, and frames each window through the plug-in. It keeps every file it writes in `EW` folders, beside your profile and beside your ASRs and settings files, and rewrites them on every Apply.

## Troubleshooting

- **Apply reports an error.** Hover over the status text in the toolbar to see the full log.
- **An airport window loses its framing when you resize it.** It runs without the plug-in. Put `EWPlugin.dll` next to `EWToolbar.exe`, close that window and press Apply.
- **A new `EWPlugin.dll` has no effect.** Windows that are open keep the old one. Close them and press Apply.
- **EuroScope's toolbar doesn't stretch with the window.** Apply the Borderless window patch.
- **The patcher says the file isn't EuroScope 3.2.3.2.** EuroScope was updated or reinstalled. Install 3.2.3.2 again, then patch it.
- **You want to see what the plug-in is doing.** Type `.ew status` in an airport window and open its EuroWrapper chat tab.

## Contributing

[CONTRIBUTING.md](CONTRIBUTING.md) covers building from source, the `mise` tasks, testing next to a running session, and releases.
