# What EuroWrapper knows about EuroScope

EuroScope 3.2.3.2 is closed source, and its plug-in SDK (`EuroScopePlugIn.h`) covers only part of what EuroWrapper needs. These pages collect what was found by testing EuroScope and by reading its machine code. Everything here is specific to 3.2.3.2.

## Which page to read

Each page covers one kind of task. Read the one for yours, and the pages it links to when a fact you need lives there.

- Changing how EW starts EuroScope, which profile, ASR and settings copies its windows get, how they are placed and framed (radar area, `SetDisplayArea`, `.dcenter`, typed commands, the chat at startup, lists and panels), or running a test with traffic → [windows.md](windows.md)
- Changing the command row and chat strip under the radar, `CommandBarHeight`/`ChatTabsHeight`, or the Hideable status line patch and `.ew statusline` → [status-line.md](status-line.md)
- Changing what EuroScope shows while it loads, or the Loading notification patch → [loading-screen.md](loading-screen.md)
- Changing how positions become pixels, how `.ew view` frames a view, or anything that relies on EuroScope's own flat projection, its distances and bearings, or its cached map → [projection.md](projection.md)
- Changing the Stereographic patch, `ExeProjection`, lines along parallels, or adding another projection → [stereographic.md](stereographic.md), after [projection.md](projection.md)
- Changing what happens when the map is dragged: the re-centre on release, the FollowDrag patch, panning and redraws → [follow-drag.md](follow-drag.md)
- Changing magnetic headings: the Magnetic hooks in the exe, `ExeMagnetic`, `SdkMagnetic`, the WMM model → [magnetic.md](magnetic.md)
- Reading EuroScope's machine code, or giving a patch caves in `.esrsz` → [Reading EuroScope's code](#reading-euroscopes-code), below

## Adding findings

Add a finding to the page of the task that found it, next to the facts it extends. If no page fits, start one and add a line for it above. Code comments cite a page and a section heading, so when renaming a heading, grep the repository for the page's name and update the citations.

## Reading EuroScope's code

`EuroScope.exe` is a 32-bit MFC program. Its map drawing lives in `CacheXDll.dll` (classes named `CChx...`). Both ship with PDB files in the EuroScope folder, and so does `EuroScopePlugInDll.dll`, the SDK's side of the plug-in interface.

- `CacheXDll.pdb` and `EuroScopePlugInDll.pdb` match their DLLs.
- `EuroScope.pdb` is from a **different build** than the installed 3.2.3.2: its addresses are off by a delta that changes through the file (+0x2120 around `EuroScopeCoord.obj`, about +0x19B0 at `CEuroScopeDlg::OnSize`). Function names can still be matched to the exe by their length: a run of functions from one object file keeps its sequence of lengths.
- `EuroScope.exe` is built for ASLR (`DllCharacteristics` 0x8140, with DYNAMIC_BASE). Addresses in these pages are virtual addresses at the preferred base 0x400000; at run time, use the module base plus the RVA (address − 0x400000).
- Read only a copy. The user's EuroScope is usually running, and `EWPatcher.exe` is what changes the installed exe.

### The patches' caves in `.esrsz`

Each patch owns a fixed range of `.esrsz` (`PatchSection.cs`): Borderless +0x000…+0x3FF (the strip design in [status-line.md](status-line.md) claims +0x2F0…+0x3FC of it), LoadingNotification +0x600…+0x7CB, Stereographic +0x800…+0xFEA (full: findCentre took the rest, and `wrapPi` sits in followDrag's old re-anchoring bytes) and its magnetic hooks +0x400…+0x4FF (`MagneticPatch.cs`, applied with it). FollowDrag +0x500…+0x53E (`caves/FollowDrag.asm`). Stereographic's distance-tool labels +0x540…+0x58F (`DistanceLabelPatch.cs`, `caves/DistanceLabel.asm`, applied with it), and its sector rebuilds +0x590…+0x5F7 (`SectorRebuildPatch.cs`, `caves/SectorRebuild.asm`, applied with it). +0x5F8…+0x5FF is free. The section ends with the highest range in use, rounded to the 0x200 file alignment: 0x400 with Borderless alone, as before, 0x800 with LoadingNotification, 0x1000 with Stereographic, the most one page holds. `SizeOfImage` already covers the page.
