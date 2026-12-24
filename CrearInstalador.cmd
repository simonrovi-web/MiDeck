@echo off
cd /d "%~dp0"
call "%~dp0Compilar.cmd"
if errorlevel 1 exit /b 1
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe %* /win32icon:MiDeck.ico /out:Instalar-MiDeck.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:MiDeck.exe,app/MiDeck.exe /resource:index.html,app/index.html /resource:editor.html,app/editor.html /resource:iconos.js,app/iconos.js /resource:config.ejemplo.json,app/config.json /resource:LICENSE,app/LICENSE.txt "/resource:docs\manual.pdf,app/Manual de MiDeck.pdf" Instalador.cs
if errorlevel 1 exit /b 1
echo Instalar-MiDeck.exe listo.
