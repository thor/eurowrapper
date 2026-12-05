<#
.SYNOPSIS
  Offline checks of the layout engine: no EuroScope window is started, and nothing under
  %APPDATA% is written. Exits 1 on failure. Runs in Windows PowerShell 5.1 and pwsh 7.

.DESCRIPTION
  * Every script parses.
  * Fill and Compact plans: same scale; Fill covers the work area without overlaps.
  * Profile and ASR generation, including the plug-in lines, in a sandbox copy of the
    profile folder (only when the user's profile and ASR exist).
#>
[CmdletBinding()]
param(
    [string[][]]$AirportSets = @(@('ENGM'), @('ENGM', 'ENBR'), @('ENGM', 'ENBR', 'ENZV', 'ENVA'),
                                 @('ENGM', 'ENBR', 'ENZV', 'ENVA', 'ENTC', 'ENBO'))
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$script:failures = 0
function Assert-That([bool]$Condition, [string]$What) {
    if ($Condition) { return }
    $script:failures++
    Write-Host "FAIL: $What" -ForegroundColor Red
}

"PowerShell $($PSVersionTable.PSVersion)"

foreach ($f in Get-ChildItem $repo -Recurse -Include *.ps1, *.psm1 | Where-Object FullName -notmatch '\\\.claude\\') {
    $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$errors)
    Assert-That (-not $errors) "$($f.Name) parses: $($errors | ForEach-Object Message)"
}

Import-Module (Join-Path $repo 'EWLayout.psm1') -Force

foreach ($set in $AirportSets) {
    $compact = Get-EWPlan -Settings (New-EWSettings -TopReserve 28 -Mode Compact) -Airports $set
    $fill = Get-EWPlan -Settings (New-EWSettings -TopReserve 28 -Mode Fill) -Airports $set
    $wa = $fill.Screen.WorkArea
    $rects = @($fill.Airports | ForEach-Object Place) + [pscustomobject]@{ X = $fill.Main.X; Y = $wa.Y; W = $fill.Main.W; H = $wa.Height }
    $area = 0L
    foreach ($r in $rects) { $area += [long]$r.W * $r.H }
    $overlaps = 0
    for ($i = 0; $i -lt $rects.Count; $i++) {
        for ($j = $i + 1; $j -lt $rects.Count; $j++) {
            $a = $rects[$i]; $b = $rects[$j]
            if ($a.X -lt $b.X + $b.W -and $b.X -lt $a.X + $a.W -and $a.Y -lt $b.Y + $b.H -and $b.Y -lt $a.Y + $a.H) { $overlaps++ }
        }
    }
    $name = $set -join ' '
    Assert-That ([Math]::Abs($compact.Scale - $fill.Scale) -lt 1e-9) "$name : Fill keeps Compact's scale"
    Assert-That ($overlaps -eq 0) "$name : Fill windows don't overlap"
    Assert-That ($area -eq [long]$wa.Width * $wa.Height) "$name : Fill covers the work area"
    Assert-That ($fill.Main.W -ge $compact.Main.W) "$name : Fill main window is at least as wide"
    "  {0,-32} {1:N3} px/m  main {2} -> {3} px" -f $name, $fill.Scale, $compact.Main.W, $fill.Main.W
}

$locked = Join-Path ([IO.Path]::GetTempPath()) "EW-test-locked-$PID.bin"
[IO.File]::WriteAllBytes($locked, [byte[]](1..64))
$holder = [IO.File]::Open($locked, 'Open', 'ReadWrite', 'ReadWrite')   # like EuroScope holding its loaded plug-in
try {
    $hash = & (Get-Module EWLayout) { param($p) Get-EWFileHash $p } $locked
    Assert-That ($hash -match '^[0-9A-F-]{95}$') 'hashes a file another process holds open for writing'
} catch {
    Assert-That $false "hashes a file another process holds open for writing: $($_.Exception.Message)"
} finally {
    $holder.Dispose(); Remove-Item -LiteralPath $locked -ErrorAction SilentlyContinue
}

$defaults = New-EWSettings
if ((Test-Path -LiteralPath $defaults.Profile) -and (Test-Path -LiteralPath $defaults.Asr)) {
    $sandbox = Join-Path ([IO.Path]::GetTempPath()) "EW-test-$PID"
    try {
        $asrRel = $defaults.Asr.Substring($defaults.DataFolder.Length)
        $mainAsrRel = $defaults.MainAsr.Substring($defaults.DataFolder.Length)
        New-Item -ItemType Directory -Force (Split-Path (Join-Path $sandbox $asrRel)) | Out-Null
        Copy-Item -LiteralPath $defaults.Profile -Destination $sandbox
        Copy-Item -LiteralPath $defaults.Asr -Destination (Join-Path $sandbox $asrRel)
        foreach ($line in [IO.File]::ReadAllLines($defaults.Profile, [Text.Encoding]::GetEncoding(28591))) {
            if ($line -notmatch "^Settings`tSettingsfile\w*`t(.+)$") { continue }
            $target = Join-Path $sandbox $Matches[1].TrimStart('\')
            New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
            Copy-Item -LiteralPath (Join-Path $defaults.DataFolder $Matches[1].TrimStart('\')) -Destination $target -Force
        }
        $s = New-EWSettings -Profile (Join-Path $sandbox (Split-Path $defaults.Profile -Leaf)) -Asr (Join-Path $sandbox $asrRel) `
                            -MainAsr (Join-Path $sandbox $mainAsrRel) -SectorProfile $defaults.SectorProfile

        $mainPrf = [IO.File]::ReadAllLines((Write-EWMainProfile $s), [Text.Encoding]::GetEncoding(28591))
        Assert-That (@($mainPrf -match "^RecentFiles`tRecent1`t").Count -eq 1 -and
                     @($mainPrf -match ("^RecentFiles`tRecent1`t" + [regex]::Escape($mainAsrRel) + '$')).Count -eq 1) 'EW main.prf opens MainAsr'
        $plan = Get-EWPlan -Settings $s -Airports ENGM
        Write-EWFiles -Settings $s -Plan $plan
        $prf = [IO.File]::ReadAllLines((Join-Path $sandbox 'EW ENGM.prf'), [Text.Encoding]::GetEncoding(28591))
        Assert-That (@($prf -match "^RecentFiles`tRecent1`t.*EW ENGM GROUND\.asr$").Count -eq 1) 'profile opens the EW ASR'
        $read = { param($rel) [IO.File]::ReadAllLines((Join-Path $sandbox $rel.TrimStart('\')), [Text.Encoding]::GetEncoding(28591)) }
        $setting = { param($key) (@($prf -match "^Settings`t$key`t") -split "`t")[2] }
        Assert-That (@($prf -match "^Settings`tSettingsfileDEP`t").Count -eq 1) 'one DEP settings line'
        $lists = & $read (& $setting 'SettingsfileDEP')
        Assert-That ((& $setting 'SettingsfileDEP') -match '\\EW\\EW airport ') 'lists file is the EW airport copy'
        Assert-That (@($lists -match '^m_Visible:1$').Count -eq 0) 'airport windows: no EuroScope lists visible'
        $plugins = & $read (& $setting 'SettingsfilePLUGINS')
        Assert-That (@($plugins -match ':ACList/.+/m_Visible:1$').Count -eq 0) 'airport windows: no plug-in lists visible'
        $screen = & $read (& $setting 'SettingsfileSCREEN')
        Assert-That (@($screen -match '^m_METARList:1$').Count -eq 1 -and @($screen -match '^m_ShowControllers:0$').Count -eq 1) 'airport windows: METAR list only'
        $userLists = [IO.File]::ReadAllLines((Join-Path $sandbox ((& $setting 'SettingsfileDEP') -replace '\\EW\\EW airport ', '\')).TrimStart('\'), [Text.Encoding]::GetEncoding(28591))
        Assert-That ($null -ne $userLists) 'user lists file untouched'

        if ($s.UsePlugin) {
            Assert-That (@($prf -match "^Plugins`tPlugin\d+`t\\EW\\EWPlugin\.dll$").Count -eq 1) 'profile loads the plug-in'
            Assert-That (Test-Path (Join-Path $sandbox 'EW\EWPlugin.dll')) 'plug-in installed'
            $asr = & $read ((@($prf -match "^RecentFiles`tRecent1`t") -split "`t")[2])
            Assert-That (@($asr -match '^PLUGIN:EuroWrapper:Dcenter:ENGM$').Count -eq 1) 'ASR carries the projection centre'
            Assert-That (@($asr -match '^PLUGIN:EuroWrapper:View:[\d.]+ [\d.]+ [\d.]+ 0 \d+$').Count -eq 1) 'ASR carries the view'
            '  profile and plug-in files: checked'
        } else {
            '  profile files: checked (plug-in not built; run "mise run build" to include it)'
        }
    } finally {
        Remove-Item -LiteralPath $sandbox -Recurse -Force -ErrorAction SilentlyContinue
    }
} else {
    '  profile files: skipped (no EuroScope profile on this machine)'
}

if ($script:failures) { Write-Host "$script:failures check(s) failed." -ForegroundColor Red; exit 1 }
'All layout checks passed.'
