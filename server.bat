@echo off
chcp 65001 >nul
setlocal
title FPSGame 本地服务端

rem 切换到脚本所在目录（仓库根目录），保证从任意位置双击都能找到服务端项目
cd /d "%~dp0"

rem 提示数据库环境变量状态；缺失时服务端仍可启动，但登录会返回服务暂不可用
if not "%FPSGAME_MYSQL%"=="" goto start_server
echo [提示] 未检测到环境变量 FPSGAME_MYSQL，登录将返回“服务暂不可用”。
echo        请先在用户环境变量中配置 FPSGAME_MYSQL，并重新打开本窗口后再启动。

:start_server
echo 正在启动本地服务端（首次启动会自动编译）...
echo 按 Ctrl+C 可停止服务端。
echo.

rem 启动纯 C# 服务端，使用 Debug 配置方便本地开发
dotnet run --project "Server\Game.Server\Game.Server.csproj" -c Debug
set "EXIT_CODE=%ERRORLEVEL%"

echo.
rem 根据退出码提示结果，随后暂停窗口避免双击启动出错时看不到日志
if "%EXIT_CODE%"=="0" goto stopped_ok
echo 服务端异常退出，退出码：%EXIT_CODE%
goto wait_close

:stopped_ok
echo 服务端已退出。

:wait_close
pause
endlocal & exit /b %EXIT_CODE%
