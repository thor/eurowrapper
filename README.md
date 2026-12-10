<p align="center"><img src="logo/EW-logo.png" alt="EuroWrapper logo" width="128"></p>

# EuroWrapper

Controlling five airports at once in EuroScope? EuroWrapper turns one wide monitor into a proper workstation: your radar in the middle, a window for each airport around it, and everything at the same scale.

![EuroWrapper on a 3440×1440 monitor: a radar window in the middle and 15 airport windows from Bodø northwards around it, all at one scale](docs/images/north-norway.png)

EuroWrapper comes in two parts:

| | **EWPatcher** | **EW toolbar + plug-in** |
|---|---|---|
| **What it is** | A one-off fix for `EuroScope.exe` itself | A toolbar that opens and arranges airport windows |
| **Who it's for** | Anyone running EuroScope 3.2.3.2 | Controllers covering several airports |
| **What you get** | Windows that resize freely, a globe-correct map, a quieter loading screen | One framed window per airport, one common scale, true magnetic headings |
| **Works on its own?** | Yes | Needs the patcher's *Borderless window* patch |

Use just the patcher if all you want is a nicer EuroScope. Add the toolbar when you want the full workstation.

> [!WARNING]
> EuroWrapper is experimental. It patches `EuroScope.exe` and drives EuroScope from the outside. When you control on the network, keep an unmodified EuroScope ready to fall back to, and please [report the issues](https://github.com/thor/eurowrapper/issues) you run into.

## EWPatcher: a better EuroScope

The patcher changes your installed `EuroScope.exe`, so every EuroScope you start gets the fixes, whether EuroWrapper opened it or you did.

### The patches

Pick the ones you like:

| Patch | What it does | Useful without the toolbar? |
|---|---|---|
| **Borderless window** | Lets EuroScope's window take any size, and stretches EuroScope's own toolbar to match. | Yes |
| **Stereographic projection** | Draws a globe-correct map instead of a flat one (see below). | Yes |
| **Centre follows while dragging** | Moves the map's centre during a drag, not just when you let go. Needs Stereographic. | Yes |
| **Loading notification** | Shows loading progress in a small notification instead of covering your screen. Each window pops up when it's ready. | Yes |
| **Hideable status line** | Lets the plug-in hide the command and chat rows under airport windows. Needs Borderless. Other windows look unchanged. | No, it's for EuroWrapper's airport windows |

### A map that's true to the globe

EuroScope draws the map flat, which stretches it east–west the further you get from the centre. Centre on Oslo Gardermoen, and a heading at Tromsø is drawn 10° off and the airspace there is 43% too wide.

The Stereographic patch fixes that: headings come out true and circles stay round. North tilts slightly away from the centre, just as on a real radar display. When you let go of a drag, the centre moves to the middle of the window, so north points straight up wherever you're looking. Turn on **Centre follows while dragging** to have it follow along during the drag too, about ten times a second, at some cost to smoothness.

Plug-ins that hook the same map functions conflict with the patch, and plug-ins that assume north is straight up draw slightly off.

#### Curved lines

On a globe-correct map, great circles and parallels curve, but EuroScope and TopSky join a line's ends with a straight stroke. The Stereographic patch and EuroWrapper's plug-in curve them:

| Line | Drawn | Needs |
|---|---|---|
| **Sector file lines along a parallel**, such as 82° N north of Svalbard | Along the parallel | Patch |
| **Distance tool labels** | Along their line | Patch |
| **TopSky maps** (`COORDLINE`, `COORDPOLY`, `LINE`) and the sector file items TopSky draws | Edges along a parallel follow it | Patch and plug-in |
| **Distance tool** | Along the great circle | Patch and plug-in |
| **TopSky QDM, SEP and FPLSEP** | Along the great circle | Patch and plug-in |

The plug-in curves lines in EuroWrapper's windows, all on at start. In a window:

```text
.ew curve                                          shows which are on
.ew curve maps|separation|qdm|distance|all on|off  switches them until the window closes
```

Limits:
- TopSky lines curve only with the ENOR package's TopSky.dll. With another build, the plug-in says so in its chat tab.
- With `Vector_QDM_RhumbLine` set, QDM lines stay straight.

### Patch EuroScope

1. Download `EWPatcher.exe` from the latest patcher release on the [releases page](https://github.com/thor/eurowrapper/releases).
2. Close EuroScope and open `EWPatcher.exe`. If EuroScope isn't in `C:\Program Files (x86)\EuroScope`, pick its `EuroScope.exe`.
3. Tick the patches you want, press **Apply** and approve the administrator prompt.

<img src="docs/images/patcher.png" alt="EWPatcher with its patches grouped into those for EuroScope and the one for the EuroWrapper toolbar" width="420">

Changed your mind? Untick everything and press Apply. The patcher only touches the original 3.2.3.2 file, or one it patched itself, and keeps the original as `EuroScope.exe.orig`. Reinstalling or updating EuroScope replaces the patched file, so just patch it again.

## The toolbar and plug-in: a multi-airport workstation

The toolbar opens a EuroScope window for each airport you add, arranges them around your radar window and keeps them in step. The plug-in runs inside those windows and keeps each one framed on its airport.

### What you get

- **One window per airport**, framed snugly around its runways, taxiways and aprons.
- **One common scale.** EuroWrapper picks the largest scale at which all your airports fit.
- **No wasted screen.** In *Fill* mode (the default), airport windows tile the sides, each zoomed in until its airport fills it, and the radar window takes the remaining width. In *Compact* mode, the radar window keeps a fixed width and every window keeps the common scale.
- **Windows that stay framed.** Move or resize an airport window and it keeps its airport centred at the same scale.
- **Less clutter.** Airport windows show only the METAR list, and can hide EuroScope's status line.
- **True magnetic headings.** With the Stereographic patch, EuroWrapper's windows take magnetic variation from the World Magnetic Model at each position, instead of one value for the whole sector file. That covers the distance tool, heading drags and popups, the simulator, magnetic north up, and other plug-ins such as TopSky, which then use the variation at the aircraft or the starting point. Your own EuroScope windows keep the sector file's variation.
- **Your own EuroScope stays yours.** EuroWrapper changes none of your profiles or ASRs, and only moves and closes the windows it started. It never needs administrator rights.

### Requirements

- Windows, ideally with an ultrawide monitor. EuroWrapper uses your widest one.
- EuroScope 3.2.3.2, with a profile that has a sector file, patched with at least **Borderless window**.
- The .NET 10 Desktop Runtime. Windows offers to download it the first time you open a program that needs it.

### Setup

1. **Download** `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll` from the latest toolbar release on the [releases page](https://github.com/thor/eurowrapper/releases). Put them in one folder, together with `EWPatcher.exe`: the toolbar keeps all four up to date there (see [Updates](#updates)).
2. **Patch EuroScope** if you haven't yet (see [Patch EuroScope](#patch-euroscope)).
3. **Choose your profile.** Open `EWToolbar.exe`. The first time, it asks which EuroScope profile to start its windows from, and takes the sector file and ASRs from it. To give airport windows a ground ASR, see [Configuration](#configuration).

### Everyday use

Start `EWToolbar.exe`. It sits at the top of your screen as a small **EW** button. Click it to expand the toolbar:

![The expanded toolbar with five airports waiting for Apply](docs/images/toolbar.png)

- **Click EW** to expand or collapse the toolbar. **Drag EW** to move it. **Right-click EW** for more options.
- **Type an ICAO code** and press Enter to add an airport. Press **×** on an airport to remove it.
- **Press Apply** to make the windows match your list.
- **Press × at the right end** to close every EuroWrapper window and the toolbar.

Airport colours show what Apply will do: white stays open, amber opens, and red closes (press + to keep it).

The right-click menu has the rest:
- Turn the radar window on or off.
- Switch between *Fill* and *Compact*.
- Centre airports on their reference point instead of framing their layout.
- Hide the airport status line.
- Dock the toolbar above the radar window.
- Open this repository.
- Close the windows or the toolbar.

EuroWrapper never closes the radar window itself, since EuroScope may want to save a session recording or settings: close it yourself first.

EuroWrapper remembers your airports and choices between sessions.

### Hiding the status line

Below the radar, EuroScope shows a command row, chat lines and chat tabs. In airport windows they mostly take up space. Under **Airport status line** in the right-click menu, pick *Chat only* to hide the command row, or *Hidden* to hide all of it, then press Apply. Commands you type in an airport window still work, and your messages arrive in the radar window, which keeps its status line. This needs the Hideable status line patch.

### From the command line

`EWLayout.exe` does the same as Apply, without the toolbar:

```cmd
EWLayout.exe ENGM ENBR ENZV   # open or update the layout, and save the list
EWLayout.exe                  # use the saved list
EWLayout.exe --stop           # close the airport windows (close the radar window first)
EWLayout.exe --plan ENGM ENBR # print the layout without opening anything
```

`EWLayout.exe --help` lists every option.

### Configuration

EuroWrapper reads `EW\settings.json` in your EuroScope folder (`%APPDATA%\EuroScope\EW\settings.json`). Add only what you want to change. For example, to start airport windows from a ground ASR and show the departure list:

```json
{
  "Profile": "%APPDATA%\\EuroScope\\My GND.prf",
  "FallbackGroundASR": "%APPDATA%\\EuroScope\\ASR\\Ground.asr",
  "AirportLists": ["METAR", "DEP"]
}
```

[docs/configuration.md](docs/configuration.md) lists every setting, including how to change EuroScope's own settings in airport windows only.

### How it works

EuroWrapper measures each airport in your sector file and works out the largest scale at which every airport fits beside the radar window. It writes a profile and an ASR for each window, starts EuroScope with them, and the plug-in frames each window. Every file it writes goes in `EW` folders, beside your profile, your ASRs and your settings files, and gets rewritten on every Apply.

## Updates

Each time it starts, the toolbar checks GitHub for a newer toolbar or patcher. If one is out, a dot appears on **EW** and the right-click menu offers the update:

- **Update toolbar** downloads the new `EWToolbar.exe`, `EWLayout.exe` and `EWPlugin.dll` and restarts the toolbar. Open EuroWrapper windows stay open and keep the plug-in they loaded until you close them.
- **Update EWPatcher** downloads the new `EWPatcher.exe` beside the toolbar. Open it with EuroScope closed to apply your patches again. If you keep the patcher in another folder, the toolbar can't tell which version you have, so the menu offers **Get EWPatcher** without the dot.

Every file is checked against the checksum GitHub publishes before anything is replaced; if a download fails, nothing changes. Nothing updates unless you choose it. To skip the check, set the environment variable `EW_NO_UPDATE_CHECK` to any value.

Using only the patcher? Check the [releases page](https://github.com/thor/eurowrapper/releases) now and then.

## Troubleshooting

**Patcher**
- **The patcher says the file isn't EuroScope 3.2.3.2.** EuroScope was updated or reinstalled. Install 3.2.3.2 again, then patch it.
- **EuroScope's toolbar doesn't stretch with the window.** Apply the Borderless window patch.

**Toolbar and plug-in**
- **Apply reports an error.** Hover over the status text in the toolbar to see the full log.
- **An airport window loses its framing when you resize it.** It's running without the plug-in. Put `EWPlugin.dll` next to `EWToolbar.exe`, close that window and press Apply.
- **A new `EWPlugin.dll` has no effect.** Open windows keep the old one. Close them and press Apply.
- **Want to see what the plug-in is doing?** Type `.ew status` in an airport window and open its EuroWrapper chat tab.

## Contributing

[CONTRIBUTING.md](CONTRIBUTING.md) covers building from source, the `mise` tasks, testing next to a running session, and releases.
