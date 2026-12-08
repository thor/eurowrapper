; EuroScope 3.2.3.2's map projection, made stereographic: EWPatcher's Stereographic patch.
; `mise run caves` assembles this file and prints the bytes StereographicPatch.cs carries; it refuses
; output that needs relocations, since the patch section has none.
;
; Both caves replace a CEuroScopeCoord member (docs/EuroScope.md, "The map projection"); the patch
; puts `jmp` to them over the first bytes of each, so they run with the original's stack and
; registers: __thiscall, `this` in ECX, one pointer on the stack, `ret 4`.
;   GetAsChxCoord       0x440700: lat/lon -> map plane (NM east and north of the centre)
;   LoadFromScreenCoord 0x440940: map plane -> lat/lon, sets `valid`
; They mirror ew::Stereographic in toolbar/plugin/src/Projection.cpp operation by operation, so the
; plug-in frames views in the same plane; the patcher's tests run them against it.
;
; Position independent: data and EuroScope's globals are reached from a `call`/`pop` base.
; The x87 does the trigonometry (fsincos, fpatan), so nothing is imported.
;
; When a drag of the map ends, the centre moves so that the grabbed point stays under the cursor
; (docs/EuroScope.md, "The centre follows a drag"): followRelease runs .dcenter's sequence on the
; centre findCentre gives, before the release's redraw.

.686
.xmm
.model flat
option casemap:none

CAVE_VA    equ 78D800h  ; .esrsz + 0x800 at the preferred image base
REF_LON_VA equ 5BF8B0h  ; double, written by CEuroScopeCoord::UseAsReference (.dcenter)
REF_LAT_VA equ 5BF8B8h

; What .dcenter (CEuroScopeDlg::_CompileDisplayCenterCommand, 0x44CC00) calls, in its order.
SCREENS_VA          equ 5C3EA8h  ; the radar screens' list, `this` of the three screen loops
SECTOR_VA           equ 5C79F4h  ; pointer to the active sector file
SAVE_AREAS_VA       equ 467E90h  ; each screen keeps its display area's corners as positions
USE_AS_REFERENCE_VA equ 440E70h
REBUILD_SECTORS_VA  equ 422820h  ; CAirspaceSectors::RebuildChxElements, sector + 0x34C
REBUILD_RADAR_VA    equ 4C3EC0h  ; CSectorFileRadarSection::RebuildChxElements, sector + 0x3BC
AFTER_RECENTRE_VA   equ 467710h  ; (0)
RESTORE_AREAS_VA    equ 466630h  ; each screen's corners projected again and set as its area
LOAD_FROM_SCREEN_VA equ 440940h  ; LoadFromScreenCoord: fromPlane below, through the patched jump

; CChxView: display area (x0, y0, x1, y1 in the plane, fitted to the window); SetDisplayArea(const
; CChxRect&) is its vtable slot 2, as 0x466650 calls it.
VIEW_AREA           equ 70h
SET_DISPLAY_AREA    equ 8
; The drag's mouse move (0x4426A0, frame in EBP) after it has shifted the bitmap: EDI = dx, ESI = dy
; from the anchor. followDrag replaces its `jmp` to the common exit.
MOVE_DONE_VA        equ 443329h
MOVE_HANDLER        equ -0ACh    ; [ebp+..] the drag handler
MOVE_VIEW           equ -0A4h    ; [ebp+..] the CChxView
MOVE_CURSOR         equ -0BCh    ; [ebp+..] the cursor in client pixels, POINT
; The drag handler: the plane point under the cursor at the drag's start, and that pixel.
ANCHOR_PLANE        equ 10h
ANCHOR_PIXEL        equ 20h
; When the drag last re-centred: low dword of the interrupt time, in the last dword of .data's last
; page. The loader maps that page whole, writable and zeroed, but .data's VirtualSize ends at
; 0x5CFE20 (0x5CFE24 with HideableStatusLine's mode dword), so nothing else uses it; this section
; is read-only, and a patch can't share HideableStatusLine's VirtualSize site to claim it.
LAST_RECENTRE_VA    equ 5CFFFCh
INTERRUPT_TIME      equ 7FFE0008h ; KUSER_SHARED_DATA.InterruptTime, 100 ns, at a fixed address
FOLLOW_INTERVAL     equ 1000000  ; 100 ms
FOLLOW_MIN_PX       equ 16       ; no re-centre for a nudge

; The release of a drag (0x443EE0, pan state), before SetMainBitmapOffset(area, 0, 0) and Refresh,
; which only invalidate: ESI = the CChxView. followRelease replaces `movups xmm0, [esi+70h]`, `push 0`.
RELEASE_BACK_VA     equ 4442B7h

; CChxLine (CacheXDll.dll): the points as CChxCoord[] and their number, as AddCoord itself uses them.
LINE_POINTS         equ 0D0h
LINE_COUNT          equ 0D4h
ADD_COORD_IAT       equ 55F164h  ; CChxLine::AddCoord(CChxCoord, int index), __thiscall, ret 20

; The distance tool (its line: CEuroScopeCoord A at +08h and B at +20h, the true heading A -> B at
; +48h, that plus 180 at +50h, set by 0x462690) and its label (0x434130), which adds the sector
; file's one magnetic variation ([sector+0C0h], from [INFO]) to both headings.
SECTOR_VARIATION    equ 0C0h
LINE_A              equ 08h
LINE_B              equ 20h
LINE_HEADING_BACK   equ 50h
ANGLE_TO_VA         equ 440480h  ; CEuroScopeCoord::AngleTo(const CEuroScopeCoord&): true, ret 4, ST0
MAGNETIC_OUT_BACK_VA  equ 4346A6h  ; after `movsd xmm0, [eax+0C0h]`, which magneticOutHook replaces
MAGNETIC_BACK_BACK_VA equ 4346C6h  ; after `addsd xmm0, [esi+50h]`, which magneticBackHook replaces
; Set by the EW plug-in while it runs, else 0: double __cdecl (const CEuroScopeCoord*), the
; correction from true to magnetic at that position (minus the declination), in ST0. In the last
; page of .data, past its VirtualSize, beside LAST_RECENTRE_VA.
MAGNETIC_MODEL_VA   equ 5CFFF8h

; `call`/`jmp` rel32 to EuroScope's code: the section keeps its distance from .text at any base.
CALLVA macro target
    db 0E8h
    dd (target - CAVE_VA) - ($ - caveStart) - 4
endm
JMPVA macro target
    db 0E9h
    dd (target - CAVE_VA) - ($ - caveStart) - 4
endm

; CEuroScopeCoord { double lon @0; double lat @8; bool valid @16 }; CChxCoord { double x @0, y @8 }
LON   equ 0
LAT   equ 8
VALID equ 16
X     equ 0
Y     equ 8

public toPlane, fromPlane, followDrag, followRelease, curveAddCoord, magneticOutHook, magneticBackHook, magneticCorrection, backHeading

.code
caveStart:

; GetAsChxCoord(CChxCoord* out): (0, 0) for an invalid position, like the original.
toPlane:
    mov   eax, [esp+4]
    xor   edx, edx
    mov   [eax], edx
    mov   [eax+4], edx
    mov   [eax+8], edx
    mov   [eax+12], edx
    cmp   byte ptr [ecx+VALID], 0
    je    toPlaneDone

    push  ebp
    mov   ebp, esp
    sub   esp, 48
    call  toPlaneBase
toPlaneBase:
    pop   edx
    TB    equ (toPlaneBase - caveStart)
    ; [ebp-8] sin lat, [ebp-16] cos lat, [ebp-24] sin dLon, [ebp-32] cos dLon,
    ; [ebp-40] sin centre lat, [ebp-48] cos centre lat
    fld   qword ptr [ecx+LAT]
    fmul  qword ptr [edx + (kRadiansPerDegree - toPlaneBase)]
    fsincos
    fstp  qword ptr [ebp-16]
    fstp  qword ptr [ebp-8]
    fld   qword ptr [ecx+LON]
    fsub  qword ptr [edx + (REF_LON_VA - CAVE_VA) - TB]
    fmul  qword ptr [edx + (kRadiansPerDegree - toPlaneBase)]
    fsincos
    fstp  qword ptr [ebp-32]
    fstp  qword ptr [ebp-24]
    fld   qword ptr [edx + (REF_LAT_VA - CAVE_VA) - TB]
    fmul  qword ptr [edx + (kRadiansPerDegree - toPlaneBase)]
    fsincos
    fstp  qword ptr [ebp-48]
    fstp  qword ptr [ebp-40]

    ; a = cos lat * cos dLon; cos c = sin c0 * sin lat + cos c0 * a
    fld   qword ptr [ebp-16]
    fmul  qword ptr [ebp-32]            ; a
    fld   qword ptr [ebp-40]
    fmul  qword ptr [ebp-8]             ; sin c0 sin lat, a
    fld   qword ptr [ebp-48]
    fmul  st, st(2)                     ; cos c0 a, sin c0 sin lat, a
    faddp st(1), st                     ; cos c, a
    fld1
    faddp st(1), st                     ; 1 + cos c, a
    ; scale = 2R / max(1 + cos c, minimum): the antipode would be infinitely far
    fld   qword ptr [edx + (kMinimumDenominator - toPlaneBase)]
    fcomi st, st(1)
    fcmovb st, st(1)
    fstp  st(1)                         ; denominator, a
    fdivr qword ptr [edx + (kTwoEarthRadiiNm - toPlaneBase)]   ; scale, a

    ; y = scale * (cos c0 * sin lat - sin c0 * a)
    fxch  st(1)                         ; a, scale
    fmul  qword ptr [ebp-40]            ; sin c0 a, scale
    fld   qword ptr [ebp-48]
    fmul  qword ptr [ebp-8]             ; cos c0 sin lat, sin c0 a, scale
    fsubrp st(1), st                    ; cos c0 sin lat - sin c0 a, scale
    fmul  st, st(1)                     ; y, scale
    mov   eax, [ebp+8]
    fstp  qword ptr [eax+Y]
    ; x = scale * cos lat * sin dLon
    fld   qword ptr [ebp-16]
    fmul  qword ptr [ebp-24]
    fmulp st(1), st
    fstp  qword ptr [eax+X]

    mov   esp, ebp
    pop   ebp
toPlaneDone:
    ret   4

; LoadFromScreenCoord(const CChxCoord& in)
fromPlane:
    push  ebp
    mov   ebp, esp
    sub   esp, 48
    call  fromPlaneBase
fromPlaneBase:
    pop   edx
    FB    equ (fromPlaneBase - caveStart)
    mov   eax, [ebp+8]
    ; [ebp-8] rho, [ebp-16] cos c, [ebp-24] sin c, [ebp-32] cos centre lat, [ebp-40] sin centre lat
    fld   qword ptr [eax+X]
    fmul  st, st
    fld   qword ptr [eax+Y]
    fmul  st, st
    faddp st(1), st
    fsqrt                               ; rho
    fld   qword ptr [edx + (kTiny - fromPlaneBase)]
    fcomip st, st(1)
    jb    awayFromCentre
    fstp  st
    fld   qword ptr [edx + (REF_LON_VA - CAVE_VA) - FB]
    fstp  qword ptr [ecx+LON]
    fld   qword ptr [edx + (REF_LAT_VA - CAVE_VA) - FB]
    fstp  qword ptr [ecx+LAT]
    jmp   fromPlaneDone

awayFromCentre:
    fst   qword ptr [ebp-8]
    fld   qword ptr [edx + (kTwoEarthRadiiNm - fromPlaneBase)]
    fpatan                              ; atan(rho / 2R)
    fadd  st, st                        ; c
    fsincos
    fstp  qword ptr [ebp-16]
    fstp  qword ptr [ebp-24]
    fld   qword ptr [edx + (REF_LAT_VA - CAVE_VA) - FB]
    fmul  qword ptr [edx + (kRadiansPerDegree - fromPlaneBase)]
    fsincos
    fstp  qword ptr [ebp-32]
    fstp  qword ptr [ebp-40]

    ; latitude = asin(clamp(cos c * sin c0 + y * sin c * cos c0 / rho, -1, 1)),
    ; asin(v) as atan2(v, sqrt(max(0, 1 - v^2))), which also clamps
    fld   qword ptr [ebp-16]
    fmul  qword ptr [ebp-40]
    fld   qword ptr [eax+Y]
    fmul  qword ptr [ebp-24]
    fmul  qword ptr [ebp-32]
    fdiv  qword ptr [ebp-8]
    faddp st(1), st                     ; v
    fld   st
    fmul  st, st
    fld1
    fsubrp st(1), st                    ; 1 - v^2, v
    fldz
    fcomi st, st(1)
    fcmovb st, st(1)
    fstp  st(1)
    fsqrt
    fpatan
    fdiv  qword ptr [edx + (kRadiansPerDegree - fromPlaneBase)]
    fstp  qword ptr [ecx+LAT]

    ; dLon = atan2(x * sin c, rho * cos c0 * cos c - y * sin c0 * sin c)
    fld   qword ptr [eax+X]
    fmul  qword ptr [ebp-24]
    fld   qword ptr [ebp-8]
    fmul  qword ptr [ebp-32]
    fmul  qword ptr [ebp-16]
    fld   qword ptr [eax+Y]
    fmul  qword ptr [ebp-40]
    fmul  qword ptr [ebp-24]
    fsubp st(1), st
    fpatan
    fdiv  qword ptr [edx + (kRadiansPerDegree - fromPlaneBase)]
    fadd  qword ptr [edx + (REF_LON_VA - CAVE_VA) - FB]
    ; longitude in (-180, 180]: IEEE remainder by 360, as std::remainder
    fld   qword ptr [edx + (kFullCircle - fromPlaneBase)]
    fxch  st(1)
remainderLoop:
    fprem1
    fnstsw ax
    test  ah, 4                         ; C2: reduction incomplete
    jnz   remainderLoop
    fstp  st(1)
    fld   qword ptr [edx + (kMinusHalfCircle - fromPlaneBase)]
    fcomip st, st(1)
    jne   longitudeDone
    jp    longitudeDone
    fchs
longitudeDone:
    fstp  qword ptr [ecx+LON]

fromPlaneDone:
    mov   byte ptr [ecx+VALID], 1
    mov   eax, [ebp+8]
    mov   esp, ebp
    pop   ebp
    ret   4

    align 8
; Bit patterns of the doubles Projection.cpp uses, so both round the same.
kRadiansPerDegree   dq 3F91DF46A2529D39h  ; pi / 180
kTwoEarthRadiiNm    dq 40BADB7E58BD85D9h  ; 2 * 60 * 180 / pi
kMinimumDenominator dq 3F8F1D1CDFB8FA40h  ; 1 + cos(170 deg)
kFullCircle         dq 4076800000000000h  ; 360
kMinusHalfCircle    dq 0C066800000000000h ; -180
kTiny               dq 3D719799812DEA11h  ; 1e-12
kHalf               dq 3FE0000000000000h  ; 0.5

; Entered by `jmp` from the drag's mouse move once the bitmap is shifted. At most every
; FOLLOW_INTERVAL, counted from the end of the last re-centre, the centre moves as on release and
; the drag is anchored again on the cursor, as the wheel zoom does mid-drag (0x44354A).
followDrag:
    mov   eax, edi
    imul  eax, eax
    mov   ecx, esi
    imul  ecx, ecx
    add   eax, ecx
    cmp   eax, FOLLOW_MIN_PX * FOLLOW_MIN_PX
    jb    followDragDone
    push  ebx                           ; the mouse move never saved it
    call  dragBase
dragBase:
    pop   ebx
    sub   ebx, dragBase - caveStart
    mov   eax, dword ptr ds:[INTERRUPT_TIME]
    sub   eax, [ebx + (LAST_RECENTRE_VA - CAVE_VA)]
    cmp   eax, FOLLOW_INTERVAL
    jb    dragKeep
    mov   esi, [ebp+MOVE_VIEW]
    mov   edi, [ebp+MOVE_HANDLER]
    call  recentre
    ; findCentre has put the grabbed point in the anchor; the view's pixel -> plane transformation
    ; still has the old area until the repaint, so it can't give the plane point under the cursor.
    mov   eax, [ebp+MOVE_CURSOR]
    mov   [edi+ANCHOR_PIXEL], eax
    mov   eax, [ebp+MOVE_CURSOR+4]
    mov   [edi+ANCHOR_PIXEL+4], eax
    jmp   short followDragTimed
; ST0, an angle in radians, into (-pi, pi]: findCentre's, here where the re-anchoring was, since the
; section is full.
wrapPi:
    fldpi
    fadd  st, st
    fxch  st(1)
wrapPiLoop:
    fprem1
    fnstsw ax
    test  ah, 4
    jnz   wrapPiLoop
    fstp  st(1)
    ret
wrapPiEnd:
    db    (32 - (wrapPiEnd - wrapPi)) dup (90h) ; keeps every later label where the patch files expect it
followDragTimed:
    mov   eax, dword ptr ds:[INTERRUPT_TIME]
    mov   [ebx + (LAST_RECENTRE_VA - CAVE_VA)], eax
dragKeep:
    pop   ebx
followDragDone:
    JMPVA MOVE_DONE_VA

; Entered by `jmp` from the release of a drag of the map, before its own redraw; redoes the two
; instructions it replaces, after which SetMainBitmapOffset and Refresh paint the result once.
followRelease:
    push  ebx
    call  releaseBase
releaseBase:
    pop   ebx
    sub   ebx, releaseBase - caveStart
    call  recentre
    pop   ebx
    movups xmm0, xmmword ptr [esi+VIEW_AREA]
    push  0
    JMPVA RELEASE_BACK_VA

; The centre moves to findCentre's (EDI = the drag handler) with .dcenter's sequence, then the view
; in ESI gets its own area back, centred on the new centre: .dcenter's corner round trip would grow it, since
; under the new centre north tilts and the box around the tilted corners is widened again to the
; window's shape. Only invalidates; nothing is drawn here. EBX = caveStart; keeps EBX, ESI, EDI,
; as EuroScope's __thiscall functions do. Nothing to re-project without a sector file.
recentre:
    mov   eax, [ebx + (SECTOR_VA - CAVE_VA)]
    test  eax, eax
    jz    recentreDone
    sub   esp, 72                       ; [esp] CEuroScopeCoord (24 bytes), [esp+24] CChxCoord,
                                        ; [esp+40] CChxRect: the area, centred on (0, 0)
    fld   qword ptr [esi+VIEW_AREA]
    fadd  qword ptr [esi+VIEW_AREA+16]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fstp  qword ptr [esp+24]
    fld   qword ptr [esi+VIEW_AREA+8]
    fadd  qword ptr [esi+VIEW_AREA+24]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fstp  qword ptr [esp+32]
    fld   qword ptr [esi+VIEW_AREA+16]
    fsub  qword ptr [esi+VIEW_AREA]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fst   qword ptr [esp+56]
    fchs
    fstp  qword ptr [esp+40]
    fld   qword ptr [esi+VIEW_AREA+24]
    fsub  qword ptr [esi+VIEW_AREA+8]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fst   qword ptr [esp+64]
    fchs
    fstp  qword ptr [esp+48]
    mov   ecx, esp
    call  findCentre
    nop                                 ; keeps every later label where the patch files expect it
    nop
    nop
    nop
    nop
    nop
    nop
    lea   ecx, [ebx + (SCREENS_VA - CAVE_VA)]
    CALLVA SAVE_AREAS_VA
    mov   ecx, esp
    CALLVA USE_AS_REFERENCE_VA
    mov   ecx, [ebx + (SECTOR_VA - CAVE_VA)]
    add   ecx, 34Ch
    CALLVA REBUILD_SECTORS_VA
    mov   ecx, [ebx + (SECTOR_VA - CAVE_VA)]
    add   ecx, 3BCh
    CALLVA REBUILD_RADAR_VA
    push  0
    lea   ecx, [ebx + (SCREENS_VA - CAVE_VA)]
    CALLVA AFTER_RECENTRE_VA
    lea   ecx, [ebx + (SCREENS_VA - CAVE_VA)]
    CALLVA RESTORE_AREAS_VA
    lea   eax, [esp+40]
    push  eax
    mov   ecx, esi
    mov   eax, [esi]
    call  dword ptr [eax+SET_DISPLAY_AREA]
    add   esp, 72
recentreDone:
    ret

; Replaces EuroScope's `call [AddCoord]` while it builds the map's lines, with AddCoord's own
; arguments: ECX = the line, the point (CChxCoord, by value), the index (-1 appends). When the line's
; last point and the new one lie on the same parallel, the points in between go in first, along the
; parallel: the flat projection drew such a line straight along it, but here a straight line between
; the two ends cuts across it (16 NM at 82 N over 30 degrees). Enough pieces that none strays more
; than 0.005 NM from the parallel: a parallel bends like tan(lat) / R, so a piece of length L sags by
; L^2 tan(lat) / 8R, and |dLon| R cos(lat) / pieces = L gives the count below. Any other line, and
; any insert, is passed on unchanged.
ARG_POINT    equ 8                ; [ebp+..] after `push ebp`
ARG_INDEX    equ 24
PREV         equ -40h             ; CEuroScopeCoord: the line's last point
NEXT         equ -58h             ; CEuroScopeCoord: the new point
WORK         equ -70h             ; CEuroScopeCoord: a point in between
PLANE        equ -80h             ; CChxCoord
DLON         equ -88h             ; double, degrees
PIECES       equ -8Ch             ; dword
PIECE        equ -90h             ; dword
curveAddCoord:
    push  ebp
    mov   ebp, esp
    push  ebx
    push  esi
    push  edi
    sub   esp, 84h
    mov   esi, ecx
    call  curveBase
curveBase:
    pop   ebx
    sub   ebx, curveBase - caveStart
    cmp   dword ptr [ebp+ARG_INDEX], -1
    jne   curvePlain
    mov   eax, [esi+LINE_COUNT]
    test  eax, eax
    jle   curvePlain
    shl   eax, 4
    add   eax, [esi+LINE_POINTS]
    sub   eax, 16
    push  eax
    lea   ecx, [ebp+PREV]
    call  fromPlane
    lea   eax, [ebp+ARG_POINT]
    push  eax
    lea   ecx, [ebp+NEXT]
    call  fromPlane
    fld   qword ptr [ebp+PREV+LAT]
    fsub  qword ptr [ebp+NEXT+LAT]
    fabs
    fld   qword ptr [ebx + (kSameLatitude - caveStart)]
    fcomip st, st(1)
    fstp  st
    jb    curvePlain                    ; not the same latitude (or NaN)
    ; dLon = remainder(next - prev, 360), the short way round
    fld   qword ptr [ebx + (kFullCircle - caveStart)]
    fld   qword ptr [ebp+NEXT+LON]
    fsub  qword ptr [ebp+PREV+LON]
curveRemainder:
    fprem1
    fnstsw ax
    test  ah, 4
    jnz   curveRemainder
    fstp  st(1)
    fst   qword ptr [ebp+DLON]
    ; pieces = |dLon| * sqrt(R |sin lat cos lat| / (8 * 0.005)), at most kMaxPieces, rounded up
    fabs
    fmul  qword ptr [ebx + (kRadiansPerDegree - caveStart)]
    fld   qword ptr [ebp+PREV+LAT]
    fmul  qword ptr [ebx + (kRadiansPerDegree - caveStart)]
    fsincos
    fmulp st(1), st
    fabs
    fmul  qword ptr [ebx + (kPiecesScale - caveStart)]
    fsqrt
    fmulp st(1), st
    fld   qword ptr [ebx + (kMaxPieces - caveStart)]
    fcomi st, st(1)
    fcmovnb st, st(1)
    fstp  st(1)
    fadd  qword ptr [ebx + (kHalf - caveStart)]
    fistp dword ptr [ebp+PIECES]
    cmp   dword ptr [ebp+PIECES], 2
    jl    curvePlain
    mov   edi, 1
curvePiece:
    mov   [ebp+PIECE], edi
    fild  dword ptr [ebp+PIECE]
    fidiv dword ptr [ebp+PIECES]
    fmul  qword ptr [ebp+DLON]
    fadd  qword ptr [ebp+PREV+LON]
    fstp  qword ptr [ebp+WORK+LON]
    fld   qword ptr [ebp+PREV+LAT]
    fstp  qword ptr [ebp+WORK+LAT]
    mov   byte ptr [ebp+WORK+VALID], 1
    lea   eax, [ebp+PLANE]
    push  eax
    lea   ecx, [ebp+WORK]
    call  toPlane
    push  -1
    push  dword ptr [ebp+PLANE+12]
    push  dword ptr [ebp+PLANE+8]
    push  dword ptr [ebp+PLANE+4]
    push  dword ptr [ebp+PLANE]
    mov   ecx, esi
    call  dword ptr [ebx + (ADD_COORD_IAT - CAVE_VA)]
    inc   edi
    cmp   edi, [ebp+PIECES]
    jl    curvePiece
curvePlain:
    push  dword ptr [ebp+ARG_INDEX]
    push  dword ptr [ebp+ARG_POINT+12]
    push  dword ptr [ebp+ARG_POINT+8]
    push  dword ptr [ebp+ARG_POINT+4]
    push  dword ptr [ebp+ARG_POINT]
    mov   ecx, esi
    call  dword ptr [ebx + (ADD_COORD_IAT - CAVE_VA)]
    lea   esp, [ebp-12]
    pop   edi
    pop   esi
    pop   ebx
    pop   ebp
    ret   20

    align 8
kSameLatitude       dq 3EB0C6F7A0B5ED8Dh  ; 1e-6 degrees
kPiecesScale        dq 40F4FB7AB5541091h  ; R / (8 * 0.005 NM)
kMaxPieces          dq 40A0000000000000h  ; 2048

; The distance tool's label, after `mov eax, [sector]`: EAX = the active sector, ESI = the line.
; Replaces `movsd xmm0, [eax+0C0h]` (the variation added to the heading out). The label's code keeps
; values in every XMM register, and the plug-in's model may use them, so all are kept.
magneticOutHook:
    pushad
    sub   esp, 120                      ; [esp] the result, [esp+8] XMM1 to XMM7
    movdqu [esp+8], xmm1
    movdqu [esp+24], xmm2
    movdqu [esp+40], xmm3
    movdqu [esp+56], xmm4
    movdqu [esp+72], xmm5
    movdqu [esp+88], xmm6
    movdqu [esp+104], xmm7
    lea   ecx, [esi+LINE_A]
    push  ecx
    push  eax
    call  magneticCorrection
    add   esp, 8
    fstp  qword ptr [esp]
    jmp   magneticHookDone

; Replaces `addsd xmm0, [esi+50h]` (the variation plus the heading back) with backHeading.
magneticBackHook:
    pushad
    sub   esp, 120
    movdqu [esp+8], xmm1
    movdqu [esp+24], xmm2
    movdqu [esp+40], xmm3
    movdqu [esp+56], xmm4
    movdqu [esp+72], xmm5
    movdqu [esp+88], xmm6
    movdqu [esp+104], xmm7
    push  esi
    push  dword ptr [esp+124+28]        ; EAX as pushad left it: the sector
    call  backHeading
    add   esp, 8
    fstp  qword ptr [esp]
    movdqu xmm1, [esp+8]
    movdqu xmm2, [esp+24]
    movdqu xmm3, [esp+40]
    movdqu xmm4, [esp+56]
    movdqu xmm5, [esp+72]
    movdqu xmm6, [esp+88]
    movdqu xmm7, [esp+104]
    movsd xmm0, qword ptr [esp]
    add   esp, 120
    popad
    JMPVA MAGNETIC_BACK_BACK_VA

magneticHookDone:
    movdqu xmm1, [esp+8]
    movdqu xmm2, [esp+24]
    movdqu xmm3, [esp+40]
    movdqu xmm4, [esp+56]
    movdqu xmm5, [esp+72]
    movdqu xmm6, [esp+88]
    movdqu xmm7, [esp+104]
    movsd xmm0, qword ptr [esp]
    add   esp, 120
    popad
    JMPVA MAGNETIC_OUT_BACK_VA

; double __cdecl magneticCorrection(const Sector* sector, const CEuroScopeCoord* at): what to add
; to a true heading at `at`. The plug-in's model while it runs, else the sector file's variation.
magneticCorrection:
    call  correctionBase
correctionBase:
    pop   edx
    mov   ecx, [edx + (MAGNETIC_MODEL_VA - CAVE_VA) - (correctionBase - caveStart)]
    mov   eax, [esp+8]
    test  ecx, ecx
    jz    correctionFromSector
    cmp   byte ptr [eax+VALID], 0
    je    correctionFromSector
    push  eax
    call  ecx
    add   esp, 4
    ret
correctionFromSector:
    mov   eax, [esp+4]
    fld   qword ptr [eax+SECTOR_VARIATION]
    ret

; double __cdecl backHeading(const Sector* sector, const Line* line): the heading back, magnetic.
; With the plug-in's model, the true heading from B to A, which differs from the heading out plus
; 180 by the meridians' convergence, plus the correction at B; else EuroScope's own value.
backHeading:
    push  ebx
    push  esi
    mov   esi, [esp+16]                 ; the line
    call  backBase
backBase:
    pop   ebx
    mov   eax, [ebx + (MAGNETIC_MODEL_VA - CAVE_VA) - (backBase - caveStart)]
    test  eax, eax
    jz    backFromSector
    cmp   byte ptr [esi+LINE_B+VALID], 0
    je    backFromSector
    lea   eax, [esi+LINE_A]
    push  eax
    lea   ecx, [esi+LINE_B]
    CALLVA ANGLE_TO_VA
    lea   eax, [esi+LINE_B]
    push  eax
    push  dword ptr [esp+16]            ; the sector
    call  magneticCorrection
    add   esp, 8
    faddp st(1), st
    pop   esi
    pop   ebx
    ret
backFromSector:
    mov   eax, [esp+12]
    fld   qword ptr [eax+SECTOR_VARIATION]
    fadd  qword ptr [esi+LINE_HEADING_BACK]
    pop   esi
    pop   ebx
    ret

; The centre for recentre that keeps the grabbed point under the cursor: re-centring on the view's
; own centre turns the map about it (north is up only at the centre), so the point would swing away.
; The drag's anchor is the grabbed point G in the plane of the current centre, at p from the view's
; centre. The new centre C must see G at p again: at angular distance c = 2 atan(|p| / 2R), on the
; bearing theta = atan2(px, py). Then sin latG = cos c sin lat + sin c cos theta cos lat, which has
; two roots; the one within +-90 degrees nearest the view's centre is C's latitude, and
; lonC = lonG - atan2(sin theta sin c cos lat, cos c - sin lat sin latG). Exact, where repeated
; plane shifts fail near the pole. ECX = the CEuroScopeCoord to fill, ESI = the view, EDI = the drag
; handler, EBX = caveStart. Leaves the drag anchored on G for the new centre.
FC_GRAB   equ 0                         ; CEuroScopeCoord G
FC_TARGET equ 24                        ; CChxCoord p
FC_OUT    equ 40
FC_SINC   equ 44
FC_COSC   equ 52
FC_THETA  equ 60
FC_GUESSLON equ 68                      ; the view's centre: longitude in degrees, sin and cos latitude
FC_SING   equ 76
FC_COSG   equ 84
FC_LAT    equ 92                        ; the first root's latitude, radians, longitude, score
FC_LON    equ 100
FC_SCORE  equ 108
FC_PLANE  equ 116                       ; CChxCoord, the view's centre
FC_SIZE   equ 132
findCentre:
    sub   esp, FC_SIZE
    mov   [esp+FC_OUT], ecx
    lea   eax, [edi+ANCHOR_PLANE]
    push  eax
    lea   ecx, [esp+4+FC_GRAB]
    call  fromPlane
    ; the view's centre, and p = anchor - it
    fld   qword ptr [esi+VIEW_AREA]
    fadd  qword ptr [esi+VIEW_AREA+16]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fst   qword ptr [esp+FC_PLANE]
    fsubr qword ptr [edi+ANCHOR_PLANE]
    fstp  qword ptr [esp+FC_TARGET]
    fld   qword ptr [esi+VIEW_AREA+8]
    fadd  qword ptr [esi+VIEW_AREA+24]
    fmul  qword ptr [ebx + (kHalf - caveStart)]
    fst   qword ptr [esp+FC_PLANE+8]
    fsubr qword ptr [edi+ANCHOR_PLANE+8]
    fstp  qword ptr [esp+FC_TARGET+8]
    lea   eax, [esp+FC_PLANE]
    push  eax
    mov   ecx, [esp+4+FC_OUT]
    call  fromPlane
    lea   edx, [ebx + (kRadiansPerDegree - caveStart)] ; the constants, in reach of a byte from here
    mov   ecx, [esp+FC_OUT]
    fld   qword ptr [ecx+LON]
    fstp  qword ptr [esp+FC_GUESSLON]
    fld   qword ptr [ecx+LAT]
    fmul  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fsincos
    fstp  qword ptr [esp+FC_COSG]
    fstp  qword ptr [esp+FC_SING]

    ; c and theta
    fld   qword ptr [esp+FC_TARGET]
    fmul  st, st
    fld   qword ptr [esp+FC_TARGET+8]
    fmul  st, st
    faddp st(1), st
    fsqrt
    fld   qword ptr [edx + (kTwoEarthRadiiNm - kRadiansPerDegree)]
    fpatan                              ; atan(|p| / 2R)
    fadd  st, st                        ; c
    fsincos
    fstp  qword ptr [esp+FC_COSC]
    fstp  qword ptr [esp+FC_SINC]
    fld   qword ptr [esp+FC_TARGET]
    fld   qword ptr [esp+FC_TARGET+8]
    fpatan                              ; theta = atan2(px, py)
    fstp  qword ptr [esp+FC_THETA]

    ; A sin lat + B cos lat = sin latG with A = cos c, B = sin c cos theta: lat + delta =
    ; asin(sin latG / M) or pi - that, with M = sqrt(A^2 + B^2), delta = atan2(B, A)
    fld   qword ptr [esp+FC_THETA]
    fcos
    fmul  qword ptr [esp+FC_SINC]       ; B
    fld   qword ptr [esp+FC_COSC]       ; A, B
    fld   st(1)
    fmul  st, st
    fld   st(1)
    fmul  st, st
    faddp st(1), st
    fsqrt                               ; M, A, B
    fxch  st(2)                         ; B, A, M
    fxch  st(1)                         ; A, B, M
    fpatan                              ; delta, M
    fld   qword ptr [esp+FC_GRAB+LAT]
    fmul  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fsin
    fdiv  st, st(2)                     ; s, delta, M
    fstp  st(2)                         ; delta, s
    fxch  st(1)                         ; s, delta
    ; asin(s) as atan2(s, sqrt(max(0, 1 - s^2))), which also clamps
    fld   st
    fmul  st, st
    fld1
    fsubrp st(1), st
    fldz
    fcomi st, st(1)
    fcmovb st, st(1)
    fstp  st(1)
    fsqrt
    fpatan                              ; asin s, delta
    fsub  st, st(1)                     ; lat1 = asin s - delta, delta
    fld   st(1)
    fadd  st, st
    fadd  st, st(1)
    fldpi
    fsubrp st(1), st                    ; lat2 = pi - asin s - delta, lat1, delta
    fstp  st(2)                         ; lat1, lat2
    call  wrapPi
    fxch  st(1)
    call  wrapPi
    fxch  st(1)                         ; lat1, lat2
    call  rootCandidate                 ; score1, lon1, lat1, lat2
    fstp  qword ptr [esp+FC_SCORE]
    fstp  qword ptr [esp+FC_LON]
    fstp  qword ptr [esp+FC_LAT]        ; lat2
    call  rootCandidate                 ; score2, lon2, lat2
    fld   qword ptr [esp+FC_SCORE]
    fcomip st, st(1)                    ; score1 against score2
    jb    rootChosen
    fstp  st
    fstp  st
    fstp  st
    fld   qword ptr [esp+FC_LAT]
    fld   qword ptr [esp+FC_LON]
    fld   qword ptr [esp+FC_SCORE]
rootChosen:                             ; score, lon, lat
    fld1
    fchs
    fcomip st, st(1)                    ; -1 against the score: only a pole's penalty is lower
    fstp  st                            ; lon, lat
    jb    rootValid
    ; No north-up centre puts G at p: near a pole the bearings to G are limited. The view's centre,
    ; which fromPlane left in the result, stays, as before this patch; the anchor is still the
    ; point under the cursor.
    fstp  st
    fstp  st
    jmp   anchorOnTarget
rootValid:
    mov   ecx, [esp+FC_OUT]
    fld   qword ptr [edx + (kFullCircle - kRadiansPerDegree)]
    fxch  st(1)
findCentreRemainder:
    fprem1
    fnstsw ax
    test  ah, 4
    jnz   findCentreRemainder
    fstp  st(1)
    fstp  qword ptr [ecx+LON]
    fdiv  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fstp  qword ptr [ecx+LAT]
anchorOnTarget:
    ; recentre centres the view's area on (0, 0), so G is then at p: the anchor a drag that goes on needs
    fld   qword ptr [esp+FC_TARGET]
    fstp  qword ptr [edi+ANCHOR_PLANE]
    fld   qword ptr [esp+FC_TARGET+8]
    fstp  qword ptr [edi+ANCHOR_PLANE+8]
    add   esp, FC_SIZE
    ret

; ST0 a root's latitude in radians -> ST0 its score, ST1 its longitude in degrees, ST2 the latitude.
; The score is the cosine of its distance from the view's centre, less a full circle beyond a pole:
; of findCentre's two roots, the centre the drag came from wins.
rootCandidate:
    fld   st
    fsincos                             ; cos lat, sin lat, lat
    fld   qword ptr [esp+4+FC_THETA]
    fsin
    fmul  qword ptr [esp+4+FC_SINC]
    fmulp st(1), st                     ; sin theta sin c cos lat, sin lat, lat
    fxch  st(1)
    fld   qword ptr [esp+4+FC_GRAB+LAT]
    fmul  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fsin
    fmulp st(1), st
    fsubr qword ptr [esp+4+FC_COSC]     ; cos c - sin lat sin latG, sin theta sin c cos lat, lat
    fpatan
    fdiv  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fsubr qword ptr [esp+4+FC_GRAB+LON] ; lon, lat
    fld   st
    fsub  qword ptr [esp+4+FC_GUESSLON]
    fmul  qword ptr [edx + (kRadiansPerDegree - kRadiansPerDegree)]
    fcos
    fld   st(2)
    fcos
    fmulp st(1), st
    fmul  qword ptr [esp+4+FC_COSG]
    fld   st(2)
    fsin
    fmul  qword ptr [esp+4+FC_SING]
    faddp st(1), st                     ; score, lon, lat
    fld   st(2)
    fabs
    fldpi
    fmul  qword ptr [edx + (kHalf - kRadiansPerDegree)]
    fadd  qword ptr [edx + (kTiny - kRadiansPerDegree)]
    fcomip st, st(1)                    ; pi/2 against |lat|
    fstp  st
    jae   rootCandidateDone
    fsub  qword ptr [edx + (kFullCircle - kRadiansPerDegree)]
rootCandidateDone:
    ret
end