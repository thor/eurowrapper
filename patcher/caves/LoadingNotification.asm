; EuroScope 3.2.3.2's loading screen, made a notification: EWPatcher's LoadingNotification patch.
; `mise run caves` assembles this file and prints the bytes LoadingNotificationPatch.cs carries; it
; refuses output that needs relocations, since the patch section has none.
;
; At startup EuroScope maximizes its main dialog (a dark full-screen window) and centres an 800x400
; splash in it, which shows the latest loading line (docs/EuroScope.md, "The loading screen"). The
; patch keeps the dialog hidden until it is in place, and makes the splash a small window in the
; lower-right corner of the work area, above any other EuroScope's that is loading. The patch's
; in-place sites (LoadingNotificationPatch.cs) call these caves in place of three calls:
;   createNotification  0x4452FF  InitInstance: theSplashScreen.Create(...)
;   restoreIfShown      0x43C628  MoveScreenToNewPosition: m_pMainWnd->ShowWindow(SW_RESTORE)
;   showAfterPlacing    0x4459DE  InitInstance: MoveScreenToNewPosition()
;   paintText           0x504A65  CSplashScreen::OnPaint: dc.TextOut(0, y, text, len)
;
; Position independent: EuroScope's code is called with rel32 (CALLVA, JMPVA), which needs no
; relocation because the section keeps its distance from .text; imports are read from the IAT
; relative to a `call`/`pop` base.

.686
.model flat
option casemap:none

CAVE_VA  equ 78D600h  ; .esrsz + 0x600 at the preferred image base

; EuroScope's code (VAs at the preferred base)
CWND_SHOWWINDOW      equ 53C310h  ; thunk: CWnd::ShowWindow(int), __thiscall
AFX_GET_MODULE_STATE equ 53C1D8h  ; thunk: returns the state whose [+4] is the app
MOVE_SCREEN          equ 43C5B0h  ; MoveScreenToNewPosition(), __thiscall, no arguments

; Import address table slots
IAT_GET_PROC_ADDRESS   equ 55F2FCh
IAT_GET_MODULE_HANDLEA equ 55F300h
IAT_GET_WINDOW_RECT    equ 55F3FCh
IAT_IS_WINDOW_VISIBLE  equ 55F410h
IAT_SYSTEM_PARAMETERS  equ 55F450h  ; SystemParametersInfoA

APP_MAIN_WND equ 20h  ; CWinApp::m_pMainWnd
CWND_HWND    equ 20h  ; CWnd::m_hWnd
VT_CREATE_EX equ 64h  ; CWnd vtable: CreateEx(exStyle, class, name, style, x, y, w, h, hWndParent, hMenu, lpParam)

SW_SHOW         equ 5
SPI_GETWORKAREA equ 30h
NOTIFY_STYLE    equ 90800000h  ; WS_POPUP | WS_VISIBLE | WS_BORDER
NOTIFY_EXSTYLE  equ 08000088h  ; WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST: never takes the focus

SPLASH_BITMAP_H equ 400  ; the splash's rect is this plus the text strip, two lines of text high
NOTIFY_W        equ 640
MARGIN          equ 12   ; from the work area's right and bottom edges
GAP             equ 6    ; between stacked notifications
SLOTS           equ 32   ; a bit per slot in the occupied mask
TEXT_MARGIN     equ 10
DT_FLAGS        equ 4824h  ; DT_PATH_ELLIPSIS | DT_NOPREFIX | DT_SINGLELINE | DT_VCENTER

CALLVA macro target
    db 0E8h
    dd target - (CAVE_VA + ($ - caveStart) + 4)
endm

JMPVA macro target
    db 0E9h
    dd target - (CAVE_VA + ($ - caveStart) + 4)
endm

RECT_LEFT   equ 0
RECT_TOP    equ 4
RECT_RIGHT  equ 8
RECT_BOTTOM equ 12

public createNotification, restoreIfShown, showAfterPlacing, paintText

.code
caveStart:

; Replaces the call to CWnd::Create(class, name, style, const RECT& rect, CWnd* parent, UINT id,
; CCreateContext*) on the splash, with its seven arguments on the stack and `this` in ECX; cleans
; them up as Create does (ret 28). Creates the splash with CWnd::CreateEx instead, as an owned
; popup: the slot is the lowest one no visible "EuroScope Splash" window (another EuroScope's
; notification) occupies.
ARG_CLASS  equ 8
ARG_NAME   equ 12
ARG_RECT   equ 20
ARG_PARENT equ 24
; locals below the three saved registers
THIS_PTR   equ -16
HEIGHT     equ -20
FOUND      equ -24
WORK       equ -40  ; RECT
WIN        equ -56  ; RECT
LOCALS     equ 44

createNotification:
    push  ebp
    mov   ebp, esp
    push  ebx
    push  esi
    push  edi
    sub   esp, LOCALS
    mov   [ebp+THIS_PTR], ecx
    call  createBase
createBase:
    pop   ebx
    CB    equ (createBase - caveStart)

    lea   eax, [ebp+WORK]
    push  0
    push  eax
    push  0
    push  SPI_GETWORKAREA
    call  dword ptr [ebx + (IAT_SYSTEM_PARAMETERS - (CAVE_VA + CB))]

    ; The text strip's height: InitInstance measured it with the splash's font.
    mov   eax, [ebp+ARG_RECT]
    mov   ecx, [eax+RECT_BOTTOM]
    sub   ecx, [eax+RECT_TOP]
    sub   ecx, SPLASH_BITMAP_H
    mov   [ebp+HEIGHT], ecx

    xor   edi, edi  ; occupied slots
    lea   eax, [ebx + (user32 - createBase)]
    push  eax
    call  dword ptr [ebx + (IAT_GET_MODULE_HANDLEA - (CAVE_VA + CB))]
    test  eax, eax
    jz    pickSlot
    lea   ecx, [ebx + (findWindowExA - createBase)]
    push  ecx
    push  eax
    call  dword ptr [ebx + (IAT_GET_PROC_ADDRESS - (CAVE_VA + CB))]
    test  eax, eax
    jz    pickSlot
    mov   esi, eax  ; FindWindowExA
    xor   eax, eax
nextWindow:
    push  dword ptr [ebp+ARG_NAME]
    push  0
    push  eax
    push  0
    call  esi
    test  eax, eax
    jz    pickSlot
    mov   [ebp+FOUND], eax
    push  eax
    call  dword ptr [ebx + (IAT_IS_WINDOW_VISIBLE - (CAVE_VA + CB))]
    test  eax, eax
    jz    skipWindow
    lea   eax, [ebp+WIN]
    push  eax
    push  dword ptr [ebp+FOUND]
    call  dword ptr [ebx + (IAT_GET_WINDOW_RECT - (CAVE_VA + CB))]
    test  eax, eax
    jz    skipWindow
    ; slot = round((work.bottom - MARGIN - win.bottom) / pitch)
    mov   eax, [ebp+WORK+RECT_BOTTOM]
    sub   eax, MARGIN
    sub   eax, [ebp+WIN+RECT_BOTTOM]
    mov   ecx, [ebp+HEIGHT]
    add   ecx, GAP
    mov   edx, ecx
    shr   edx, 1
    add   eax, edx
    js    skipWindow
    xor   edx, edx
    div   ecx
    cmp   eax, SLOTS
    jae   skipWindow
    bts   edi, eax
skipWindow:
    mov   eax, [ebp+FOUND]
    jmp   nextWindow

pickSlot:
    not   edi
    bsf   eax, edi
    jnz   placeIt
    xor   eax, eax  ; every slot taken: the bottom one
placeIt:
    mov   ecx, [ebp+HEIGHT]
    add   ecx, GAP
    imul  eax, ecx
    mov   edx, [ebp+WORK+RECT_BOTTOM]
    sub   edx, MARGIN
    sub   edx, [ebp+HEIGHT]
    sub   edx, eax  ; y
    mov   ecx, [ebp+WORK+RECT_RIGHT]
    sub   ecx, MARGIN + NOTIFY_W  ; x

    push  0  ; lpParam
    push  0  ; hMenu
    mov   eax, [ebp+ARG_PARENT]
    test  eax, eax
    jz    haveOwner
    mov   eax, [eax+CWND_HWND]
haveOwner:
    push  eax
    push  dword ptr [ebp+HEIGHT]
    push  NOTIFY_W
    push  edx
    push  ecx
    push  NOTIFY_STYLE
    push  dword ptr [ebp+ARG_NAME]
    push  dword ptr [ebp+ARG_CLASS]
    push  NOTIFY_EXSTYLE
    mov   ecx, [ebp+THIS_PTR]
    mov   eax, [ecx]
    call  dword ptr [eax+VT_CREATE_EX]

    lea   esp, [ebp-12]
    pop   edi
    pop   esi
    pop   ebx
    pop   ebp
    ret   28

; Replaces MoveScreenToNewPosition's m_pMainWnd->ShowWindow(SW_RESTORE) (`this` in ECX, the command
; on the stack): only a window that is shown is restored, so the hidden dialog appears only once
; showAfterPlacing has moved it.
restoreIfShown:
    push  ecx
    call  restoreBase
restoreBase:
    pop   eax
    RB    equ (restoreBase - caveStart)
    push  dword ptr [ecx+CWND_HWND]
    call  dword ptr [eax + (IAT_IS_WINDOW_VISIBLE - (CAVE_VA + RB))]
    pop   ecx
    test  eax, eax
    jz    stayHidden
    JMPVA CWND_SHOWWINDOW
stayHidden:
    ret   4

; Replaces InitInstance's call to MoveScreenToNewPosition (`this` in ECX): places the main window,
; then shows it if it is still hidden (a profile that maximizes it has shown it already).
showAfterPlacing:
    CALLVA MOVE_SCREEN
    CALLVA AFX_GET_MODULE_STATE
    mov   eax, [eax+4]
    mov   ecx, [eax+APP_MAIN_WND]
    push  ecx
    call  showBase
showBase:
    pop   eax
    SB    equ (showBase - caveStart)
    push  dword ptr [ecx+CWND_HWND]
    call  dword ptr [eax + (IAT_IS_WINDOW_VISIBLE - (CAVE_VA + SB))]
    pop   ecx
    test  eax, eax
    jnz   shown
    push  SW_SHOW
    CALLVA CWND_SHOWWINDOW
shown:
    ret

; Replaces OnPaint's dc.TextOut(0, y, text, len) and the pushes of 0 and y before it; the text and
; its length are on the stack, pushed earlier. Draws the line TEXT_MARGIN in from each side of the
; client rect, centred vertically, and elides the middle of a long path, keeping the file name.
; Runs inside OnPaint's frame: EBP is its frame pointer.
OP_HDC  equ -70h  ; CPaintDC::m_hDC (the CPaintDC is at ebp-74h)
OP_RECT equ -20h  ; the client rect; the patch keeps its top at 0
paintText:
    push  ebx
    call  paintBase
paintBase:
    pop   ebx
    PB    equ (paintBase - caveStart)
    lea   eax, [ebx + (user32 - paintBase)]
    push  eax
    call  dword ptr [ebx + (IAT_GET_MODULE_HANDLEA - (CAVE_VA + PB))]
    test  eax, eax
    jz    painted
    lea   ecx, [ebx + (drawTextA - paintBase)]
    push  ecx
    push  eax
    call  dword ptr [ebx + (IAT_GET_PROC_ADDRESS - (CAVE_VA + PB))]
    test  eax, eax
    jz    painted
    add   dword ptr [ebp+OP_RECT+RECT_LEFT], TEXT_MARGIN
    sub   dword ptr [ebp+OP_RECT+RECT_RIGHT], TEXT_MARGIN
    lea   ecx, [ebp+OP_RECT]
    push  DT_FLAGS
    push  ecx
    push  dword ptr [esp+14h]  ; len
    push  dword ptr [esp+14h]  ; text
    push  dword ptr [ebp+OP_HDC]
    call  eax  ; DrawTextA
painted:
    pop   ebx
    ret   8

user32        db "USER32.dll", 0
findWindowExA db "FindWindowExA", 0
drawTextA     db "DrawTextA", 0

end
