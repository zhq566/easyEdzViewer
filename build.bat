@echo off
setlocal EnableExtensions
pushd "%~dp0" || exit /b 1
set "MODE=compact"
set "SELF=false"
set "COMPRESS=false"
if /i "%~1"=="standalone" (
  set "MODE=standalone"
  set "SELF=true"
  set "COMPRESS=true"
) else if not "%~1"=="" if /i not "%~1"=="compact" (
  echo Usage: build.bat [compact^|standalone]
  popd
  exit /b 2
)
set "OUT=dist\%MODE%\win-x64"
dotnet publish "src\EasyEdz.Viewer\EasyEdz.Viewer.csproj" -c Release -r win-x64 --self-contained %SELF% -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=%COMPRESS% -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o "%OUT%"
if errorlevel 1 goto failed
if not exist "%OUT%\EasyEdz.Viewer.exe" goto failed
echo Output: %OUT%\EasyEdz.Viewer.exe
if "%SELF%"=="false" echo Requires Microsoft .NET 9 Desktop Runtime x64 on the target PC.
popd
exit /b 0
:failed
echo Publish failed.
popd
exit /b 1
