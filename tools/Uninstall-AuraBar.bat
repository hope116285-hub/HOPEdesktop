@echo off
chcp 65001 >nul
setlocal
echo ==================================================
echo   HOPEdesktop Uninstaller / 完全卸载还原
echo ==================================================
echo.
taskkill /F /IM HOPEdesktop.exe >nul 2>&1
taskkill /F /IM AuraBarStudio.exe >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v GezhiAuraBarStudio /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v GezhiAuraBarWallpaperGuard /f >nul 2>&1
reg delete "HKCU\Software\GezhiAuraBar" /f >nul 2>&1
del /F /Q "%USERPROFILE%\Desktop\HOPEdesktop.lnk" >nul 2>&1
del /F /Q "%USERPROFILE%\Desktop\格致灵栏 AuraBar.lnk" >nul 2>&1
del /F /Q "%PUBLIC%\Desktop\HOPEdesktop.lnk" >nul 2>&1
del /F /Q "%PUBLIC%\Desktop\格致灵栏 AuraBar.lnk" >nul 2>&1
if defined OneDrive (
    del /F /Q "%OneDrive%\Desktop\HOPEdesktop.lnk" >nul 2>&1
    del /F /Q "%OneDrive%\Desktop\格致灵栏 AuraBar.lnk" >nul 2>&1
)
if exist "%LOCALAPPDATA%\Programs\HOPEdesktop" rmdir /S /Q "%LOCALAPPDATA%\Programs\HOPEdesktop" >nul 2>&1
if exist "%LOCALAPPDATA%\Programs\AuraBarStudio" rmdir /S /Q "%LOCALAPPDATA%\Programs\AuraBarStudio" >nul 2>&1
if exist "%LOCALAPPDATA%\GezhiAuraBar" rmdir /S /Q "%LOCALAPPDATA%\GezhiAuraBar" >nul 2>&1
echo Clean uninstall completed.
timeout /t 2 >nul
