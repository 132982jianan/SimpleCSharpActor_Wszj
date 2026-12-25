@echo off
chcp 65001 >nul
setlocal EnableExtensions EnableDelayedExpansion

rem 所有路径相对本脚本目录解析，零本机绝对路径
set "SCRIPT_DIR=%~dp0"
set "ROOT_DIR=%SCRIPT_DIR%.."
set "PROTO_CLIENT_DIR=%SCRIPT_DIR%client"
set "UNITY_HYBRIDCLR_PROTO_OUT=%ROOT_DIR%\client_unity_hybirdclr\Assets\Scripts\HotUpdate\Proto\Gen"

if not exist "%UNITY_HYBRIDCLR_PROTO_OUT%" mkdir "%UNITY_HYBRIDCLR_PROTO_OUT%"

echo [protobuf] 正在导出 Unity HybridCLR protobuf-net C# 协议模型与路由映射...
node "%SCRIPT_DIR%gen_csharp_protobuf_net.mjs" "%PROTO_CLIENT_DIR%" "%UNITY_HYBRIDCLR_PROTO_OUT%"
if errorlevel 1 (
    echo [protobuf] 生成 HybridCLR protobuf-net C# 协议失败
    exit /b 1
)

echo [protobuf] 导出完成:
echo   HybridCLR : %UNITY_HYBRIDCLR_PROTO_OUT%\ProtoModels.cs ^& ProtoMsgRegistry.cs
endlocal
