# Handoff: a Lambert conformal conic projection

The goal is a second globe-correct map projection in EWPatcher: Lambert conformal conic. It is the user's choice instead of the stereographic projection, never both. With it, every parallel is an arc centred on the true North Pole, and every meridian is a straight line through it. For example, the border north of Svalbard along 82° N should be drawn curved around the pole.

Read `docs/euroscope/projection.md` (with "How the display area is set") and `docs/euroscope/stereographic.md` first. The stereographic patch is the template for everything below. Commits `291dff7` and `f4e25eb` are the latest changes to it.

## The Svalbard border needs more than a projection

In the ENOR sector file (`ENOR-Norway-NC_20261003101716-261001-0001.sct`), the border north of Svalbard is a single line in `[ARTCC HIGH]`:

```
N082.00.00.000 E030.00.00.000 N082.00.00.000 E000.00.00.000 COLOR_AoRcenter1
```

EuroScope projects the two end points and draws a straight line between them in the plane, so a projection alone never curves it. Midway, at 82° N 015° E, the straight line misses the parallel by 15.8 NM under a Lambert conic touching at 65° N, and 16.2 NM under the stereographic projection centred at 65° N 015° E.

The stereographic patch already curves such lines: `curveAddCoord` adds points along the parallel between two points of the same latitude, as EuroScope builds the map (`docs/euroscope/stereographic.md`, "Lines along parallels"). It projects through the hooked entry points, so it works for Lambert as it is, once it moves with the re-centre code into a range both projections share (see [Exclusive patches](#exclusive-patches-in-the-patcher)). Under Lambert, every parallel is an arc around the pole, so the same points draw the border north of Svalbard as an arc around it. Lines meant as great circles are straight under neither projection; [Densifying lines](#densifying-lines) covers those.
## The projection

Use a spherical Lambert conformal conic with one standard parallel, touching the sphere at the centre's latitude. The centre is `.dcenter`'s point, `refLat`/`refLon`, which the stereographic patch also uses:

```
R  = 60 · 180 / π NM        the flat projection's scale at the centre: zoom levels stay the same
φ0 = refLat,  λ0 = refLon
n  = sin φ0
F  = cos φ0 · tanⁿ(π/4 + φ0/2) / n
ρ(φ) = R · F / tanⁿ(π/4 + φ/2)
ρ0 = ρ(φ0) = R · cot φ0
θ  = n · Δλ,  Δλ = remainder(λ − λ0, 360°) in (−180°, 180°]

forward:  x = ρ(φ) · sin θ,   y = ρ0 − ρ(φ) · cos θ
inverse:  ρ = sign(n) · √(x² + (ρ0 − y)²)
          θ = atan2(sign(n) · x, sign(n) · (ρ0 − y))
          φ = 2 · atan((R · F / ρ)^(1/n)) − π/2
          λ = λ0 + θ / n, wrapped to (−180°, 180°]
scale:    k(φ) = n · ρ(φ) / (R · cos φ), which is 1 at φ0
```

- The centre maps to (0, 0), like the flat and stereographic projections. EuroScope's display areas and EW's framing depend on that.
- The North Pole maps to (0, ρ0), straight north of the centre. Parallels are arcs around it, and meridians converge by `n · Δλ`: 9.1° per 10° of longitude at φ0 = 65° N.
- Scale with φ0 = 65° N: 1.0070 at 58° N, 1.0060 at 71° N, 1.0672 at 82° N. Along a parallel there is no error; the error grows north and south of φ0. That is faster than the stereographic projection, which is +0.8% 600 NM from its centre in any direction.
- The degenerate cases need clamps, like the stereographic code's "beyond 170°":
  - φ0 near the equator gives n → 0 and F → ∞. Clamp |φ0| to at least about 1°, or fall back to Mercator. EuroScope is rarely centred there, but `.dcenter` allows it.
  - The opposite pole gives ρ → ∞ (φ → −90° when n > 0). Clamp φ there.
  - In the southern hemisphere n < 0; the `sign(n)` terms above handle it.
- **Decision for the user:** the standard parallel can follow the centre (as above), or be two fixed parallels such as 63° N and 77° N. With fixed parallels only λ0 follows the centre, but the scale at the centre is no longer 1, so zoom levels differ from the flat projection. The re-centring after drags (below) also changes the cone every time with the formulas above. That is consistent with the stereographic patch, but ask the user whether the cone should stay fixed instead.

Mirror the maths in C++ first, in `toolbar/plugin/src/Projection.cpp` (SDK-free, unit-tested). Then write the caves to match it operation by operation, and use the same constant bit patterns, so both round the same.

## Caves: where and how

- **Hooks:** the same two as the stereographic patch, so the two exclude each other.
  - `GetAsChxCoord`: VA 0x440700, file offset 0x3FB00. Lat/lon to the plane.
  - `LoadFromScreenCoord`: VA 0x440940, file offset 0x3FD40. The inverse; it must set `valid` (byte at +16).
  - Each starts with a 5-byte `jmp rel32` to the cave (`Patch.JumpToCave`). That stays clear of the relocated operands at offsets 26/34/51/59 and 20/28/40/48.
  - Calling convention: `__thiscall`, `ret 4`. `CEuroScopeCoord` is `{lon@0, lat@8, valid@16}` (doubles, then a bool); `CChxCoord` is `{x@0, y@8}` in NM.
  - The forward function gives (0, 0) for an invalid position, like the original.
- **Centre:** `refLon` is at 0x5BF8B0 and `refLat` at 0x5BF8B8, written by `UseAsReference` (0x440E70). The original's `kx`/`ky` go unused.
- **Rules** (see `patcher/caves/Stereographic.asm`):
  - No relocations: `mise run caves` refuses output that needs them. Reach the code's own constants and EuroScope's globals from a `call`/`pop` base.
  - x87 only, nothing imported. Recompute everything from `refLat`/`refLon` on each call, so nothing can go stale.
  - Powers and roots: `tanⁿ` = 2^(n · log₂ tan). Use `fyl2x` for `n · log₂ x`, split the result with `frndint`, take `f2xm1` of the fractional part (valid only for −1…1), add 1, then `fscale` by the integer part.
  - `fpatan` gives atan2, and `fprem1` the IEEE remainder that `std::remainder` computes.
- **Space** in `.esrsz` (`PatchSection.cs`, at most 0x1000 bytes, one page):
  - Borderless +0x000…+0x3FF.
  - Free: +0x400…+0x5FF.
  - LoadingNotification +0x600…+0x7CB.
  - Stereographic +0x800…+0xB50 (its projection is 0x1D8 bytes, then the re-centre code).
  - FollowDrag: an empty range at +0xB51.
  - Free: +0xB51…+0xFFF.
  - The pow helper makes the Lambert caves larger than the stereographic ones. If the Lambert code goes from +0xC00, the section grows to its maximum, 0x1000.
- **Assembling:** `mise run caves` prints each file's bytes and labels. When running `patcher/caves/build.py` yourself, pass an absolute path: it runs `ml.exe` in a temp folder. The repository stores LF line endings; PowerShell's `WriteAllLines` writes CRLF.

## Exclusive patches in the patcher

The patcher only knows `Requires` (`Patch.cs`, `PatchSites.IsValid`). Two patches writing the same site fail `PatchSitesTests.OnlyAPatchItRequiresSharesASite`, and overlapping ranges fail `PatchesKeepToTheirOwnSectionRanges`. Needed:

1. **An exclusion in `Patch`**, for example `Patches Excludes`, checked in `PatchSites.IsValid`.
   - `EuroScopeImage.Combinations` then leaves out the combinations, so `Detect` never offers them.
   - Let excluded patches share sites in the tests (they are never applied together), and make `PatchSites.For` pick the applied one.
2. **The re-centre code and `curveAddCoord`** are projection-independent, but they live in Stereographic's range today, as do the 21 `AddCoord` call sites and their `.reloc` entries:
   - `followRelease` at +0x260, hooked from the drag's release at file offset 0x436B1;
   - `followDrag` at +0x1D8, hooked by `FollowDragPatch` at 0x41FE7;
   - and the shared `recentre`.

   It calls `LoadFromScreenCoord` through its patched entry, so it works for any projection centred on `refLat`/`refLon`. Recommended: move it into an internal patch of its own, "Recentre", in the free +0x400…+0x5FF. Recentre owns the release hook and the code. Stereographic and Lambert both require it, and FollowDrag requires it instead of Stereographic. Each patch still requires a single flag, and the UI ticks Recentre with either projection.
   - The re-centre is about 0x179 bytes. Its only state, the time of the last re-centre, is the dword 0x5CFFFC in `.data`'s last page (`docs/euroscope/follow-drag.md`).
3. **The patcher window:** a choice of map (flat, stereographic, Lambert) instead of independent checkboxes. "Centre follows while dragging" is enabled with either projection. Add the new name to the `--apply` help in `App.xaml.cs`; the flags parse by name.

A file patched by an earlier version reads as "patched differently" (`ImageKind.Modified`). `EuroScopeImage.ToOriginal` resets every known site, and Apply repairs it. Only the user has patched exes, so there is no compatibility to keep.

## The plug-in

- `toolbar/plugin/src/ExeProjection.cpp` tells the projection apart by where the two jumps land (`caveRva`, RVA `0x38D000` + range + entry). Add a `Kind`, and its text in `describe`.
- `toolbar/plugin/src/Projection.h/.cpp`: add the `LambertConic` class next to `Stereographic`, a `ProjectionMode`, and the variant case in `MapProjection`. `.ew view` lays EW's frames out in that plane; it needs nothing else.
- `toolbar/plugin/tests/Tests.cpp`:
  - Add unit tests for the class: a forward/inverse round trip, the pole at (0, ρ0), k(φ0) = 1, meridian convergence n·Δλ, and a 82° N parallel drawn as a circle around the pole.
  - Extend the `--exe <copy> flat|stereographic` mode with `lambert`. That mode loads a patched copy without running it, sets `refLon`/`refLat`, and compares both caves with the C++ class at 4 750 points.
  - `patcher/tests/.../StereographicCaveTests.cs` shows the patcher side of that, and how to pin the hooks' and caves' rel32 targets.

## Densifying lines

Lines along parallels are done (above). For the rest, under Lambert:

EuroScope builds its map cache once per centre (`RebuildChxElements`, about 20 ms for ENOR) from `CChxLine`/`CChxPolygon` points in `CacheXDll.dll`. Two ways to curve long lines:

1. **EW writes a densified copy of the sector file** (recommended).
   - C# in `EWLayout.Core`, beside the files EW already generates.
   - It splits lines in `[ARTCC*]`, `[GEO]`, `[SID]`, `[STAR]`, `[HIGH AIRWAY]`, `[LOW AIRWAY]` and the polygons in `[REGIONS]` into pieces of at most a few NM.
   - A line between two points on the same parallel follows the parallel (FIR borders along a parallel are drawn that way), and other lines follow the great circle.
   - Testable offline and independent of the projection. But it only helps EW-started windows, and every EW profile and ASR must then name the copy.
   - The sector-file prompt is a no-go for the user: EuroScope asks "New sectorfile … make it the active sectorfile?" whenever an ASR's `SECTORFILE:` differs from the active sector file.
   - More points mean more drawing time. Measure the redraw (about 50 ms for Norway-wide today) before and after.
2. **Patch the cache build** in `RebuildChxElements` (0x422820 and 0x4C3EC0) to add points between two coordinates (`CChxLine::AddCoord`). This works for every EuroScope, but needs the build loops reverse-engineered first. TopSky's maps (projected per point, drawn in pixels) stay straight either way.

## Testing it live

The rules are in `AGENTS.md`: ask before every live test that opens EuroScope windows, and touch only what you created. What worked on 2026-12-07:

- **Sandbox:**
  - Copy `%APPDATA%\EuroScope\ENOR`, the sector file, `.ese`, `.rwy` and `Norway NC.prf` to a temp folder.
  - Set `m_AutoProxyMode:0` in the copied `ENOR\Settings\General.txt`.
  - Rewrite every copied ASR's `SECTORFILE:` to the sandbox folder (case-insensitive: some say `Euroscope`).
  - Write a settings file there with `Profile`, `EuroScope` (a patched copy of the program folder) and `AirportSettings` `{"*": {"GENERAL": {"m_AutoProxyMode": "0"}}}`.
- **Patching the copy:** `EWPatcher.exe --apply … --path <copy>` exits 2 while any EuroScope runs, even for a temp copy. Patch it through `EWPatcher.Core` instead (`EuroScopeImage.Apply(original, patches)`, from a throwaway project).
- **Starting:** rebuild the toolbar first (`mise run build:toolbar`). It fails while the user's toolbar runs from `toolbar\bin`. Then run `toolbar\bin\EWLayout.exe <ICAO> --settings <file>`, or start `EuroScope.exe "<sandbox>\EW\main.prf"` in the sandbox folder with `__COMPAT_LAYER=RunAsInvoker`.
- **Checking:**
  - Read `refLat`/`refLon` from the process (module base + 0x1BF8B0) to see the centre.
  - Read the first bytes of 0x440700 and 0x440940 (RVA 0x40700/0x40940) to see which cave is in.
  - The user drags the map; posted mouse messages are no substitute for a real drag.
- **Timing:** `QueryThreadCycleTime` on EuroScope's UI thread, around a channel command (`.ew view`, `.ew dcenter`), calibrated against a spin on your own thread. `GetThreadTimes` ticks only every 15.6 ms.

## Order of work

1. The C++ class and unit tests; agree φ0 and the clamps with the user.
2. Exclusive patches and the Recentre patch in the patcher, with tests, and the stereographic patch still passing its 4 750-point check.
3. The Lambert caves, `mise run caves`, and the patch with its `--exe … lambert` check.
4. The plug-in's `ExeProjection`.
5. The patcher window.
6. The pages of `docs/euroscope/` the change concerns (its README says which), README and `docs/configuration.md` if settings change.
7. A live test in a sandbox.
8. Densification, as its own piece of work, with the user's choice of where it happens.
