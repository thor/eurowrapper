#Requires -Version 7
<#
Builds EWPlugin.dll (32-bit, like EuroScope) and/or builds and runs the unit tests.
  build.ps1 [All|Plugin|Tests]
Needs the Visual Studio C++ build tools (found with vswhere) and the plug-in SDK that ships with
EuroScope (EuroScopePlugIn.h and EuroScopePlugInDll.lib in its program folder; EUROSCOPE_DIR
overrides the folder). Output: bin\EWPlugin.dll, bin\EWPluginTests.exe. The two targets use
separate object folders, so they can be built at the same time.
#>
param([ValidateSet('All', 'Plugin', 'Tests')] [string] $Target = 'All')

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$sdk = $env:EUROSCOPE_DIR ?? 'C:\Program Files (x86)\EuroScope'
foreach ($file in 'EuroScopePlugIn.h', 'EuroScopePlugInDll.lib') {
    if (-not (Test-Path "$sdk\$file")) { throw "$file not found in $sdk." }
}

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ build tools not found.' }
$env:PATH += ";$(Split-Path $vswhere)"  # VsDevCmd looks for vswhere on the PATH
Import-Module "$vs\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x86 -no_logo' | Out-Null

$src = "$PSScriptRoot\src"
$bin = "$PSScriptRoot\bin"
$obj = "$PSScriptRoot\obj"
New-Item -ItemType Directory -Force $bin, "$obj\plugin", "$obj\tests" | Out-Null

# The plug-in ships with the toolbar, under its version.txt (kept by release-please); EuroScope
# shows the version in its plug-in dialog.
$version = (Get-Content "$PSScriptRoot\..\version.txt" -TotalCount 1).Trim()
$flags = '/nologo', '/std:c++latest', '/W4', '/WX', '/permissive-', '/EHsc', '/utf-8', '/Zc:__cplusplus', '/MT', '/O2',
    '/DNDEBUG', "/DEW_VERSION=`"$version`"", '/external:anglebrackets', '/external:W0', "/external:I$sdk"

if ($Target -ne 'Tests') {
    cl @flags /LD (Get-ChildItem "$src\*.cpp").FullName "/Fo$obj\plugin\" "/Fe$bin\EWPlugin.dll" `
        /link /DLL "/IMPLIB:$obj\plugin\EWPlugin.lib" "$sdk\EuroScopePlugInDll.lib" gdi32.lib
    "Built $bin\EWPlugin.dll"
}

if ($Target -ne 'Plugin') {
    $tested = 'Geo', 'Command', 'Curve', 'Channel', 'Projection', 'CodePatch', 'ProcessMemory', 'ExeProjection', 'ExeMagnetic', 'Magnetic', 'SdkMagnetic' | ForEach-Object { "$src\$_.cpp" }
    cl @flags "$PSScriptRoot\tests\Tests.cpp" @tested "/Fo$obj\tests\" "/Fe$bin\EWPluginTests.exe"
    & "$bin\EWPluginTests.exe" --sdk "$sdk\EuroScopePlugInDll.dll"
}
