@echo off
rem Builds LCKCarMaker.exe with the C# compiler Windows already has (.NET Framework 4). Only needed if you change the source.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /target:winexe /optimize+ /out:LCKCarMaker.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /resource:pack-cars.txt,pack-cars.txt /resource:switch.dll,switch.dll /resource:donors.txt,donors.txt /reference:System.Web.Extensions.dll CarCore.cs CarMaker.cs Scene.cs Gta5.cs Open3d.cs Own.cs Pics.cs Slim.cs Build.cs
if errorlevel 1 (echo The build failed. Send the lines above.) else (echo Built: %~dp0LCKCarMaker.exe)
pause
