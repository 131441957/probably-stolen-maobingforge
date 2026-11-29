@echo off
chcp 936 >nul
setlocal
echo ============================================
echo  steamcmd 登录（只需成功一次，之后会缓存）
echo ============================================
echo.
echo  提示：看到 "Steam Guard code:" 时，
echo        请打开手机 Steam -^>  Steam Guard  -^>  显示验证码，
echo        把 5 位字母数字**打进来**（不要只点手机上的"批准"，
echo        批准流程在 steamcmd 里经常超时）。
echo.
set /p STEAMUSER=Steam 登录名（不是昵称）: 
if "%STEAMUSER%"=="" goto :eof
"C:\steamcmd\steamcmd.exe" +login %STEAMUSER%
echo.
echo 如果上面出现 "Logged in OK"，说明登录已缓存，以后发布不用再输密码。
pause