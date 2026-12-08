# The map projection

How EuroScope turns positions into map coordinates, and how a display area is set. Part of [What EuroWrapper knows about EuroScope](README.md). EuroWrapper's replacement: [stereographic.md](stereographic.md).

## EuroScope draws on a flat plane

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

## Map geometry is cached projected

`.dcenter` calls `UseAsReference`, then `CAirspaceSectors::RebuildChxElements` (0x422820) and `CSectorFileRadarSection::RebuildChxElements` (0x4C3EC0). The sector map is kept as plane coordinates, computed once. A projection change therefore needs a `.dcenter` for the map to follow; aircraft and plug-in drawings follow at once.

## Distances, bearings and vectors are already spherical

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

## How the display area is set

The SDK's `SetDisplayArea` (0x49D310) turns each corner into a `CEuroScopeCoord` with `LoadFromFloatValues` (0x440900), projects both with `GetAsChxCoord`, and gives the plane rectangle to `CChxView::SetDisplayArea`. `LoadFromFloatValues` adds two more globals, 0x5BF8C0/C8. They are written only by a typed command (0x4BA4C0), and are normally 0. `GetDisplayArea` converts back with `LoadFromScreenCoord`.

The flat `.ew view` (`Geo.cpp`) spans longitude with the view's own latitude, but EuroScope's flat plane scales longitude by the projection centre's. A view far from the centre therefore gets a box too wide for its window, and `SetDisplayArea` grows the height to match: 5° north of the centre (65.5° N around ENGM) the window shows about 1.2 times too much. EW never meets this: airport windows are `.dcenter`ed on their airport, and the main window gets no view. The stereographic framing lays the frame out in the plane and has no such error.

The plane rectangle is what EuroScope keeps. A lat/lon box is a rectangle in the plane only under the flat projection, so under any other projection a display area must be laid out in the plane first, and its corners converted back.
