@echo off
rem Comprueba que MiDeck funciona. Usa una copia aparte, en pruebas\salida.
cd /d "%~dp0"
if not exist pruebas\salida mkdir pruebas\salida
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:exe /main:Pruebas /define:PRUEBA /win32icon:MiDeck.ico /resource:ingles.txt /out:pruebas\salida\Pruebas.exe /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Storage.winmd" MiDeck.cs pruebas\Pruebas.cs
if errorlevel 1 exit /b 1
copy /y index.html pruebas\salida >nul
copy /y editor.html pruebas\salida >nul
copy /y iconos.js pruebas\salida >nul
pruebas\salida\Pruebas.exe