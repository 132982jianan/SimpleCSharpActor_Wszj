@echo off
chcp 65001 >nul
setlocal EnableExtensions

rem 所有路径相对脚本所在目录（%~dp0）解析，无本机绝对路径依赖
set "DEPLOY_DIR=%~dp0"
for %%I in ("%DEPLOY_DIR%..") do set "ROOT_DIR=%%~fI"
set "ENV_FILE=%DEPLOY_DIR%.env"
set "TARGET_DIR=%DEPLOY_DIR%data\gameserver"

set "SKIP_BUILD=0"
set "NO_PAUSE=0"

:parse_args
if "%~1"=="" goto :args_done
if /I "%~1"=="--skip-build" set "SKIP_BUILD=1"
if /I "%~1"=="--no-build" set "SKIP_BUILD=1"
if /I "%~1"=="--no-pause" set "NO_PAUSE=1"
shift
goto :parse_args
:args_done

rem 严格从 deploy\.env 加载全部环境变量，严禁在脚本中使用默认值，缺失即报错退出
if not exist "%ENV_FILE%" (
    echo [ERROR] 未找到环境变量文件: "%ENV_FILE%"
    echo [ERROR] 请先复制 deploy\.env.example 为 deploy\.env 并完成配置！
    goto :failed
)

set "REQUIRED_ENV_VARS=RNACOS_IMAGE MONGODB_IMAGE REDIS_IMAGE DOTNET_BUILDER_IMAGE GAME_SERVER_IMAGE CONTAINER_TIMEZONE MONGODB_CONTAINER_USER RPC_CONFIG_PUBLIC_IP RPC_CONFIG_PORT_OFFSET HOST_PORT_RNACOS_HTTP HOST_PORT_RNACOS_GRPC HOST_PORT_RNACOS_CONSOLE HOST_PORT_REDIS HOST_PORT_MONGODB HOST_PORT_PORTAL HOST_PORT_PORTAL_RPC HOST_PORT_GAME1 HOST_PORT_GAME1_RPC HOST_PORT_GAME2 HOST_PORT_GAME2_RPC HOST_PORT_CROSS1 HOST_PORT_CROSS1_RPC HOST_PORT_CENTER_RPC HOST_PORT_INSIGHT HOST_PORT_INSIGHT_RPC"
for %%K in (%REQUIRED_ENV_VARS%) do set "%%K="

for /f "usebackq eol=# tokens=1,* delims==" %%A in ("%ENV_FILE%") do (
    if not "%%~A"=="" set "%%~A=%%~B"
)

set "ENV_MISSING=0"
for %%K in (%REQUIRED_ENV_VARS%) do (
    if not defined %%K (
        echo [ERROR] deploy\.env 缺少必填环境变量: %%K
        set "ENV_MISSING=1"
    )
)
if "%ENV_MISSING%"=="1" (
    echo [ERROR] 请参照 deploy\.env.example 补全 deploy\.env 后重试！
    goto :failed
)

echo ============================================================
echo   SimpleCSharpActor 3D MMO 集群构建与有序起服
echo   起服顺序: infra -^> center -^> game1/game2/cross1 -^> portal/insight
echo ============================================================
echo.

if "%SKIP_BUILD%"=="1" (
    echo [1/4] 已指定 --skip-build，跳过 Docker .NET 8 编译打包...
) else (
    echo [1/4] 正在通过 %DOTNET_BUILDER_IMAGE% 编译发布 Server 与 Robot...
    if not exist "%TARGET_DIR%\app" mkdir "%TARGET_DIR%\app"
    if not exist "%TARGET_DIR%\robot" mkdir "%TARGET_DIR%\robot"
    if not exist "%TARGET_DIR%\logs" mkdir "%TARGET_DIR%\logs"
    if not exist "%TARGET_DIR%\config\json" mkdir "%TARGET_DIR%\config\json"

    docker run --rm ^
        -e DOTNET_CLI_TELEMETRY_OPTOUT=1 ^
        -e DOTNET_NOLOGO=1 ^
        -e DOCKER_BUILD_ARTIFACTS_DIR=/tmp/dotnet_artifacts ^
        -v "%ROOT_DIR%:/workspace" ^
        -v simple_csharp_actor_nuget_cache:/root/.nuget/packages ^
        -v simple_csharp_actor_docker_artifacts:/tmp/dotnet_artifacts ^
        -w /workspace/server ^
        "%DOTNET_BUILDER_IMAGE%" ^
        bash -c "set -e; dotnet publish Server/Server.csproj -c Release -o /tmp/pub_server --nologo && dotnet publish Robot/Robot.csproj -c Release -o /tmp/pub_robot --nologo && rm -rf /workspace/deploy/data/gameserver/app/* /workspace/deploy/data/gameserver/robot/* && cp -a /tmp/pub_server/. /workspace/deploy/data/gameserver/app/ && cp -a /tmp/pub_robot/. /workspace/deploy/data/gameserver/robot/"
    if errorlevel 1 (
        echo [ERROR] Docker .NET 8 编译发布失败
        goto :failed
    )
)

echo [2/4] 正在按依赖逆序优雅关闭现有 Docker Compose 集群...
call "%DEPLOY_DIR%stop.bat" --no-pause
if errorlevel 1 (
    echo [WARN] 优雅停服返回非零状态，将继续同步配置并启动...
)

echo [3/4] 正在同步 Luban 策划 JSON 配置与运行目录至 deploy\data\gameserver...
if not exist "%TARGET_DIR%\app" mkdir "%TARGET_DIR%\app"
if not exist "%TARGET_DIR%\logs" mkdir "%TARGET_DIR%\logs"
if not exist "%TARGET_DIR%\config\json" mkdir "%TARGET_DIR%\config\json"
if exist "%ROOT_DIR%\server\Common\Resources\config\json" (
    del /Q "%TARGET_DIR%\config\json\*.json" >nul 2>nul
    xcopy /E /I /Y "%ROOT_DIR%\server\Common\Resources\config\json\*" "%TARGET_DIR%\config\json\" >nul
)

echo [4/4] 正在按服务依赖分层启动 Docker Compose 全集群...
pushd "%DEPLOY_DIR%"

echo   -^> [Stage 1/4] 启动基础设施（mongodb / redis / rnacos）...
docker compose up -d --force-recreate --no-deps --remove-orphans mongodb redis rnacos
if errorlevel 1 (
    echo [ERROR] 基础设施启动失败
    popd
    goto :failed
)

echo      等待 mongodb / redis / rnacos 就绪...
call :wait_infra
if errorlevel 1 (
    echo [ERROR] 基础设施未在超时时间内就绪
    popd
    goto :failed
)

echo   -^> [Stage 2/4] 启动全局有状态中心服（center）...
docker compose up -d --force-recreate --no-deps center
if errorlevel 1 (
    echo [ERROR] center 启动失败
    popd
    goto :failed
)

echo      等待 center（gRPC:%HOST_PORT_CENTER_RPC%）就绪...
call :wait_tcp_ports "center:%HOST_PORT_CENTER_RPC%" 60
if errorlevel 1 (
    echo [ERROR] center 未在超时时间内就绪
    popd
    goto :failed
)

echo   -^> [Stage 3/4] 启动同构逻辑与跨服节点（game1 / game2 / cross1）...
docker compose up -d --force-recreate --no-deps game1 game2 cross1
if errorlevel 1 (
    echo [ERROR] 业务节点启动失败
    popd
    goto :failed
)

echo      等待 game1 / game2 / cross1 监听端口就绪...
call :wait_tcp_ports "game1:%HOST_PORT_GAME1%,game2:%HOST_PORT_GAME2%,cross1:%HOST_PORT_CROSS1%" 90
if errorlevel 1 (
    echo [ERROR] 部分业务节点未在超时时间内就绪
    popd
    goto :failed
)

echo   -^> [Stage 4/4] 启动入口服与运维服（portal / insight）...
docker compose up -d --force-recreate --no-deps portal insight
if errorlevel 1 (
    echo [ERROR] portal / insight 启动失败
    popd
    goto :failed
)

echo      等待 portal 发现全部业务节点（center=1 / game=2 / cross=1）且 insight 就绪...
call :wait_portal_and_insight 90
if errorlevel 1 (
    echo [ERROR] portal 或 insight 未在超时时间内完成全集群就绪校验
    popd
    goto :failed
)

popd

echo.
echo [SUCCESS] 3D MMO 全集群已按依赖顺序启动并校验就绪！
echo   Portal  : http://127.0.0.1:%HOST_PORT_PORTAL%/servers
echo   Health  : http://127.0.0.1:%HOST_PORT_PORTAL%/health
echo   Insight : http://127.0.0.1:%HOST_PORT_INSIGHT%/api/nodes
echo   rnacos  : http://127.0.0.1:%HOST_PORT_RNACOS_CONSOLE%
echo.
call :print_cluster_node_stats
set "EXIT_CODE=0"
goto :finish

:print_cluster_node_stats
powershell -NoProfile -Command ^
    "try {" ^
    "  $nodes = Invoke-RestMethod -Uri 'http://127.0.0.1:%HOST_PORT_INSIGHT%/api/nodes' -TimeoutSec 5;" ^
    "  Write-Host '==================== 全集群节点实时统计信息 ====================';" ^
    "  $rows = $nodes | ForEach-Object {" ^
    "    [PSCustomObject]@{" ^
    "      Node       = $_.processName;" ^
    "      Type       = if ($_.serverType) { $_.nodeKind + '/' + $_.serverType } else { $_.nodeKind };" ^
    "      InternalRpc= $_.privateIp + ':' + $_.privateRpcPort;" ^
    "      PublicPort = if ($_.publicPort -gt 0) { $_.publicIp + ':' + $_.publicPort } else { '-' };" ^
    "      OnlineMaps = '' + $_.onlinePlayers + '人 / ' + $_.activeMaps + '图';" ^
    "      MemoryMB   = '' + $_.usedMemoryMb + '/' + $_.maxMemoryMb + 'MB';" ^
    "      CPU        = $_.availableProcessors;" ^
    "      Status     = if ($_.reachable) { 'UP' } else { 'ERR:' + $_.error }" ^
    "    }" ^
    "  };" ^
    "  $rows | Format-Table -AutoSize | Out-String | ForEach-Object { Write-Host $_.TrimEnd() };" ^
    "  Write-Host '================================================================';" ^
    "} catch { Write-Host ('[WARN] 拉取集群节点统计失败: ' + $_.Exception.Message) }"
exit /b 0

:wait_infra
powershell -NoProfile -Command ^
    "$deadline = (Get-Date).AddSeconds(90);" ^
    "$mongoOk = $false; $redisOk = $false; $rnacosOk = $false;" ^
    "while ((Get-Date) -lt $deadline) {" ^
    "  if (-not $mongoOk) {" ^
    "    $out = (& docker compose exec -T mongodb mongo --port 37017 --quiet --eval 'db.runCommand({ ping: 1 }).ok' 2>$null | Out-String).Trim();" ^
    "    if ($LASTEXITCODE -eq 0 -and $out -eq '1') { $mongoOk = $true; Write-Host '      [OK] mongodb 已就绪'; }" ^
    "  }" ^
    "  if (-not $redisOk) {" ^
    "    try { $c = New-Object System.Net.Sockets.TcpClient; $ar = $c.BeginConnect('127.0.0.1', %HOST_PORT_REDIS%, $null, $null); if ($ar.AsyncWaitHandle.WaitOne(500)) { $c.EndConnect($ar); $redisOk = $true; Write-Host '      [OK] redis 已就绪'; }; $c.Close() } catch {}" ^
    "  }" ^
    "  if (-not $rnacosOk) {" ^
    "    try {" ^
    "      $c1 = New-Object System.Net.Sockets.TcpClient; $ar1 = $c1.BeginConnect('127.0.0.1', %HOST_PORT_RNACOS_HTTP%, $null, $null);" ^
    "      $c2 = New-Object System.Net.Sockets.TcpClient; $ar2 = $c2.BeginConnect('127.0.0.1', %HOST_PORT_RNACOS_GRPC%, $null, $null);" ^
    "      if ($ar1.AsyncWaitHandle.WaitOne(500) -and $ar2.AsyncWaitHandle.WaitOne(500)) { $c1.EndConnect($ar1); $c2.EndConnect($ar2); $rnacosOk = $true; Write-Host '      [OK] rnacos 已就绪'; }" ^
    "      $c1.Close(); $c2.Close();" ^
    "    } catch {}" ^
    "  }" ^
    "  if ($mongoOk -and $redisOk -and $rnacosOk) { exit 0 }" ^
    "  Start-Sleep -Seconds 2;" ^
    "}" ^
    "Write-Host ('      [TIMEOUT] mongo=' + $mongoOk + ' redis=' + $redisOk + ' rnacos=' + $rnacosOk); exit 1"
exit /b %errorlevel%

:wait_tcp_ports
set "TARGET_LIST=%~1"
set "TIMEOUT_SEC=%~2"
powershell -NoProfile -Command ^
    "$targets = '%TARGET_LIST%'.Split(',') | ForEach-Object { $p = $_.Split(':'); @{ Name=$p[0]; Port=[int]$p[1]; Ready=$false } };" ^
    "$deadline = (Get-Date).AddSeconds(%TIMEOUT_SEC%);" ^
    "while ((Get-Date) -lt $deadline) {" ^
    "  $all = $true;" ^
    "  foreach ($t in $targets) {" ^
    "    if ($t.Ready) { continue }" ^
    "    try {" ^
    "      $c = New-Object System.Net.Sockets.TcpClient;" ^
    "      $ar = $c.BeginConnect('127.0.0.1', $t.Port, $null, $null);" ^
    "      if ($ar.AsyncWaitHandle.WaitOne(400)) { $c.EndConnect($ar); $t.Ready = $true; Write-Host ('      [OK] ' + $t.Name + ' (:' + $t.Port + ') 已就绪'); }" ^
    "      $c.Close();" ^
    "    } catch {}" ^
    "    if (-not $t.Ready) { $all = $false }" ^
    "  }" ^
    "  if ($all) { exit 0 }" ^
    "  Start-Sleep -Seconds 1;" ^
    "}" ^
    "$pending = ($targets | Where-Object { -not $_.Ready } | ForEach-Object { $_.Name + ':' + $_.Port }) -join ', ';" ^
    "Write-Host ('      [TIMEOUT] 未就绪节点: ' + $pending); exit 1"
exit /b %errorlevel%

:wait_portal_and_insight
set "TIMEOUT_SEC=%~1"
powershell -NoProfile -Command ^
    "$deadline = (Get-Date).AddSeconds(%TIMEOUT_SEC%);" ^
    "$insightOk = $false; $portalOk = $false; $lastSummary = '';" ^
    "while ((Get-Date) -lt $deadline) {" ^
    "  if (-not $insightOk) {" ^
    "    try { $r = Invoke-WebRequest -Uri 'http://127.0.0.1:%HOST_PORT_INSIGHT%/api/game-time' -UseBasicParsing -TimeoutSec 2; if ($r.StatusCode -eq 200) { $insightOk = $true; Write-Host '      [OK] insight 已就绪'; } } catch {}" ^
    "  }" ^
    "  if (-not $portalOk) {" ^
    "    try {" ^
    "      $h = Invoke-RestMethod -Uri 'http://127.0.0.1:%HOST_PORT_PORTAL%/health' -TimeoutSec 2;" ^
    "      $summary = 'center=' + $h.centerCount + '/1 game=' + $h.gameCount + '/2 cross=' + $h.crossGameCount + '/1';" ^
    "      if ($summary -ne $lastSummary) { Write-Host ('      [WAIT] portal 集群发现进度: ' + $summary); $lastSummary = $summary; }" ^
    "      if ($h.centerCount -ge 1 -and $h.gameCount -ge 2 -and $h.crossGameCount -ge 1) { $portalOk = $true; Write-Host '      [OK] portal 已就绪且全集群节点全部注册在线'; }" ^
    "    } catch {}" ^
    "  }" ^
    "  if ($insightOk -and $portalOk) { exit 0 }" ^
    "  Start-Sleep -Seconds 2;" ^
    "}" ^
    "Write-Host ('      [TIMEOUT] insight=' + $insightOk + ' portal=' + $portalOk + ' (' + $lastSummary + ')'); exit 1"
exit /b %errorlevel%

:failed
set "EXIT_CODE=1"

:finish
if "%NO_PAUSE%"=="0" (
    echo.
    echo 按任意键结束脚本 . . .
    pause >nul
)
endlocal & exit /b %EXIT_CODE%
