@echo off
chcp 65001 >nul
echo 正在编译并打包 PoE2FilterSync.exe ...
dotnet publish "%~dp0src\PoE2FilterSync.csproj" -c Release -r win-x64 -o "%~dp0dist"
if %errorlevel% neq 0 (
    echo 打包失败！请检查 .NET SDK 是否安装正确。
    pause
    exit /b 1
)
echo.
echo 打包成功！输出文件位于: %~dp0dist\PoE2FilterSync.exe
pause
