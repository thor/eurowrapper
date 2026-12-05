<#
.SYNOPSIS
  EuroWrapper (EW) toolbar: a small always-on-top strip for the EuroScope airport layout.

.DESCRIPTION
  Shows the selected airports as chips. Type an ICAO and press Enter (or +) to add one; click
  x on a chip to remove it. Changes are queued: Apply closes windows of removed airports,
  starts new ones, and moves and re-frames every window (the common scale changes with the
  set). Chip colours: white = window running, amber = starts on Apply, red struck-through =
  closes on Apply (click + to keep it).

  The toolbar stays on top, centred over the top of the main window, collapsed to its "EW"
  button: click "EW" to expand or collapse it, drag it to move the toolbar;
  the x at the right closes every EW window and the toolbar. Right-click "EW" for the menu
  (main window on/off, .center framing, Fill/Compact layout,
  close all windows, dock, exit). In Fill layout (the default) the toolbar follows the main
  window, which moves and resizes with the set of airports. Exiting the toolbar leaves the EuroScope windows running.

  The layout runs in the background (EWLayout.psm1, the same engine as
  Start-EuroScopeLayout.ps1), so the toolbar stays responsive while EuroScope starts.

  Nothing runs as administrator: EWLayout.psm1 starts EuroScope with the RunAsInvoker
  compatibility layer, so it runs at the toolbar's normal integrity level and the toolbar
  can move it and type into it.

  Files (in the EuroScope profile folder): "EW airports.txt" (the list) and
  "EW state.json" (main window process, toolbar position and options).

.EXAMPLE
  .\EW-Toolbar.ps1
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

$modulePath = Join-Path $PSScriptRoot 'EWLayout.psm1'
Import-Module $modulePath -Force
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

# ---- State ----
$base = New-EWSettings
$state = Get-EWState $base
$script:startMain = if ($null -ne $state.StartMain) { [bool]$state.StartMain } else { $true }
$script:centerCommand = [bool]$state.CenterCommand
$script:fill = $state.LayoutMode -ne 'Compact'
$script:docked = -not ($null -ne $state.ToolbarX -and $null -ne $state.ToolbarY)
$script:expanded = [bool]$state.Expanded

function Get-Settings {
    New-EWSettings -NoMain:(-not $script:startMain) -CenterCommand:$script:centerCommand -Mode $(if ($script:fill) { 'Fill' } else { 'Compact' })
}

$known = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($i in (Get-EWSectorAirports $base)) { [void]$known.Add($i) }

$script:running = @{}       # name -> process id of running EW windows ('main' included)
function Update-Running {
    $r = @{}
    foreach ($i in @(Get-EWInstance (Get-Settings))) { $r[$i.Name] = $i.ProcessId }
    $script:running = $r
}
Update-Running

$script:wanted = New-Object 'Collections.Generic.List[string]'
$saved = Get-EWAirportList $base
if ($null -eq $saved) { $saved = @($script:running.Keys | Where-Object { $_ -ne 'main' } | Sort-Object) }
foreach ($a in $saved) { $script:wanted.Add($a) }

# ---- Background worker: one runspace with the module loaded ----
$iss = [Management.Automation.Runspaces.InitialSessionState]::CreateDefault()
try { $iss.ExecutionPolicy = 'Bypass' } catch { }
$iss.ImportPSModule([string[]]@($modulePath))
$rs = [runspacefactory]::CreateRunspace($iss)
$rs.Open()
$script:ps = $null; $script:async = $null; $script:out = $null; $script:outIdx = 0; $script:log = @()
$script:exitWhenDone = $false

function Start-Work([scriptblock]$Work, [object[]]$Arguments) {
    if ($script:async) { return }
    $script:ps = [powershell]::Create()
    $script:ps.Runspace = $rs
    [void]$script:ps.AddScript($Work)
    foreach ($a in $Arguments) { [void]$script:ps.AddArgument($a) }
    $inp = New-Object 'Management.Automation.PSDataCollection[psobject]'; $inp.Complete()
    $script:out = New-Object 'Management.Automation.PSDataCollection[psobject]'
    $script:outIdx = 0; $script:log = @()
    $script:async = $script:ps.BeginInvoke($inp, $script:out)
    Update-View
}

function Receive-Work {
    while ($script:outIdx -lt $script:out.Count) {
        $line = [string]$script:out[$script:outIdx]; $script:outIdx++
        $script:log += $line
        Set-Status $line
    }
    if (-not $script:async.IsCompleted) { return }
    $failed = $null
    try { [void]$script:ps.EndInvoke($script:async) } catch { $failed = $_.Exception.InnerException; if (-not $failed) { $failed = $_.Exception } }
    if (-not $failed -and $script:ps.Streams.Error.Count) { $failed = $script:ps.Streams.Error[0].Exception }
    $script:ps.Dispose(); $script:ps = $null; $script:async = $null
    if ($failed) { $script:log += "ERROR: $($failed.Message)"; Set-Status $failed.Message -Problem }
    if ($script:exitWhenDone) {
        $script:exitWhenDone = $false
        if (-not $failed) { $form.Close(); return }
    }
    Update-Running
    Update-View
    if ($script:docked) { Move-ToDock }   # the main window may have moved
}

# ---- UI ----
$bg      = [Drawing.Color]::FromArgb(30, 32, 36)
$chipBg  = [Drawing.Color]::FromArgb(52, 58, 68)
$fg      = [Drawing.Color]::FromArgb(230, 230, 230)
$dim     = [Drawing.Color]::FromArgb(150, 150, 150)
$amber   = [Drawing.Color]::FromArgb(255, 190, 60)
$red     = [Drawing.Color]::FromArgb(240, 100, 90)
$accent  = [Drawing.Color]::FromArgb(0, 120, 215)
function New-Pad($l, $t, $r, $b) { New-Object Windows.Forms.Padding -ArgumentList $l, $t, $r, $b }

$form = New-Object Windows.Forms.Form
$form.Text = 'EW toolbar'
$form.FormBorderStyle = 'None'
$form.TopMost = $true
$form.ShowInTaskbar = $true
$form.StartPosition = 'Manual'
$form.BackColor = $bg
$form.ForeColor = $fg
$form.Font = New-Object Drawing.Font('Segoe UI', 9)
$form.AutoSize = $true
$form.AutoSizeMode = 'GrowAndShrink'
$tips = New-Object Windows.Forms.ToolTip

$bar = New-Object Windows.Forms.FlowLayoutPanel
$bar.AutoSize = $true; $bar.AutoSizeMode = 'GrowAndShrink'; $bar.WrapContents = $false
$bar.Margin = New-Pad 0 0 0 0; $bar.Padding = New-Pad 2 0 2 0
# Every control is 22 px high with 3 px above and below, so the strip is 28 px.
$form.Controls.Add($bar)

$grip = New-Object Windows.Forms.Label
$grip.Text = 'EW'; $grip.AutoSize = $false; $grip.Size = New-Object Drawing.Size 28, 22; $grip.TextAlign = 'MiddleCenter'; $grip.Cursor = 'Hand'
$grip.Font = New-Object Drawing.Font('Segoe UI', 9, [Drawing.FontStyle]::Bold)
$grip.ForeColor = $accent; $grip.Margin = New-Pad 2 3 4 3
$tips.SetToolTip($grip, 'EuroWrapper. Click to show or hide the toolbar, drag to move it, right-click for the menu.')
$bar.Controls.Add($grip)

$chips = New-Object Windows.Forms.FlowLayoutPanel
$chips.AutoSize = $true; $chips.AutoSizeMode = 'GrowAndShrink'; $chips.WrapContents = $false
$chips.Margin = New-Pad 0 0 0 0
$bar.Controls.Add($chips)

$icaoBox = New-Object Windows.Forms.TextBox
$icaoBox.Width = 52; $icaoBox.MaxLength = 4; $icaoBox.CharacterCasing = 'Upper'
$icaoBox.BorderStyle = 'FixedSingle'; $icaoBox.BackColor = [Drawing.Color]::FromArgb(20, 22, 25); $icaoBox.ForeColor = $fg
$icaoBox.AutoSize = $false; $icaoBox.Height = 22; $icaoBox.Margin = New-Pad 6 3 0 3
$tips.SetToolTip($icaoBox, 'ICAO to add; press Enter')
$bar.Controls.Add($icaoBox)

function New-FlatButton([string]$text, [int]$width) {
    $b = New-Object Windows.Forms.Button
    $b.Text = $text; $b.Width = $width; $b.Height = 22; $b.FlatStyle = 'Flat'
    $b.FlatAppearance.BorderColor = $chipBg; $b.BackColor = $chipBg; $b.ForeColor = $fg
    $b.Margin = New-Pad 3 3 0 3; $b.Padding = New-Pad 0 0 0 0; $b.TabStop = $false
    $b
}
$addBtn = New-FlatButton '+' 24
$tips.SetToolTip($addBtn, 'Add airport')
$bar.Controls.Add($addBtn)

$applyBtn = New-FlatButton 'Apply' 76
$bar.Controls.Add($applyBtn)

$status = New-Object Windows.Forms.Label
$status.AutoSize = $false; $status.AutoEllipsis = $true; $status.Width = 300; $status.Height = 22
$status.TextAlign = 'MiddleLeft'; $status.ForeColor = $dim; $status.Margin = New-Pad 6 3 4 3
$bar.Controls.Add($status)

$quitBtn = New-FlatButton ([string][char]0x00D7) 24
$quitBtn.Margin = New-Pad 0 3 3 3
$quitBtn.FlatAppearance.MouseOverBackColor = [Drawing.Color]::FromArgb(196, 43, 28)
$tips.SetToolTip($quitBtn, 'Close all EW windows and the toolbar')
$bar.Controls.Add($quitBtn)

function Set-Status([string]$text, [switch]$Problem) {
    $status.Text = $text
    $status.ForeColor = if ($Problem) { $red } else { $dim }
    $full = if ($script:log.Count) { ($script:log | Select-Object -Last 25) -join "`n" } else { $text }
    $tips.SetToolTip($status, $full)
}

function Get-Pending {
    $adds = @($script:wanted | Where-Object { -not $script:running.ContainsKey($_) })
    $removes = @($script:running.Keys | Where-Object { $_ -ne 'main' -and -not $script:wanted.Contains($_) } | Sort-Object)
    $main = if ($script:startMain) { -not $script:running.ContainsKey('main') } else { $script:running.ContainsKey('main') }
    [pscustomobject]@{ Adds = $adds; Removes = $removes; Main = $main; Any = ($adds.Count -or $removes.Count -or $main) }
}

function Set-ChipLabelSize($label) {
    $label.AutoSize = $false; $label.TextAlign = 'MiddleCenter'
    $label.Size = New-Object Drawing.Size ([Windows.Forms.TextRenderer]::MeasureText($label.Text, $form.Font).Width), 22
}

function New-Chip([string]$icao, [string]$kind) {
    $p = New-Object Windows.Forms.FlowLayoutPanel
    $p.AutoSize = $true; $p.AutoSizeMode = 'GrowAndShrink'; $p.WrapContents = $false
    $p.BackColor = $chipBg; $p.Margin = New-Pad 2 3 2 3; $p.Padding = New-Pad 0 0 0 0
    $l = New-Object Windows.Forms.Label
    $l.Text = $icao; $l.Margin = New-Pad 5 0 0 0
    $x = New-Object Windows.Forms.Label
    $x.Margin = New-Pad 2 0 4 0; $x.Cursor = 'Hand'; $x.Tag = $icao; $x.ForeColor = $dim
    switch ($kind) {
        'running' { $l.ForeColor = $fg;    $x.Text = [string][char]0x00D7; $tips.SetToolTip($l, "$icao is running") }
        'new'     { $l.ForeColor = $amber; $x.Text = [string][char]0x00D7; $tips.SetToolTip($l, "$icao starts on Apply") }
        'closing' {
            $l.ForeColor = $red; $l.Font = New-Object Drawing.Font($form.Font, [Drawing.FontStyle]::Strikeout)
            $x.Text = '+'; $tips.SetToolTip($l, "$icao closes on Apply")
        }
    }
    Set-ChipLabelSize $l; Set-ChipLabelSize $x
    if ($kind -eq 'closing') {
        $tips.SetToolTip($x, "Keep $icao")
        $x.Add_Click({ param($s, $e) Add-Airport $s.Tag })
    } else {
        $tips.SetToolTip($x, "Remove $icao")
        $x.Add_Click({ param($s, $e) Remove-Airport $s.Tag })
    }
    $p.Controls.Add($l); $p.Controls.Add($x)
    $p
}

function Update-View {
    $chips.SuspendLayout()
    $old = @($chips.Controls); $chips.Controls.Clear(); foreach ($c in $old) { $c.Dispose() }
    foreach ($a in $script:wanted) {
        $chips.Controls.Add((New-Chip $a $(if ($script:running.ContainsKey($a)) { 'running' } else { 'new' })))
    }
    $pending = Get-Pending
    foreach ($a in $pending.Removes) { $chips.Controls.Add((New-Chip $a 'closing')) }
    $chips.ResumeLayout()

    $busy = [bool]$script:async
    $applyBtn.Enabled = -not $busy
    if ($busy) {
        $applyBtn.Text = 'Busy'; $applyBtn.BackColor = $chipBg
    } elseif ($pending.Any) {
        $applyBtn.Text = 'Apply'; $applyBtn.BackColor = $accent; $applyBtn.FlatAppearance.BorderColor = $accent
    } else {
        $applyBtn.Text = 'Re-layout'; $applyBtn.BackColor = $chipBg; $applyBtn.FlatAppearance.BorderColor = $chipBg
    }
    $parts = @()
    if ($pending.Adds.Count) { $parts += "start $($pending.Adds -join ' ')" }
    if ($pending.Removes.Count) { $parts += "close $($pending.Removes -join ' ')" }
    if ($pending.Main) { $parts += $(if ($script:startMain) { 'start main' } else { 'close main' }) }
    $tips.SetToolTip($applyBtn, $(if ($parts) { 'Apply: ' + ($parts -join '; ') } else { 'Move and re-frame all windows' }))
    $menuMain.Checked = $script:startMain
    $menuCenter.Checked = $script:centerCommand
    $menuFill.Checked = $script:fill
    $menuCloseAll.Enabled = -not $busy
}

function Save-List { Set-EWAirportList -Settings $base -Airports $script:wanted }

function Add-Airport([string]$icao) {
    $icao = $icao.Trim().ToUpperInvariant()
    if (-not $icao) { return }
    if (-not $known.Contains($icao)) { Set-Status "$icao is not in the sector file." -Problem; return }
    if ($script:wanted.Contains($icao)) { Set-Status "$icao is already in the list."; return }
    $script:wanted.Add($icao); Save-List; Update-View
    Set-Status "Added $icao. Press Apply."
}

function Remove-Airport([string]$icao) {
    [void]$script:wanted.Remove($icao); Save-List; Update-View
    Set-Status "Removed $icao. Press Apply."
}

function Invoke-Apply {
    if ($script:async) { return }
    Start-Work { param($s, $a) $ErrorActionPreference = 'Stop'; Invoke-EWLayout -Settings $s -Airports $a } @((Get-Settings), [string[]]$script:wanted.ToArray())
}

function Close-AllAndExit {
    if ($script:async) { Set-Status 'Busy; try again when the layout is done.' -Problem; return }
    $question = 'Close every EW EuroScope window (airports and main) and the toolbar?'
    if ([Windows.Forms.MessageBox]::Show($form, $question, 'EW toolbar', 'OKCancel', 'Question') -ne 'OK') { return }
    $script:exitWhenDone = $true
    Start-Work { param($s) $ErrorActionPreference = 'Stop'; Stop-EWLayout -Settings $s } @(, (Get-Settings))
}

function Set-Expanded([bool]$on) {
    $script:expanded = $on
    foreach ($c in $bar.Controls) { if ($c -ne $grip) { $c.Visible = $on } }
    $grip.BackColor = if ($on) { $bg } else { $chipBg }
    Set-EWState $base @{ Expanded = $on }
    if ($on) { $icaoBox.Focus() | Out-Null }
}

function Move-ToDock {
    # Above the main window as last laid out (Fill moves it), else where it would go.
    $st = Get-EWState $base
    $strip = if ($null -ne $st.StripW) { [pscustomobject]@{ X = $st.StripX; Y = $st.StripY; W = $st.StripW } } else { (Get-EWScreenLayout (Get-Settings)).Strip }
    $form.Location = New-Object Drawing.Point ([int]($strip.X + ($strip.W - $form.Width) / 2)), $strip.Y
}

# Menu
$menu = New-Object Windows.Forms.ContextMenuStrip
$menuApply = $menu.Items.Add('Apply layout')
$menuCloseAll = $menu.Items.Add('Close all EW windows')
[void]$menu.Items.Add('-')
$menuMain = New-Object Windows.Forms.ToolStripMenuItem 'Main window'
$menuCenter = New-Object Windows.Forms.ToolStripMenuItem 'Centre on reference point (.center)'
$menuFill = New-Object Windows.Forms.ToolStripMenuItem 'Fill screen (main window takes spare width)'
[void]$menu.Items.Add($menuMain); [void]$menu.Items.Add($menuCenter); [void]$menu.Items.Add($menuFill)
[void]$menu.Items.Add('-')
$menuDock = $menu.Items.Add('Dock above main window')
$menuExit = $menu.Items.Add('Exit toolbar (windows stay open)')
$menuQuit = $menu.Items.Add('Close all EW windows and exit')
$grip.ContextMenuStrip = $menu

$menuApply.Add_Click({ Invoke-Apply })
$menuCloseAll.Add_Click({
    if ([Windows.Forms.MessageBox]::Show($form, 'Close every EW EuroScope window (airports and main)?', 'EW toolbar', 'OKCancel', 'Question') -ne 'OK') { return }
    Start-Work { param($s) $ErrorActionPreference = 'Stop'; Stop-EWLayout -Settings $s } @(, (Get-Settings))
})
$menuMain.Add_Click({
    $script:startMain = -not $script:startMain
    Set-EWState $base @{ StartMain = $script:startMain }
    Update-View; Set-Status "Main window $(if ($script:startMain) { 'on' } else { 'off' }). Press Apply."
})
$menuCenter.Add_Click({
    $script:centerCommand = -not $script:centerCommand
    Set-EWState $base @{ CenterCommand = $script:centerCommand }
    Update-View; Set-Status "Framing $(if ($script:centerCommand) { 'on reference point' } else { 'tight' }). Press Apply."
})
$menuFill.Add_Click({
    $script:fill = -not $script:fill
    Set-EWState $base @{ LayoutMode = $(if ($script:fill) { 'Fill' } else { 'Compact' }) }
    Update-View; Set-Status "Layout $(if ($script:fill) { 'fills the screen' } else { 'compact' }). Press Apply."
})
$menuDock.Add_Click({
    $script:docked = $true
    Set-EWState $base @{ ToolbarX = $null; ToolbarY = $null }
    Move-ToDock
})
$menuExit.Add_Click({ $form.Close() })
$menuQuit.Add_Click({ Close-AllAndExit })
$quitBtn.Add_Click({ Close-AllAndExit })

# Events
# "EW" is a button: a click expands or collapses the toolbar, a drag moves it.
$script:pressedAt = $null
$grip.Add_MouseDown({ param($s, $e) if ($e.Button -eq 'Left') { $script:pressedAt = [Windows.Forms.Cursor]::Position } })
$grip.Add_MouseMove({
    param($s, $e)
    if (-not $script:pressedAt -or $e.Button -ne 'Left') { return }
    $moved = [Windows.Forms.Cursor]::Position
    $limit = [Windows.Forms.SystemInformation]::DragSize
    if ([Math]::Abs($moved.X - $script:pressedAt.X) -lt $limit.Width -and [Math]::Abs($moved.Y - $script:pressedAt.Y) -lt $limit.Height) { return }
    $script:pressedAt = $null
    $before = $form.Location
    [EwLayout]::BeginDrag($form.Handle)
    if ($form.Location -ne $before) {
        $script:docked = $false
        Set-EWState $base @{ ToolbarX = $form.Left; ToolbarY = $form.Top }
    }
})
$grip.Add_MouseUp({
    param($s, $e)
    if ($e.Button -ne 'Left' -or -not $script:pressedAt) { return }
    $script:pressedAt = $null
    Set-Expanded (-not $script:expanded)
})
$icaoBox.Add_KeyDown({
    param($s, $e)
    if ($e.KeyCode -eq 'Return') { $e.SuppressKeyPress = $true; Add-Airport $icaoBox.Text; if ($script:wanted.Contains($icaoBox.Text.Trim())) { $icaoBox.Clear() } }
    elseif ($e.KeyCode -eq 'Escape') { $e.SuppressKeyPress = $true; $icaoBox.Clear() }
})
$addBtn.Add_Click({ Add-Airport $icaoBox.Text; if ($script:wanted.Contains($icaoBox.Text.Trim())) { $icaoBox.Clear() }; $icaoBox.Focus() })
$applyBtn.Add_Click({ Invoke-Apply })
$form.Add_SizeChanged({ if ($script:docked) { Move-ToDock } })
$form.Add_FormClosing({
    param($s, $e)
    if ($script:async -and [Windows.Forms.MessageBox]::Show($form, 'A layout is still running. Exit anyway?', 'EW toolbar', 'OKCancel', 'Warning') -ne 'OK') { $e.Cancel = $true }
})

$timer = New-Object Windows.Forms.Timer
$timer.Interval = 250
$script:tick = 0
$timer.Add_Tick({
    try {
        if ($script:async) { Receive-Work; return }
        $script:tick++
        if ($script:tick % 12 -eq 0) {   # every 3 s: notice windows closed or started elsewhere
            $before = ($script:running.Keys | Sort-Object) -join ','
            Update-Running
            if ((($script:running.Keys | Sort-Object) -join ',') -ne $before) { Update-View }
        }
    } catch { Set-Status $_.Exception.Message -Problem }
})

# Start
Update-View
$form.PerformLayout()
Set-Expanded $script:expanded
if ($script:docked) { Move-ToDock } else {
    $pt = New-Object Drawing.Point ([int]$state.ToolbarX), ([int]$state.ToolbarY)
    if (-not ([Windows.Forms.Screen]::AllScreens | Where-Object { $_.WorkingArea.Contains($pt) })) { $script:docked = $true; Move-ToDock } else { $form.Location = $pt }
}
$n = @($script:running.Keys | Where-Object { $_ -ne 'main' }).Count
Set-Status $(if ($n) { "$n EW airport window(s) running." }
             elseif ($script:wanted.Count) { 'No EW windows running. Press Apply to open them.' }
             else { 'No EW windows running. Add airports, then Apply.' })
$timer.Start()
try {
    [Windows.Forms.Application]::Run($form)
} finally {
    $timer.Stop()
    if ($script:ps) { $script:ps.Stop(); $script:ps.Dispose() }
    $rs.Dispose()
}
