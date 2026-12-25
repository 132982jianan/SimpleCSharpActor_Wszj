@echo off
chcp 65001 >nul
setlocal EnableExtensions

rem 所有路径均相对本脚本目录（%~dp0）解析，不写任何本机绝对路径
set "EXCEL_ROOT=%~dp0"
for %%I in ("%EXCEL_ROOT%..") do set "REPO_ROOT=%%~fI"
set "LUBAN_CONF=%EXCEL_ROOT%luban.conf"

if "%LUBAN_DLL%"=="" (
    set "LUBAN_DLL=%EXCEL_ROOT%Tools\Luban\Luban.dll"
)

set "SERVER_DATA_OUT=%REPO_ROOT%\server\Common\Resources\config\json"
set "SERVER_CODE_OUT=%REPO_ROOT%\server\Common\Cfg\Gen"
set "UNITY_DATA_OUT=%REPO_ROOT%\client_unity_hybirdclr\Assets\StreamingAssets\Config\Json"
set "UNITY_CODE_OUT=%REPO_ROOT%\client_unity_hybirdclr\Assets\Scripts\HotUpdate\Config\Gen"

if not exist "%LUBAN_DLL%" (
    echo [ERROR] 未找到 Luban.dll: "%LUBAN_DLL%"
    exit /b 1
)

if exist "%SERVER_DATA_OUT%" rmdir /s /q "%SERVER_DATA_OUT%"
mkdir "%SERVER_DATA_OUT%"
if exist "%SERVER_CODE_OUT%" rmdir /s /q "%SERVER_CODE_OUT%"
mkdir "%SERVER_CODE_OUT%"
if exist "%UNITY_DATA_OUT%" rmdir /s /q "%UNITY_DATA_OUT%"
mkdir "%UNITY_DATA_OUT%"
if exist "%UNITY_CODE_OUT%" rmdir /s /q "%UNITY_CODE_OUT%"
mkdir "%UNITY_CODE_OUT%"

pushd "%EXCEL_ROOT%"
echo [Luban] 1/2 正在导出服务端 JSON 数据与 C# 配置代码（server/Common/Cfg/Gen）...
dotnet "%LUBAN_DLL%" ^
    -t server ^
    -c cs-dotnet-json ^
    -d json ^
    --conf "%LUBAN_CONF%" ^
    -x outputDataDir="%SERVER_DATA_OUT%" ^
    -x outputCodeDir="%SERVER_CODE_OUT%"
if errorlevel 1 (
    echo [ERROR] 服务端配置导出失败
    popd
    exit /b 1
)

echo [Luban] 2/2 正在导出 Unity HybridCLR JSON 数据与 C# 配置代码（client_unity_hybirdclr）...
dotnet "%LUBAN_DLL%" ^
    -t client ^
    -c cs-newtonsoft-json ^
    -d json ^
    --conf "%LUBAN_CONF%" ^
    -x outputDataDir="%UNITY_DATA_OUT%" ^
    -x outputCodeDir="%UNITY_CODE_OUT%"
if errorlevel 1 (
    echo [ERROR] Unity 客户端配置导出失败
    popd
    exit /b 1
)
popd

echo.
echo [SUCCESS] Luban 配置导出完成！
echo   服务端 JSON   : %SERVER_DATA_OUT%
echo   服务端 C#     : %SERVER_CODE_OUT%
echo   Unity JSON    : %UNITY_DATA_OUT%
echo   Unity C#      : %UNITY_CODE_OUT%
endlocal