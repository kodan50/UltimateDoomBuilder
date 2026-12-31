@echo off
rem Builds and runs the chunk generator tests. Needs only the .NET Framework compiler from Visual Studio or Build Tools.
setlocal
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -find MSBuild\**\Bin\Roslyn\csc.exe`) do set "CSC=%%i"
set "HERE=%~dp0"
set "OUT=%HERE%bin"
if not exist "%OUT%" mkdir "%OUT%"
"%CSC%" -nologo -optimize -debug -out:"%OUT%\ChunkGeneratorTests.exe" -r:System.Drawing.dll -r:System.Core.dll "%HERE%*.cs" "%HERE%..\..\Plugins\ChunkGenerator\Core\*.cs" || exit /b 1
"%OUT%\ChunkGeneratorTests.exe" "%OUT%\previews" %*
