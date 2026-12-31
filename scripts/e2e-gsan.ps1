#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Dựng chuỗi E2E qua LineGateway thật: Mosquitto -> BackendV2 -> LineGateway -> NodePublisherSim (SIM_MODE=gsan).

.DESCRIPTION
  Mỗi tiến trình chạy nền, log ở logs/e2e/<tên>.log (stdout) và <tên>.err.log (stderr).
  PID lưu ở logs/e2e/pids.json để -Stop dừng đúng các tiến trình đã dựng.
  LineGateway dùng appsettings.Development.json (MQTT localhost:1883, không TLS, HardwareId nm-dev-1).

.EXAMPLE
  ./scripts/e2e-gsan.ps1          # dựng và chạy
  ./scripts/e2e-gsan.ps1 -Stop    # dừng các tiến trình đã dựng (Mosquitto giữ nguyên)
#>
param(
    [switch]$Stop,
    # 0 = lấy số node của tuyến đầu tiên trong Station/Assets/Map/nodes.json (khớp bản đồ dashboard)
    [int]$NodesPerLine = 0
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$logDir = Join-Path $root 'logs/e2e'
$pidFile = Join-Path $logDir 'pids.json'

function Stop-Tree([int]$ProcessId) {
    if ($IsWindows) {
        & taskkill /PID $ProcessId /T /F *> $null
    } else {
        Stop-Process -Id $ProcessId -Force -ErrorAction SilentlyContinue
    }
}

if ($Stop) {
    if (Test-Path $pidFile) {
        foreach ($entry in (Get-Content $pidFile -Raw | ConvertFrom-Json)) {
            Write-Host "Dừng $($entry.name) (PID $($entry.pid))"
            Stop-Tree $entry.pid
        }
        Remove-Item $pidFile
    } else {
        Write-Host "Không có $pidFile, không có gì để dừng."
    }
    return
}

New-Item -ItemType Directory -Force -Path $logDir | Out-Null
if (Test-Path $pidFile) {
    throw "Đã có $pidFile (đang chạy?). Chạy ./scripts/e2e-gsan.ps1 -Stop trước."
}

function Wait-Port([string]$Name, [int]$Port, [int]$TimeoutSeconds = 60) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $client = [System.Net.Sockets.TcpClient]::new()
        try {
            $client.Connect('127.0.0.1', $Port)
            return
        } catch {
            Start-Sleep -Milliseconds 500
        } finally {
            $client.Dispose()
        }
    }
    throw "$Name không mở cổng $Port sau ${TimeoutSeconds}s, xem log trong $logDir"
}

# 1. Mosquitto (docker-compose.yml có service mosquitto, cổng 1883, cấu hình docker/mosquitto.conf).
if (Get-Command docker -ErrorAction SilentlyContinue) {
    Write-Host 'Khởi động Mosquitto bằng docker compose...'
    Push-Location $root
    try { docker compose up -d mosquitto } finally { Pop-Location }
} else {
    Write-Warning 'Không có docker. Hãy tự chạy Mosquitto ở cổng 1883 với docker/mosquitto.conf (xem docker-compose.yml).'
}
Wait-Port 'Mosquitto' 1883

# 2. Các tiến trình .NET, mỗi tiến trình một log.
$started = @()
function Start-Component([string]$Name, [string[]]$DotnetArgs, [hashtable]$Env = @{}) {
    foreach ($key in $Env.Keys) { Set-Item -Path "Env:$key" -Value $Env[$key] }
    $process = Start-Process dotnet -ArgumentList $DotnetArgs -WorkingDirectory $root -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $logDir "$Name.log") -RedirectStandardError (Join-Path $logDir "$Name.err.log")
    Write-Host "Đã chạy $Name (PID $($process.Id)), log: logs/e2e/$Name.log"
    $script:started += [pscustomobject]@{ name = $Name; pid = $process.Id }
    $script:started | ConvertTo-Json -AsArray | Set-Content $pidFile
}

Start-Component 'backend' @('run', '--project', 'BackendV2')
Wait-Port 'BackendV2' 5080 120

Start-Component 'line-gateway' @('run', '--project', 'LineGateway', '--environment', 'Development')
Wait-Port 'LineGateway' 9300 120

$simEnv = @{ SIM_MODE = 'gsan'; GSAN_HOST = 'localhost'; GSAN_PORT = '9300' }
if ($NodesPerLine -gt 0) { $simEnv.NODES_PER_LINE = "$NodesPerLine" }
Start-Component 'node-sim' @('run', '--project', 'NodePublisherSim') $simEnv

Write-Host ''
Write-Host 'Chuỗi E2E đã chạy. Theo dõi: Get-Content logs/e2e/node-sim.log -Wait'
Write-Host 'Ép giá trị cảm biến: POST http://127.0.0.1:5199/inject; câm node: POST /mute; trạng thái: GET /state'
Write-Host 'Dừng: ./scripts/e2e-gsan.ps1 -Stop'
