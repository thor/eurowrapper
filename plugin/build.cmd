@echo off
rem Builds EWPlugin.dll (32-bit, like EuroScope) and/or builds and runs the unit tests.
rem   build.cmd [All^|Plugin^|Tests]
rem Needs the Visual Studio C++ build tools (found with vswhere) and the plug-in SDK that ships with
rem EuroScope (EuroScopePlugIn.h and EuroScopePlugInDll.lib in its program folder; EUROSCOPE_DIR
rem overrides the folder). Output: bin\EWPlugin.dll, bin\EWPluginTests.exe. The two targets use
rem separate object folders, so they can be built at the same time.
setlocal
set "TARGET=%~1"
if "%TARGET%"=="" set "TARGET=All"
for %%t in (All Plugin Tests) do if /i "%TARGET%"=="%%t" goto :known
echo Usage: build.cmd [All^|Plugin^|Tests] 1>&2
exit /b 1
:known
if not defined EUROSCOPE_DIR set "EUROSCOPE_DIR=C:\Program Files (x86)\EuroScope"
set "ROOT=%~dp0"
set "BIN=%ROOT%bin"
set "OBJ=%ROOT%obj"

set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VS="
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS goto :noVs
if not exist "%EUROSCOPE_DIR%\EuroScopePlugIn.h" goto :noSdk
if not exist "%EUROSCOPE_DIR%\EuroScopePlugInDll.lib" goto :noSdk

rem vcvars looks for vswhere on the PATH.
for %%d in ("%VSWHERE%") do set "PATH=%PATH%;%%~dpd"
call "%VS%\VC\Auxiliary\Build\vcvars32.bat" >nul || exit /b 1
if not exist "%BIN%" mkdir "%BIN%"
if not exist "%OBJ%\plugin" mkdir "%OBJ%\plugin"
if not exist "%OBJ%\tests" mkdir "%OBJ%\tests"

set FLAGS=/nologo /std:c++latest /W4 /WX /permissive- /EHsc /utf-8 /Zc:__cplusplus /MT /O2 /DNDEBUG /external:anglebrackets /external:W0 /external:I "%EUROSCOPE_DIR%"

if /i "%TARGET%"=="Tests" goto :tests
cl %FLAGS% /LD "%ROOT%src\*.cpp" /Fo"%OBJ%\plugin\\" /Fe"%BIN%\EWPlugin.dll" /link /DLL /IMPLIB:"%OBJ%\plugin\EWPlugin.lib" "%EUROSCOPE_DIR%\EuroScopePlugInDll.lib" || goto :failed
echo Built %BIN%\EWPlugin.dll
if /i "%TARGET%"=="Plugin" exit /b 0

:tests
cl %FLAGS% "%ROOT%tests\Tests.cpp" "%ROOT%src\Geo.cpp" "%ROOT%src\Command.cpp" "%ROOT%src\Channel.cpp" "%ROOT%src\Projection.cpp" "%ROOT%src\CodePatch.cpp" "%ROOT%src\ExeProjection.cpp" /Fo"%OBJ%\tests\\" /Fe"%BIN%\EWPluginTests.exe" || goto :failed
"%BIN%\EWPluginTests.exe" || (echo Unit tests failed. 1>&2 & exit /b 1)
exit /b 0

:noVs
echo Visual Studio C++ build tools not found. 1>&2
exit /b 1
:noSdk
echo EuroScopePlugIn.h or EuroScopePlugInDll.lib not found in %EUROSCOPE_DIR%. 1>&2
exit /b 1
:failed
echo Build failed. 1>&2
exit /b 1
