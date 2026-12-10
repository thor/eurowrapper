# Changelog

## [0.1.2](https://github.com/thor/eurowrapper/compare/patcher-v0.1.1...patcher-v0.1.2) (2026-12-10)


### Bug Fixes

* **patcher:** distance tool's labels alignment ([fff806a](https://github.com/thor/eurowrapper/commit/fff806a9539a8d6d3a58301bbc62d88f6345d4c4))
* **patcher:** keep curved sector borders correct after a re-centre ([8333362](https://github.com/thor/eurowrapper/commit/833336291eef3fd7783633744b62eb16aa2c9dc0))

## [0.1.1](https://github.com/thor/eurowrapper/compare/patcher-v0.1.0...patcher-v0.1.1) (2026-12-08)


### Bug Fixes

* **patcher:** group patches by EuroScope and toolbar use ([3e341eb](https://github.com/thor/eurowrapper/commit/3e341eb3388fa556c72c92b11285c307f668b268))

## 0.1.0 (2026-12-08)


### Features

* **patcher:** patch EuroScope 3.2.3.2 in a few clicks ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Tick the patches you want and press Apply. EWPatcher keeps your original as `EuroScope.exe.orig`, and unticking everything puts it back.

* **patcher:** borderless window: size EuroScope any way you like ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Give each airport a window that fits its place on your screen exactly, with EuroScope's toolbar stretching along.

* **patcher:** hideable status line: give the airport the room the command row takes ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  With the EuroWrapper plug-in, airport windows can drop the command row or the whole status line. Your other windows look as they always did.

* **patcher:** stereographic projection: a map that stays true far from its centre ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  Work Tromsø in a window centred on Gardermoen, and headings, distances and circles stay right. Let go of a drag and the centre moves to where you are looking; tick *Centre follows while dragging* to have it follow during the drag too.

* **patcher:** magnetic headings for where the aircraft actually is ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  With the stereographic patch and the EuroWrapper plug-in, the distance tool, heading drags and popups, the simulator and magnetic north up use the variation at each position instead of one value for the whole sector file.

* **patcher:** loading notification: keep working while EuroScope starts ([c407a5d](https://github.com/thor/eurowrapper/commit/c407a5dcb131685de4675fc07d1085150298aba5))

  EuroScope shows its progress in a small corner notification instead of covering your screen, and each window appears when it's ready.
