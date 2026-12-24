@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /out:MiDeck.exe /r:System.Web.Extensions.dll MiDeck.cs
if errorlevel 1 exit /b 1
if not exist config.json copy config.ejemplo.json config.json >nul
echo MiDeck.exe listo.
