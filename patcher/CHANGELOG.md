# Changelog

## 0.1.0 (2026-12-08)


### Features

* **patcher:** EWPatcher.exe patches EuroScope 3.2.3.2: tick the patches you want and press Apply. It opens without administrator rights and asks for them only to write the file, patches only the original file or one it patched itself, and keeps the original as `EuroScope.exe.orig`. Unticking all and pressing Apply undoes it.
* **patcher:** Borderless window: EuroScope's window takes any size and stretches its own toolbar with it.
* **patcher:** Hideable status line: the EW plug-in can hide the command row, or the whole status line, below a window. Needs Borderless window; other windows look unchanged.
* **patcher:** Stereographic projection: a globe-correct map in every EuroScope window, so headings stay true and circles stay circles far from the map's centre. Letting go of a drag moves the centre to the middle of the window, and lines along a parallel, such as the border north of Svalbard along 82° N, curve with it.
* **patcher:** Centre follows while dragging, under Stereographic projection: the centre also moves during a drag, about ten times a second.
* **patcher:** with the EW plug-in loaded, the Stereographic patch takes magnetic headings from the World Magnetic Model at each position instead of the sector file's one variation: in the distance tool (magnetic at each end of the line), heading drags and popups, report headings, the simulator, magnetic north up, the variation button and other plug-ins' DirectionTo.
* **patcher:** Loading notification: EuroScope shows its loading progress in a small notification in the lower-right corner instead of covering the screen, and each window appears when it is ready.
* **patcher:** the version in the title bar, and an About popup that links to the repository.
