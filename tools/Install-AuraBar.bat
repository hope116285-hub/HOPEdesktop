@echo off
chcp 65001 >nul
setlocal
set "SRC=%~dp0"
set "DST=%LOCALAPPDATA%\Programs\HOPEdesktop"

echo ==================================================
echo   HOPEdesktop Installer / 极简琉璃桌面安装向导
echo ==================================================
echo.
set "FOUND_OLD=0"
if exist "%DST%\HOPEdesktop.exe" set "FOUND_OLD=1"
if exist "%LOCALAPPDATA%\Programs\AuraBarStudio" set "FOUND_OLD=1"
if "%FOUND_OLD%"=="1" (
    echo [升级检测] 检测到本机存在旧版本，正在自动停止旧进程并覆盖升级至 HOPEdesktop v3.0.0...
)
taskkill /F /IM HOPEdesktop.exe >nul 2>&1
taskkill /F /IM AuraBarStudio.exe >nul 2>&1
ping -n 2 127.0.0.1 >nul
if not exist "%DST%" mkdir "%DST%"
if not exist "%DST%\assets" mkdir "%DST%\assets"
if not exist "%DST%\demo_release" mkdir "%DST%\demo_release"
if not exist "%DST%\tools" mkdir "%DST%\tools"

copy /Y "%SRC%HOPEdesktop.exe" "%DST%\HOPEdesktop.exe" >nul
if exist "%SRC%assets\*" xcopy /Y /E /I /Q "%SRC%assets" "%DST%\assets" >nul
if exist "%SRC%demo_release\*" xcopy /Y /E /I /Q "%SRC%demo_release" "%DST%\demo_release" >nul
if exist "%SRC%tools\*" xcopy /Y /E /I /Q "%SRC%tools" "%DST%\tools" >nul
if exist "%SRC%安装HOPEdesktop.bat" copy /Y "%SRC%安装HOPEdesktop.bat" "%DST%\安装HOPEdesktop.bat" >nul
if exist "%SRC%卸载HOPEdesktop.bat" copy /Y "%SRC%卸载HOPEdesktop.bat" "%DST%\卸载HOPEdesktop.bat" >nul

if exist "%LOCALAPPDATA%\Programs\AuraBarStudio" rmdir /S /Q "%LOCALAPPDATA%\Programs\AuraBarStudio" >nul 2>&1
del /F /Q "%USERPROFILE%\Desktop\格致灵栏 AuraBar.lnk" >nul 2>&1
if defined OneDrive del /F /Q "%OneDrive%\Desktop\格致灵栏 AuraBar.lnk" >nul 2>&1

reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v GezhiAuraBarStudio >nul 2>&1
if %errorlevel%==0 (
    reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v GezhiAuraBarStudio /t REG_SZ /d "\"%DST%\HOPEdesktop.exe\" --tray" /f >nul 2>&1
)

"%DST%\HOPEdesktop.exe" --create-shortcut
start "" "%DST%\HOPEdesktop.exe"
echo Installed to: %DST%
echo Desktop shortcut created and HOPEdesktop launched!
timeout /t 2 >nul
