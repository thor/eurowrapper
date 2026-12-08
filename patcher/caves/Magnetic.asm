; Magnetic headings by position: the sector file's one variation ([sector+0C0h], from [INFO]) replaced
; by Stereographic.asm's magneticCorrection at the position each heading concerns, in 11 of the places
; EuroScope 3.2.3.2 reads it (docs/EuroScope.md, "Magnetic headings on the distance tool"). Part of
; EWPatcher's Stereographic patch, in its own range of the patch section; `mise run caves` assembles
; it and prints the bytes MagneticPatch.cs carries.
;
; Each site's 8-byte instruction on [eax+0C0h] becomes `call <stub>` and three nops. The stub pushes
; which XMM register the instruction wrote and how, points EAX at the position, and calls
; `correction`, which does the same to that register with the correction at the position. Every
; site has EAX = the active sector, and keeps values in every other register and in the x87 and XMM
; registers; `correction` keeps them all (fxsave), and leaves EAX as the sector. No site reads the
; flags these instructions leave.

.686
.xmm
.model flat
option casemap:none

CAVE_VA    equ 78D400h  ; .esrsz + 0x400 at the preferred image base
REF_LON_VA equ 5BF8B0h  ; the projection centre, which .dcenter and a drag set: the window's centre
REF_LAT_VA equ 5BF8B8h
SECTOR_VA  equ 5C79F4h
; Stereographic.asm's magneticCorrection(sector, const CEuroScopeCoord*), cdecl, ST0: the plug-in's
; model at the position while it runs, else the sector's variation, as for an invalid position.
MAGNETIC_CORRECTION_VA equ 78DDA1h

CALLVA macro target
    db 0E8h
    dd (target - CAVE_VA) - ($ - caveStart) - 4
endm

LON   equ 0
LAT   equ 8
VALID equ 16

; What the site's instruction did with the variation, to XMM register n: push n * 16 + one of these.
LOAD     equ 0  ; movsd xmmN, [eax+0C0h]
ADD_TO   equ 1  ; addsd xmmN, [eax+0C0h]
SUB_FROM equ 2  ; subsd xmmN, [eax+0C0h]
; EAX for a place with no position.
NO_POSITION equ 0  ; the sector's variation
CENTRE      equ 1  ; the window's centre

public correction, headingDrag, headingToFly, headingPopup, northUp, simCommandedTag, pluginVariation
public reportHeading, simHeadingTag, variationButton, simTypedHeading, simStatus

.code
caveStart:

; [esp+4] = n * 16 + LOAD, ADD_TO or SUB_FROM; EAX = a CEuroScopeCoord, NO_POSITION or CENTRE.
; `ret 4`.
SAVE   equ 0     ; [esp+..] fxsave area, 16-aligned; XMM n at +160 + 16 n
CENTRE_POSITION equ 512
correction:
    pushad
    mov   ebp, esp
    sub   esp, 512 + 24
    and   esp, -16
    fxsave [esp+SAVE]
    call  base
base:
    pop   ebx
    sub   ebx, base - caveStart
    cmp   eax, CENTRE
    ja    havePosition
    lea   edx, [esp+CENTRE_POSITION]
    mov   [edx+VALID], al               ; NO_POSITION leaves it invalid
    fld   qword ptr [ebx + (REF_LON_VA - CAVE_VA)]
    fstp  qword ptr [edx+LON]
    fld   qword ptr [ebx + (REF_LAT_VA - CAVE_VA)]
    fstp  qword ptr [edx+LAT]
    mov   eax, edx
havePosition:
    push  eax
    mov   eax, [ebx + (SECTOR_VA - CAVE_VA)]
    mov   [ebp+28], eax                 ; EAX as popad restores it
    push  eax
    CALLVA MAGNETIC_CORRECTION_VA
    add   esp, 8
    movzx eax, byte ptr [ebp+36]
    mov   ecx, eax
    and   ecx, 0F0h
    lea   ecx, [esp+ecx+SAVE+160]
    and   eax, 3
    jz    load
    dec   eax
    jz    addTo
    fsubr qword ptr [ecx]
    jmp   store
addTo:
    fadd  qword ptr [ecx]
    jmp   store
load:
    fldz
    fstp  qword ptr [ecx+8]             ; movsd from memory clears the upper half
store:
    fstp  qword ptr [ecx]
    fxrstor [esp+SAVE]
    mov   esp, ebp
    popad
    ret   4

; 0x42F109 addsd xmm1 (0x42EE80): a heading dragged from an aircraft. Its line starts at the flight
; plan's position, copied to [ebp-0D8h].
headingDrag:
    push  1 * 16 + ADD_TO
    lea   eax, [ebp-0D8h]
    call  correction
    ret

; 0x461B78 movsd xmm4 (0x461990): the line's heading to fly, rounded to whole magnetic steps; xmm4 is
; added before rounding and subtracted after. ESI = the line, A at +08h.
headingToFly:
    push  4 * 16 + LOAD
    lea   eax, [esi+08h]
    call  correction
    ret

; 0x47030A addsd xmm1 (0x470280): the heading popup, centred on the aircraft's heading.
; [ebp+8] = the flight plan, its position at +0F0h.
headingPopup:
    push  1 * 16 + ADD_TO
    mov   eax, [ebp+8]
    add   eax, 0F0h
    call  correction
    ret

; 0x472B39 movsd xmm0 (0x4715E0): the screen's rotation, toggled between 0 and the variation.
northUp:
    push  0 * 16 + LOAD
    jmp   atCentre

; 0x49822E movsd xmm1 (0x498220): the variation the SDK's CPosition::DirectionTo adds; it passes no
; position.
pluginVariation:
    push  1 * 16 + LOAD
    jmp   atCentre

; 0x4D108E movsd xmm0 (0x4D1050): a dialog button that copies the variation into a field.
variationButton:
    push  0 * 16 + LOAD
atCentre:
    mov   eax, CENTRE
    call  correction
    ret

; 0x47F8A7 movsd xmm0 (0x47EFA0): the simulator's commanded heading in a tag. ECX = the radar target,
; its latest report at +3Ch, the report's position at +18h.
simCommandedTag:
    push  0 * 16 + LOAD
    mov   eax, [ecx+3Ch]
    jmp   reportPosition

; 0x4ECF09 movsd xmm1 (0x4ECE6E): the simulator's "is on heading". ESI = the radar target.
simStatus:
    push  1 * 16 + LOAD
    mov   eax, [esi+3Ch]
reportPosition:
    test  eax, eax
    jz    noReport                      ; NO_POSITION
    add   eax, 18h
noReport:
    call  correction
    ret

; 0x4A473E movsd xmm1 (0x4A4730): a position report's heading (+48h), made magnetic, for flight
; plans, reports and simulated aircraft. ECX = the report, its position at +10h.
reportHeading:
    push  1 * 16 + LOAD
    lea   eax, [ecx+10h]
    call  correction
    ret

; 0x4A4A25 movsd xmm0 (0x4A49B0): the simulator's heading tag item, both the reported and the
; commanded heading. ECX = the latest report, its position at +18h.
simHeadingTag:
    push  0 * 16 + LOAD
    lea   eax, [ecx+18h]
    call  correction
    ret

; 0x4DFA8E subsd xmm1 (0x4DFA60): a magnetic heading typed for a simulated aircraft, made true.
; EDX = the aircraft, its position at +370h.
simTypedHeading:
    push  1 * 16 + SUB_FROM
    lea   eax, [edx+370h]
    call  correction
    ret

end
