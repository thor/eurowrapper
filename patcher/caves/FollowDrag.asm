; The map bitmap and what is drawn over it stay together while the centre follows a drag: EWPatcher's
; FollowDrag patch. `mise run caves` assembles this file and prints the bytes FollowDragPatch.cs
; carries; it refuses output that needs relocations, since the patch section has none.
;
; While the map is dragged, CacheXDll's window keeps the bitmap it drew and blits it at the drag's
; offset (CChxWindow +104h/+108h, set by CChxView::SetMainBitmapOffset); aircraft, tags and plug-in
; drawings are drawn over it through the view's current area. A redraw of the bitmap (OnPaint with a
; pending Refresh) draws it for that current area and blits it at (0, 0), but leaves the offset as it
; was, so every later paint of the drag puts the map that offset away from the drawings. FollowDrag's
; re-centres redraw the map during the drag, one mouse move after they reset the offset: the drawings
; were 7-9 px off the map until the next re-centre (docs/EuroScope.md, "The centre follows a drag").
;
; rebaseDrag runs where EuroScope's view starts drawing a new bitmap, in its override of
; CChxView::DrawSpecialElementsOnBitmapBeforeMap (0x43BDE0, ECX = the view): during a drag it moves
; the drag's anchor pixel by the offset and sets the offset to 0, which is where the new bitmap is.
; The mouse move works its offset out from the anchor, so the drag goes on from the new bitmap.
;
; Position independent: EuroScope's globals are reached from a `call`/`pop` base, and the jump back
; is rel32.

.686
.model flat
option casemap:none

CAVE_VA    equ 78D500h  ; .esrsz + 0x500 at the preferred image base

DRAG_VA    equ 5BF8F8h  ; the map's drag command, the active command of every radar view
DRAG_STATE equ 44h      ; 5 while the map is dragged
DRAG_PIXEL equ 20h      ; the anchor: the cursor's pixel, POINT

VIEW_WINDOW   equ 30h   ; CChxView: its CChxWindow
WINDOW_OFFSET equ 104h  ; CChxWindow: the main bitmap's offset, POINT

BEFORE_MAP_BACK_VA equ 43BDE6h  ; after `push ebp`, `mov ebp, esp`, `sub esp, 58h`, which the jump replaces

JMPVA macro target
    db 0E9h
    dd (target - CAVE_VA) - ($ - caveStart) - 4
endm

public rebaseDrag

.code
caveStart:

rebaseDrag:
    call  rebaseBase
rebaseBase:
    pop   edx
    RB    equ (rebaseBase - caveStart)
    cmp   dword ptr [edx + (DRAG_VA + DRAG_STATE - CAVE_VA) - RB], 5
    jne   rebaseDone
    mov   eax, [ecx+VIEW_WINDOW]
    test  eax, eax
    jz    rebaseDone
    push  ecx
    xor   ecx, ecx
    xchg  ecx, [eax+WINDOW_OFFSET]
    add   [edx + (DRAG_VA + DRAG_PIXEL - CAVE_VA) - RB], ecx
    xor   ecx, ecx
    xchg  ecx, [eax+WINDOW_OFFSET+4]
    add   [edx + (DRAG_VA + DRAG_PIXEL + 4 - CAVE_VA) - RB], ecx
    pop   ecx
rebaseDone:
    push  ebp
    mov   ebp, esp
    sub   esp, 58h
    JMPVA BEFORE_MAP_BACK_VA

end
