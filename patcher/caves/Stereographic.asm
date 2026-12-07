; EuroScope 3.2.3.2's map projection, made stereographic: EWPatcher's Stereographic patch.
; `mise run caves` assembles this file and prints the bytes StereographicPatch.cs carries; it refuses
; output that needs relocations, since the patch section has none.
;
; Both caves replace a CEuroScopeCoord member (docs/EuroScope.md, "The map projection"); the patch
; puts `jmp` to them over the first bytes of each, so they run with the original's stack and
; registers: __thiscall, `this` in ECX, one pointer on the stack, `ret 4`.
;   GetAsChxCoord       0x440700: lat/lon -> map plane (NM east and north of the centre)
;   LoadFromScreenCoord 0x440940: map plane -> lat/lon, sets `valid`
; They mirror ew::Stereographic in plugin/src/Projection.cpp operation by operation, so the
; plug-in frames views in the same plane; the patcher's tests run them against it.
;
; Position independent: data and EuroScope's globals are reached from a `call`/`pop` base.
; The x87 does the trigonometry (fsincos, fpatan), so nothing is imported.

.686
.model flat
option casemap:none

CAVE_VA    equ 78D400h  ; .esrsz + 0x400 at the preferred image base
REF_LON_VA equ 5BF8B0h  ; double, written by CEuroScopeCoord::UseAsReference (.dcenter)
REF_LAT_VA equ 5BF8B8h

; CEuroScopeCoord { double lon @0; double lat @8; bool valid @16 }; CChxCoord { double x @0, y @8 }
LON   equ 0
LAT   equ 8
VALID equ 16
X     equ 0
Y     equ 8

public toPlane, fromPlane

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

end
