@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
set "PS_EXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
set "READ_ONLY=0"
if /i "%~1"=="--check" set "READ_ONLY=1"
echo.
echo   多屏中心  /  iPad USB 检查与恢复
echo   ----------------------------------------
if "%READ_ONLY%"=="1" goto check
echo   请插好数据线，解锁 iPad，并让多屏中心停在前台。
echo   将仅重启电脑上的 GlideXService，已有投屏或传输会中断。
echo   如有任务正在进行，请按 N 退出。重启需要 Windows 管理员确认。
echo.
"%SystemRoot%\System32\choice.exe" /C YN /N /M "  按 Y 重启服务，按 N 退出  [Y/N]  "
if not "%errorlevel%"=="1" exit /b 0
echo   正在等待 Windows 确认和服务启动，请稍候...
"%PS_EXE%" -NoProfile -NonInteractive -Command "try { $p = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -Verb RunAs -WindowStyle Hidden -WorkingDirectory (Join-Path $env:SystemRoot 'System32') -ArgumentList '-NoProfile -NonInteractive -Command Restart-Service -Name GlideXService -ErrorAction Stop' -Wait -PassThru -ErrorAction Stop; exit $p.ExitCode } catch { exit 1 }"
if errorlevel 1 goto failed
echo   重启命令已完成，正在核对连接。
"%PS_EXE%" -NoProfile -NonInteractive -Command "Start-Sleep -Seconds 8"

:check
"%PS_EXE%" -NoProfile -NonInteractive -Command "if ((Get-Service -Name GlideXService -ErrorAction SilentlyContinue).Status -ne 'Running') { exit 3 }; $svc = Get-Process -Name GlideXService -ErrorAction SilentlyContinue; if (!$svc) { exit 3 }; $pattern = '\s127\.0\.0\.1:27015\s+ESTABLISHED\s+' + $svc.Id + '\s*$'; $lines = & (Join-Path $env:SystemRoot 'System32\netstat.exe') -ano -p tcp; if ($lines -match $pattern) { exit 0 }; exit 2"
set "RESULT=%errorlevel%"
if "%RESULT%"=="0" goto connected
if "%RESULT%"=="2" goto waiting
echo   未确认 GlideXService 正在运行，请检查多屏中心是否正常启动。
goto done

:connected
echo   多屏中心服务正在运行，已连通本机的 Apple 设备服务。
echo   打开电脑上的「多屏中心」→「延伸」，看 iPad 右侧是否显示 USB。
goto done

:waiting
echo   多屏中心服务正在运行，尚未检测到它与 Apple 设备服务的持续连接。
echo   请保持 iPad 亮屏，确认 iTunes 能识别它，再看「延伸」列表中的 USB 标识。
goto done

:failed
set "RESULT=1"
echo   已取消或未能完成重启。请检查 Windows 管理员提示和 GlideXService 状态。

:done
if "%READ_ONLY%"=="0" pause
exit /b %RESULT%
