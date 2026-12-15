@echo off
rem Builds "TV Game Mode.exe" with the C# compiler included in the .NET Framework.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:TV Game Mode.exe" TvGameMode.cs TvAudio.cs
if errorlevel 1 (echo Build failed.) else (echo Built "TV Game Mode.exe".)
if not "%~1"=="nopause" pause
