@echo off
chcp 936 >nul
setlocal
cd /d "%~dp0.."
echo ============================================
echo  MaoBingForge - 发布到 Steam 创意工坊
echo ============================================
echo.
set /p STEAMUSER=请输入 Steam 账号名（不是昵称，是登录名）: 
if "%STEAMUSER%"=="" goto :eof
echo.
echo 可见性：1=隐藏(自测)  0=公开
set /p VIS=选择 [默认 1]: 
if "%VIS%"=="" set VIS=1
echo.
echo 即将上传（首次会要求输入密码/Steam 令牌）
powershell -ExecutionPolicy Bypass -File "tools\publish-workshop.ps1" -User "%STEAMUSER%" -Visibility %VIS% -SteamCmd "C:\steamcmd\steamcmd.exe"
echo.
pause