<#
.SYNOPSIS
  Prints the layout for a set of airports without starting or moving anything.

.EXAMPLE
  .\tools\Show-EWPlan.ps1 ENGM ENBR ENZV -Mode Compact
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(ValueFromRemainingArguments)] [string[]]$Airports,
    [ValidateSet('Fill', 'Compact')] [string]$Mode = 'Fill',
    [int]$TopReserve = 28
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path (Split-Path $PSScriptRoot) 'EWLayout.psm1') -Force

$plan = Get-EWPlan -Settings (New-EWSettings -Mode $Mode -TopReserve $TopReserve) -Airports $Airports
"$Mode layout, {0:N3} px/m ({1:N1} m per px)" -f $plan.Scale, $(if ($plan.Scale) { 1 / $plan.Scale } else { 0 })
"  main  {0,4} x {1,4} px at ({2},{3})" -f $plan.Main.W, $plan.Main.H, $plan.Main.X, $plan.Main.Y
foreach ($a in $plan.Airports) {
    "  {0}  {1,4} x {2,4} px at ({3},{4})  frame {5:N0} x {6:N0} m from {7}" -f $a.Icao, $a.Place.W, $a.Place.H,
        $a.Place.X, $a.Place.Y, $a.Frame.WidthM, $a.Frame.HeightM, $a.Source
}
