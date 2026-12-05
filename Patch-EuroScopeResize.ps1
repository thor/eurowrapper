#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Makes the EuroScope v3.2.3.2 main window freely resizable, square-cornered and draggable.

.DESCRIPTION
  Background (EuroScope.exe 3.2.3.2, image base 0x400000):

  * The main window is MFC dialog resource 130, style WS_POPUP|DS_SETFONT. It has no
    sizing frame, so the only sizes come from the presets that MoveScreenToNewPosition
    (0x43C5B0) applies with MoveWindow.
  * CEuroScopeDlg::OnSize (0x449010) already lays out the child windows from GetClientRect.
  * The custom title bar and toolbars only learn the new width through 0x43FC30(width).

  The patch:
    1. Dialog 130 style: add WS_THICKFRAME (plus min/max box flags).
    2. OnSize (0x449173): calls a stub at 0x44DE70 (in int3 padding) that also calls
       0x43FC30(clientWidth), so the title bar and toolbars follow the window width.
    3. MoveScreenToNewPosition (0x43CAA7): uses the client width instead of the outer width.
    4. WindowProc hook at 0x55ED30 (in end-of-.text padding; .text VirtualSize extended):
       WM_NCCALCSIZE removes the top resize border (the visible strip); WM_NCHITTEST
       provides a top resize band where the dialog itself is hit.
    5. New code section ".esrsz" (512 bytes appended; NumberOfSections and SizeOfImage
       updated):
       - The CEuroScopeDlg vtable WindowProc slot (0x57AF10) points to a pre-hook.
         WM_NCACTIVATE gets lParam = -1, so Windows doesn't repaint the old frame
         (the strip) on focus changes. On WM_INITDIALOG it sets
         DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND. Every message then goes to hook 4.
       - CEuroScopeMouseCommand::OnLButtonDown (0x441DD3), on the toolbar-hit branch: when
         the hit item is the main toolbar's (0x5C4048) stretching spacer, item id 0x1C
         (the empty title-bar area), it starts a native window move (ReleaseCapture +
         WM_NCLBUTTONDOWN/HTCAPTION), then posts WM_LBUTTONUP back to the radar window.
    All code uses relative calls or position-independent IAT access, so it is ASLR-safe.

  Modes:
    Borderless  (default) Everything above.
    Framed      Adds a Windows title bar. The vtable is not redirected, so the WindowProc
                hooks are unused (rounded corners, standard frame).
    Restore     The original file.

  Every site is first reset to its original bytes in memory, and the result must hash to
  the original 3.2.3.2 exe. That check validates the input whatever state it is in.

.EXAMPLE
  # From an elevated PowerShell, with EuroScope closed:
  .\Patch-EuroScopeResize.ps1
  .\Patch-EuroScopeResize.ps1 -Mode Restore
#>
[CmdletBinding()]
param(
    [ValidateSet('Borderless', 'Framed', 'Restore')]
    [string]$Mode = 'Borderless',
    [string]$Path = 'C:\Program Files (x86)\EuroScope\EuroScope.exe'
)
$ErrorActionPreference = 'Stop'

$OrigSize   = 3643392
$OrigSha256 = 'E61551C65BDD37F393733533EA8CAAAB9B310CBE08C8B63D486AD18128BA6B9E'

# Section layout: pre-hook at +0x00, drag hook at +0x90, L"dwmapi.dll" at +0x140,
# "DwmSetWindowAttribute" at +0x160, zero-filled to 0x200.
$Section = ('817C240486000000750DC744240CFFFFFFFFE9191DDDFF817C2404100100000F850B1DDDFF5589E5565389CEFF7510FF750CFF7508E8F61CDDFF50E8000000005B81EB40D038008D8340D1380050FF9328F2150085C074218D8B60D138005150FF93FCF2150085C0740F6A0189E16A04516A21FF7620FFD059585B5E5DC20C00' +
            '0000000000000000000000000000000084C00F848000000053E8000000005B81EB9ED038008B8FAC0000008D8348401C0039410C755C8B41088B40108B8FB00000008D0C49833CC81C7547FF9354F41500E802F1DAFF8B48048B49206A006A0268A1000000FF7120FF933CF415008B8D54FFFFFFC1E110668B8D50FFFFFF8B46' +
            '30516A006802020000FF7020FF9308F415005BE92350CBFFE9BE4CCBFF0000000000000000000000000000000000000000000000000000000000000000000000640077006D006100700069002E0064006C006C0000000000000000000000000044776D53657457696E646F77417474726962757465').PadRight(0x400, '0')

# Framed defaults to Borderless where not given.
$Sites = @(
    @{ Name = 'Dialog 130 style';           Offset = 0x357CF4; Restore = '40000080'; Borderless = '40000780'; Framed = '4000CF80' }
    @{ Name = 'OnSize -> stub call';        Offset = 0x48573;  Restore = 'E898D40100'; Borderless = 'E8F84C0000' }
    @{ Name = 'Preset uses client width';   Offset = 0x3BEA7;  Restore = '742A'; Borderless = '7412' }
    @{ Name = 'Stub: toolbar width notify'; Offset = 0x4D270;  Restore = 'CC' * 22; Borderless = 'E89B8701008B45D885C07E0950E8AE1DFFFF83C404C3' }
    @{ Name = 'Cave: WindowProc hook';      Offset = 0x15E130; Restore = '00' * 185
       Borderless = '5589E583EC3053565789CEE8000000005B81EB40ED150031FF817D0883000000750E397D0C74098B7D108B4F04894DD0FF7510FF750CFF750889F1E8CAD2FDFF85FF7423508D45D4C7002C00000050FF7620FF931CF4150058837DDC0374538B4DD0894F04EB4B817D0884000000754283F801753D8D4DD451FF7620FF93FCF3150031C0400FBF4D128B55D883C20639D17D1FB00C0FBF4D108B55D483C21039D17D0340EB0C8B55DC83EA1039D17C02B00E5F5E5BC9C20C00' }
    @{ Name = '.text VirtualSize';          Offset = 0x218;    Restore = '21DD1500'; Borderless = 'E9DD1500' }
    @{ Name = 'vtable WindowProc';          Offset = 0x17A110; Restore = '3AC05300'; Borderless = '00D07800'; Framed = '3AC05300' }
    @{ Name = 'NumberOfSections';           Offset = 0x11E;    Restore = '0500'; Borderless = '0600' }
    @{ Name = 'SizeOfImage';                Offset = 0x168;    Restore = '00D03800'; Borderless = '00E03800' }
    @{ Name = 'Section header .esrsz';      Offset = 0x2D8;    Restore = '00' * 40
       Borderless = '2E657372737A00000002000000D03800000200000098370000000000000000000000000020000060' }
    @{ Name = 'Title-bar drag hook';        Offset = 0x411D3;  Restore = '84C00F8560030000'; Borderless = 'E9B8B23400909090' }
    @{ Name = 'Section .esrsz contents';    Offset = $OrigSize; Restore = ''; Borderless = $Section }
)

function ConvertFrom-Hex([string]$h) { [byte[]]($h -split '(..)' -ne '' | ForEach-Object { [Convert]::ToByte($_, 16) }) }
function Set-Sites([string]$Key) {
    foreach ($s in $Sites) {
        $hex = if ($s.ContainsKey($Key)) { $s[$Key] } else { $s.Borderless }
        if (-not $hex) { continue }
        $b = ConvertFrom-Hex $hex
        if ($script:bytes.Length -lt $s.Offset + $b.Length) { [Array]::Resize([ref]$script:bytes, $s.Offset + $b.Length) }
        $b.CopyTo($script:bytes, $s.Offset)
    }
}
function Get-Sha256([byte[]]$b) { [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($b)).Replace('-', '') }

if (Get-Process EuroScope -ErrorAction SilentlyContinue) { throw 'Close EuroScope first.' }

$script:bytes = [IO.File]::ReadAllBytes($Path)
$wasOriginal = (Get-Sha256 $script:bytes) -eq $OrigSha256

[Array]::Resize([ref]$script:bytes, [Math]::Min($script:bytes.Length, $OrigSize))
Set-Sites 'Restore'
if ((Get-Sha256 $script:bytes) -ne $OrigSha256) { throw 'This is not EuroScope.exe 3.2.3.2 (original or patched by this script); refusing to patch.' }

$backup = "$Path.orig"
if ($wasOriginal -and -not (Test-Path $backup)) { Copy-Item $Path $backup; "Backup written: $backup" }

Set-Sites $Mode
[IO.File]::WriteAllBytes($Path, $script:bytes)
"EuroScope.exe is now in '$Mode' state."
