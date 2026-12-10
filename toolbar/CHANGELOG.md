# Changelog

## [0.2.0](https://github.com/thor/eurowrapper/compare/toolbar-v0.1.0...toolbar-v0.2.0) (2026-12-10)


### Features

* **toolbar:** bend TopSky's and distance lines ([6604031](https://github.com/thor/eurowrapper/commit/6604031a144a71b43f981fc68b1370aadd20c879))


### Bug Fixes

* **patcher:** distance tool's labels alignment ([fff806a](https://github.com/thor/eurowrapper/commit/fff806a9539a8d6d3a58301bbc62d88f6345d4c4))
* **patcher:** keep curved sector borders correct after a re-centre ([8333362](https://github.com/thor/eurowrapper/commit/833336291eef3fd7783633744b62eb16aa2c9dc0))

## 0.1.0 (2026-12-08)


### Features

* **toolbar:** control many airports from one wide monitor ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Type the airports you work and press Apply. EuroWrapper opens a EuroScope window for each around your radar window, all at one scale, so taxiways and aircraft look the same size everywhere.

* **toolbar:** use every pixel with Fill ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Airport windows tile the sides, each zoomed until its airport fills it, and the radar window takes the rest. Want one scale everywhere instead? Switch to Compact.

* **toolbar:** airport windows that show what you need on the ground ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Each airport opens from its own ground ASR when you have one, shows only the METAR list, and keeps chat from popping open. Change any EuroScope setting for airport windows only, or for one airport, in `EW\settings.json`.

* **toolbar:** hide the status line below airport windows ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Pick *Chat only* or *Hidden* in the right-click menu and the airport gets that space. Needs EWPatcher's Borderless window and Hideable status line patches.

* **toolbar:** windows that stay framed ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Move or resize an airport window and the EuroWrapper plug-in, which comes with the toolbar, keeps its airport centred at the same scale.

* **toolbar:** right headings in TopSky and other plug-ins ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  With EWPatcher's stereographic patch, the plug-in gives other plug-ins headings and bearings with the magnetic variation at the aircraft, not at the window's centre.

* **toolbar:** set up other plug-ins for EuroWrapper's windows ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  List their settings, such as TopSky's update check, under `PluginSettings`, and EuroWrapper writes them before the windows start.

* **toolbar:** your own EuroScope stays yours ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  EuroWrapper leaves your profiles and ASRs alone, moves and closes only the windows it started, and never needs administrator rights.

* **toolbar:** stay up to date from the toolbar ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  When a new toolbar or EWPatcher is out, a dot appears on EW. Pick the update from the right-click menu, and each file is checked before it is installed.

* **toolbar:** script it with EWLayout.exe ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Open, update or close your layout from the command line, or print the plan without opening anything.
