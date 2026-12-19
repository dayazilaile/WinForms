@echo off
setlocal EnableExtensions
cd /d "%~dp0"
REM Validate the actual minimum; do not force 4.8 on older supported computers.
if not exist "%~dp0Check_Runtime.bat" (
 echo [ERROR] Missing Check_Runtime.bat. Extract the complete package.
 if /I not "%~1"=="--no-pause" pause
 exit /b 5
)
call "%~dp0Check_Runtime.bat"
if errorlevel 1 (
 if /I not "%~1"=="--no-pause" pause
 exit /b 5
)
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo.
 echo [ERROR] No .NET Framework C# compiler was found on this computer.
 echo [ERROR] Expected: %%WINDIR%%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
 echo Please send this window to the developer. No system repair or installation was attempted.
 echo.
 if /I not "%~1"=="--no-pause" pause
 exit /b 1
)
if not exist "src\Program.cs" (
 echo [ERROR] Missing src\Program.cs. Unzip the ENTIRE source package first.
 if /I not "%~1"=="--no-pause" pause
 exit /b 2
)
if not exist "Scripts\SoftwareCleanup.ps1" (
 echo [ERROR] Missing Scripts\SoftwareCleanup.ps1. Unzip the ENTIRE source package first.
 if /I not "%~1"=="--no-pause" pause
 exit /b 4
)
if not exist "Scripts\ApplicationTraffic.ps1" (
 echo [ERROR] Missing Scripts\ApplicationTraffic.ps1. Extract the complete same-version package.
 if /I not "%~1"=="--no-pause" pause
 exit /b 4
)
if not exist "build" mkdir "build"
if not exist "build\Database" mkdir "build\Database"
echo.
echo ===== WinForms V0.6.13 =====
echo Compiler: "%CSC%"
pushd "src"
"%CSC%" /nologo /win32manifest:"%~dp0app.manifest" /resource:"%~dp0Assets\AutomationBanner.jpg",WinForms.AutomationBanner.jpg /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"%~dp0build\WinForms.exe" /reference:System.dll /reference:System.Core.dll /reference:System.ServiceProcess.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Xml.dll *.cs
set "RESULT=%ERRORLEVEL%"
popd
if not "%RESULT%"=="0" (
 echo.
 echo [FAILED] C# compiler returned error %RESULT%.
 echo Please copy or screenshot the COMPLETE error messages above.
 if /I not "%~1"=="--no-pause" pause
 exit /b %RESULT%
)
if not exist "build\WinForms.exe" (
 echo [ERROR] Compiler returned success but output EXE is missing.
 if /I not "%~1"=="--no-pause" pause
 exit /b 3
)
REM Deploy the reviewable template; its version/content is checked before script export.
if not exist "build\Scripts" mkdir "build\Scripts"
copy /Y "Scripts\SoftwareCleanup.ps1" "build\Scripts\SoftwareCleanup.ps1" >nul
if errorlevel 1 (
 echo [ERROR] Could not deploy Scripts\SoftwareCleanup.ps1. Build package is incomplete.
 if /I not "%~1"=="--no-pause" pause
 exit /b 5
)
REM Source Database is the distribution baseline; never overwrite user edits in build\Database.
copy /Y "src\ApplicationWfp.cs" "build\Scripts\ApplicationWfp.cs" >nul
if errorlevel 1 exit /b 4
copy /Y "Scripts\ApplicationTraffic.ps1" "build\Scripts\ApplicationTraffic.ps1" >nul
if errorlevel 1 (
 echo [ERROR] Could not deploy Scripts\ApplicationTraffic.ps1. Build package is incomplete.
 if /I not "%~1"=="--no-pause" pause
 exit /b 4
)
if not exist "build\Database\hardware_models.tsv" copy /Y "Database\hardware_models.tsv" "build\Database\hardware_models.tsv" >nul
if not exist "build\Database\hardware_models_v039.tsv" copy /Y "Database\hardware_models_v039.tsv" "build\Database\hardware_models_v039.tsv" >nul
if not exist "build\Database\bugcheck_codes.tsv" copy /Y "Database\bugcheck_codes.tsv" "build\Database\bugcheck_codes.tsv" >nul
if not exist "build\Database\pci.ids" copy /Y "Database\pci.ids" "build\Database\pci.ids" >nul
if not exist "build\Database\generic_codes.tsv" copy /Y "Database\generic_codes.tsv" "build\Database\generic_codes.tsv" >nul
if not exist "build\Database\fault_codes.tsv" copy /Y "Database\fault_codes.tsv" "build\Database\fault_codes.tsv" >nul
if not exist "build\Database\usb.ids" copy /Y "Database\usb.ids" "build\Database\usb.ids" >nul
if not exist "build\Database\offline_database_README.txt" copy /Y "Database\offline_database_README.txt" "build\Database\offline_database_README.txt" >nul
echo.
REM Versioned supplements are additive; never overwrite user database files.
for %%F in (pci.v052.ids usb.v052.ids board_models_v052.tsv component_models_v052.tsv SOURCES-v052.md) do if not exist "build\Database\%%F" copy /Y "Database\%%F" "build\Database\%%F" >nul
if not exist "build\Database\Licenses" mkdir "build\Database\Licenses"
if not exist "build\Database\Sources" mkdir "build\Database\Sources"
for %%F in ("Database\Licenses\*") do if not exist "build\Database\Licenses\%%~nxF" copy /Y "%%~fF" "build\Database\Licenses\%%~nxF" >nul
for %%F in ("Database\Sources\*") do if not exist "build\Database\Sources\%%~nxF" copy /Y "%%~fF" "build\Database\Sources\%%~nxF" >nul
echo [SUCCESS] build\WinForms.exe
 echo [NOTE] Keep the complete build folder including Database when moving to other computers.
if /I not "%~1"=="--no-pause" pause
exit /b 0
