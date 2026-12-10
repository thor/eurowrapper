; Empties the projected sector polygons before EuroScope refills them: part of EWPatcher's Stereographic
; patch, in its own range of the patch section; `mise run caves` assembles it and prints the bytes
; SectorRebuildPatch.cs carries.
;
; CAirspaceSectors::RebuildChxElements (0x422820) and CSectorFileRadarSection::RebuildChxElements
; (0x4C3EC0) refill each sector polygon by index: UpdateCoord(i) while i is below the polygon's point
; count, AddCoord only past it. They assume one point per position. Stereographic.asm's curveAddCoord
; adds points along parallels on the first build, so every later rebuild (each .dcenter, and each
; re-centre after a drag) wrote to the wrong indices and left the added points at the first centre's
; plane coordinates: stray vertices and slivers that stayed fixed on screen while the map moved
; (docs/euroscope/stereographic.md, "Lines along parallels"). Each rebuild now enters here first: this
; sets the point count of every polygon it refills to 0, so it appends every point again, curved for
; the current centre. The array keeps its memory, as CArray::SetSize does for a size that only grows.
;
; Entered by `jmp` from each function's first 6 bytes (push ebp; mov ebp, esp; sub esp, 4Ch), with
; the caller's stack and ECX = this; runs them and jumps back. Keeps every register the function
; reads: ECX, EBX, ESI, EDI, EBP.

.686
.model flat
option casemap:none

CAVE_VA            equ 78D590h  ; .esrsz + 0x590 at the preferred image base
SECTORS_BACK_VA    equ 422826h
RADAR_BACK_VA      equ 4C3EC6h
LINE_COUNT         equ 0D4h     ; CChxLine: the number of points (CArray size), as AddCoord keeps it

JMPVA macro target
    db 0E9h
    dd (target - CAVE_VA) - ($ - caveStart) - 4
endm

public rebuildSectors, rebuildRadar

.code
caveStart:

; 0x422820: three arrays of airspace elements on `this`, each a pointer array with its count after it,
; and the polygon each element's positions are projected into: its point count at polygon + 0D4h.
rebuildSectors:
    push  esi
    push  edi
    push  24h
    pop   eax
    mov   edx, 18h + LINE_COUNT
    call  emptyPolygons
    mov   al, 38h
    mov   edx, 148h + LINE_COUNT
    call  emptyPolygons
    mov   al, 4Ch
    mov   edx, 20h + LINE_COUNT
    call  emptyPolygons
    jmp   prologue

; 0x4C3EC0: the sector file's regions.
rebuildRadar:
    push  esi
    push  edi
    push  24h
    pop   eax
    mov   edx, 20h + LINE_COUNT
    call  emptyPolygons
    pop   edi
    pop   esi
    push  ebp
    mov   ebp, esp
    sub   esp, 4Ch
    JMPVA RADAR_BACK_VA

; ECX = this, EAX = the array's offset in it (its count follows), EDX = the offset of the polygon's
; point count in each element. Uses ESI and EDI; keeps ECX and EDX; returns EAX = 0, so the caller
; can set the next offset in AL. EuroScope's own loops read the elements without a null check.
emptyPolygons:
    mov   esi, [ecx+eax]
    mov   edi, [ecx+eax+4]
emptyNext:
    dec   edi
    js    emptyDone
    mov   eax, [esi+edi*4]
    and   dword ptr [eax+edx], 0
    jmp   emptyNext
emptyDone:
    xor   eax, eax
    ret

prologue:
    pop   edi
    pop   esi
    push  ebp
    mov   ebp, esp
    sub   esp, 4Ch
    JMPVA SECTORS_BACK_VA

end