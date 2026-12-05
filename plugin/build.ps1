<#
.SYNOPSIS
  Builds EWPlugin.dll (32-bit, like EuroScope) and/or builds and runs the unit tests.

.DESCRIPTION
  Needs the Visual Studio C++ build tools (found with vswhere) and the plug-in SDK that ships
  with EuroScope (EuroScopePlugIn.h and EuroScopePlugInDll.lib in its program folder).
  Output: bin\EWPlugin.dll, bin\EWPluginTests.exe. The two targets use separate object folders,
  so they can be built at the same time.
#>
[CmdletBinding()]
param(
    [string]$EuroScopeDir = 'C:\Program Files (x86)\EuroScope',
    [ValidateSet('All', 'Plugin', 'Tests')] [string]$Target = 'All'
)
$ErrorActionPreference = 'Stop'

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ build tools not found.' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars32.bat'
foreach ($f in 'EuroScopePlugIn.h', 'EuroScopePlugInDll.lib') {
    if (-not (Test-Path (Join-Path $EuroScopeDir $f))) { throw "$f not found in $EuroScopeDir." }
}

$root = $PSScriptRoot
$bin = Join-Path $root 'bin'
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force $bin, "$obj\plugin", "$obj\tests" | Out-Null

$flags = '/nologo /std:c++latest /W4 /WX /permissive- /EHsc /utf-8 /Zc:__cplusplus /MT /O2 /DNDEBUG ' +
         "/external:anglebrackets /external:W0 /external:I `"$EuroScopeDir`""
$sources = (Get-ChildItem "$root\src\*.cpp" | ForEach-Object { "`"$($_.FullName)`"" }) -join ' '
$coreSources = "`"$root\src\Geo.cpp`" `"$root\src\Command.cpp`" `"$root\src\Channel.cpp`""

function Invoke-Msvc([string]$arguments) {
    cmd /c "set `"PATH=%PATH%;$(Split-Path $vswhere)`" && call `"$vcvars`" >nul && $arguments"
    if ($LASTEXITCODE) { throw "Build failed ($LASTEXITCODE)." }
}

if ($Target -in 'All', 'Plugin') {
    Invoke-Msvc "cl $flags /LD $sources /Fo`"$obj\plugin\\`" /Fe`"$bin\EWPlugin.dll`" /link /DLL /IMPLIB:`"$obj\plugin\EWPlugin.lib`" `"$EuroScopeDir\EuroScopePlugInDll.lib`""
    "Built $bin\EWPlugin.dll"
}
if ($Target -in 'All', 'Tests') {
    Invoke-Msvc "cl $flags `"$root\tests\Tests.cpp`" $coreSources /Fo`"$obj\tests\\`" /Fe`"$bin\EWPluginTests.exe`""
    & "$bin\EWPluginTests.exe"
    if ($LASTEXITCODE) { throw 'Unit tests failed.' }
}
