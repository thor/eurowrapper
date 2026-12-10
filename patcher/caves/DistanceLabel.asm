; The distance tool's heading labels turned with the line on screen: part of EWPatcher's Stereographic
; patch, in its own range of the patch section; `mise run caves` assembles it and prints the bytes
; DistanceLabelPatch.cs carries.
;
; The label (0x434130) turns its text by 90 - (true heading - the view's rotation), as if north were
; straight up everywhere. On the stereographic map north leans away from the centre, so the text leaned
; off its line: clockwise of it right of the centre, anticlockwise left of it
; (docs/euroscope/stereographic.md, "Lines drawn outside the cache"). The angle is computed at
; 0x434634..0x43464A; its last two instructions, `divsd xmm1, xmm6` and `subsd xmm0, xmm1`
; (XMM0 = the heading, XMM1 = the rotation times 180, XMM6 = pi), become `call labelAngle` and three
; nops. labelAngle puts in XMM0 the line's angle on screen instead, clockwise from straight up, from
; the pixels the tool has just stored in the line, and does what they did when both ends are on the
; same pixel. It uses only the x87 and keeps every other register: the code after it still needs
; XMM2 to XMM6, and XMM1 is reloaded at once.

.686
.xmm
.model flat
option casemap:none

LINE_PIXELS equ 38h  ; ints: the drawn start's x, y, then B's x, y (0x4345D9..0x4345FE)

public labelAngle

.code
caveStart:

labelAngle:
    push  eax
    push  edx
    mov   eax, [esi+LINE_PIXELS+8]
    sub   eax, [esi+LINE_PIXELS]       ; dx
    mov   edx, [esi+LINE_PIXELS+12]
    sub   edx, [esi+LINE_PIXELS+4]     ; dy, down the screen
    push  eax
    or    eax, edx
    pop   eax
    jz    asBefore
    neg   edx                          ; up the screen
    push  edx
    push  eax
    fild  dword ptr [esp]              ; dx
    fild  dword ptr [esp+4]            ; -dy, dx
    fpatan                             ; atan2(dx, -dy)
    call  base
base:
    pop   eax
    fdiv  qword ptr [eax + (kRadiansPerDegree - base)]
    fstp  qword ptr [esp]
    movsd xmm0, qword ptr [esp]
    add   esp, 8
    pop   edx
    pop   eax
    ret
asBefore:
    divsd xmm1, xmm6
    subsd xmm0, xmm1
    pop   edx
    pop   eax
    ret

    align 8
kRadiansPerDegree dq 3F91DF46A2529D39h  ; pi / 180, as Stereographic.asm

end
