@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] 未找到 .NET Framework 4.x csc.exe: %CSC%
    exit /b 1
)

if not exist "%~dp0plugin\bin" mkdir "%~dp0plugin\bin"

echo Building GeminiCatPet.exe ...
"%CSC%" /nologo /target:winexe /optimize+ /out:"%~dp0plugin\bin\GeminiCatPet.exe" ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    "%~dp0src\GeminiCatPet.cs"
if errorlevel 1 exit /b 1

echo Building GeminiCatHook.exe ...
"%CSC%" /nologo /target:exe /optimize+ /out:"%~dp0plugin\bin\GeminiCatHook.exe" ^
    /r:System.dll ^
    "%~dp0src\GeminiCatHook.cs"
if errorlevel 1 exit /b 1

echo Build succeeded.
