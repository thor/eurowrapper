<#
.SYNOPSIS
  Opens one EuroScope window per airport around a main window on the ultrawide monitor.

.DESCRIPTION
  The work is done by EWLayout.psm1 (also used by EW-Toolbar.ps1). Running the script again
  synchronises instead of duplicating: windows of airports no longer listed are closed,
  missing ones are started, and every window is moved and re-framed.

  For each airport the layout:
    * Measures the airport from the sector file of -SectorProfile (Norway NC.prf):
      hard-surface [REGIONS] polygons, falling back to all regions, then to runway ends.
    * Writes a copy of the ground ASR with WINDOWAREA framing the airport, and a copy of
      the profile in which RecentFiles/Recent1 (opened at startup) and ASRFastKeys/1 point at it.
    * Starts EuroScope with that profile if it isn't running yet, and places the window. It
      then reopens the ASR through the fast key, so its area is applied at the final window
      size, and sends ".dcenter <ICAO>" (plus ".center <ICAO>" with -CenterCommand).

  The radar view keeps -ToolbarHeight px clear at the top and -MessageAreaHeight px at the
  bottom, because EuroScope draws its toolbar and message panel over the radar there.

  All airport windows share one scale (pixels per metre): the largest at which every airport
  fits beside a main window of -MainWidthFraction of the screen width. Airports are
  shelf-packed into the left and right columns. The main window is full height (less
  -TopReserve).

  Layout modes (-Mode):
    Fill     (default) The main window grows as wide as the airports allow at that scale, and
             the airport windows are stretched to tile the side columns without gaps.
             Airports stay centred; the extra space shows their surroundings.
    Compact  The main window keeps -MainWidthFraction; each window has its airport's shape,
             aligned towards the main window, and the rest of the screen stays empty.

  Framing:
    default         Tight around the airport's layout; the ASR area itself centres the view.
    -CenterCommand  Also sends ".center <ICAO>", which centres on the aerodrome reference
                    point. The frame is then symmetric around that point, so windows of
                    airports with an off-centre reference point get larger.

  With the EuroWrapper plug-in (plugin\build.ps1 builds plugin\bin\EWPlugin.dll), each airport
  window loads it, and the layout sends ".ew view <lat> <lon> <px per metre> <top> <bottom>".
  The plug-in keeps that centre and scale whenever the window is moved or resized, so the
  ASR reopen and ".dcenter" below are not needed. -NoPlugin uses them anyway.

  Why the ASR is reopened (without the plug-in): EuroScope opens the startup ASR while its window still has the
  dialog's initial size, then moves it to the profile's screen preset. The ASR's area gets
  widened to that initial shape, and EuroScope keeps the widened area. Moving an existing
  window keeps its stored area too, so a re-layout regenerates the ASR and reopens it.

  Which processes are touched: airport windows are recognised by their command line
  (EuroScope.exe "<profile folder>\EW <ICAO>.prf"); the main window by the process id and
  start time recorded in "EW state.json" when this layout started it. Other EuroScope
  processes are never moved or closed.

  Use with the resize patch (Patch-EuroScopeResize.ps1). Without it, EuroScope's toolbar
  does not follow the window width.

  Generated files (prefix "EW" for EuroWrapper):
    <profile folder>\EW <ICAO>.prf          overwritten on each run
    <ASR folder>\EW\EW <ICAO> GROUND.asr    overwritten on each run
    <profile folder>\EW airports.txt        the airport list, shared with EW-Toolbar.ps1
    <profile folder>\EW state.json          main window process, toolbar settings

.EXAMPLE
  .\Start-EuroScopeLayout.ps1 -Airports ENGM, ENBR, ENZV, ENVA

.EXAMPLE
  .\Start-EuroScopeLayout.ps1          # lay out the saved list again (EW airports.txt)

.EXAMPLE
  .\Start-EuroScopeLayout.ps1 -Stop    # close every EW window
#>
[CmdletBinding()]
param(
    # Airports to show. Without it, the list saved in "EW airports.txt" is used.
    [string[]]$Airports,
    [switch]$Stop,
    [string]$Profile = "$env:APPDATA\EuroScope\Thor ENOR GND.prf",
    # Profile whose sector file is used to measure the airports.
    [string]$SectorProfile = "$env:APPDATA\EuroScope\Norway NC.prf",
    [string]$Asr = "$env:APPDATA\EuroScope\ENOR\ASR\Norway GROUND.asr",
    # Profile for the main (middle) window; started as "EW main.prf", a copy that opens -MainAsr. Use -NoMain to skip it.
    [string]$MainProfile = $Profile,
    # ASR the main window opens (through a generated "EW main.prf").
    [string]$MainAsr = "$env:APPDATA\EuroScope\ENOR\ASR\Norway RADAR.asr",
    [switch]$NoMain,
    [switch]$CenterCommand,
    # Fill (default): the main window takes all spare width and the airport windows tile the
    # side columns. Compact: fixed main width; windows only as large as their airport.
    [ValidateSet('Fill', 'Compact')] [string]$Mode = 'Fill',
    [string]$EuroScope = 'C:\Program Files (x86)\EuroScope\EuroScope.exe',
    [ValidateRange(0.1, 0.9)] [double]$MainWidthFraction = 0.4,
    [double]$MarginMeters = 100,
    [int]$Gap = 0,
    [int]$MinWidth = 300,
    [int]$MinHeight = 200,
    [int]$ToolbarHeight = 24,      # EuroScope toolbar row; drawn over the top of the radar view
    [int]$MessageAreaHeight = 95,  # message panel (and plugin lines) drawn over the bottom of the radar view
    [int]$CommandBarHeight = 21,   # command line strip below the radar view
    [int]$TopReserve = 0,          # px kept free above the main window (the EW toolbar uses 28)
    [int]$StartupTimeoutSeconds = 120,
    # Frame airport windows without the EuroWrapper plug-in (ASR reopen through the fast key).
    [switch]$NoPlugin
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'EWLayout.psm1') -Force

$settingsArgs = @{}
foreach ($k in $PSBoundParameters.Keys) { if ($k -notin 'Airports', 'Stop', 'Verbose', 'Debug') { $settingsArgs[$k] = $PSBoundParameters[$k] } }
$settings = New-EWSettings @settingsArgs

if ($Stop) { Stop-EWLayout -Settings $settings; return }

if ($PSBoundParameters.ContainsKey('Airports')) {
    $Airports = ConvertTo-EWIcaoList $Airports
    Set-EWAirportList -Settings $settings -Airports $Airports
} else {
    $Airports = Get-EWAirportList -Settings $settings
    if (-not $Airports) { throw 'No airports given, and no saved list in "EW airports.txt". Use -Airports.' }
}
Invoke-EWLayout -Settings $settings -Airports $Airports
