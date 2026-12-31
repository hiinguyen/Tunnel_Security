#Requires -Version 7.3
<#
.SYNOPSIS
  Cài hoặc nâng cấp BackendV2 thành dịch vụ Windows "TunnelSecurityBackend".

.DESCRIPTION
  Lần đầu: publish, chép vào InstallDir, sinh appsettings.Production.json (JWT secret và khóa camera ngẫu nhiên), tạo dịch vụ
  chạy bằng tài khoản ảo riêng NT SERVICE\TunnelSecurityBackend, tự khởi động cùng máy và tự chạy lại khi lỗi.
  Lần sau: dừng dịch vụ, chép bản mới, chạy lại. Cấu hình và dữ liệu có sẵn được giữ nguyên.
  Mặc định dùng SQLite trong DataDir. Dùng SQL Server và TimescaleDB thì truyền cả hai chuỗi kết nối, và cấp quyền CSDL
  cho tài khoản dịch vụ (hoặc dùng tài khoản SQL trong chuỗi kết nối).

.EXAMPLE
  ./scripts/backend-service/install.ps1            # hỏi các mật khẩu, cần quyền Administrator
.EXAMPLE
  ./scripts/backend-service/install.ps1 -PrepareOnly -InstallDir D:\thu\app -DataDir D:\thu\data    # chỉ chép tệp và sinh cấu hình
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'TunnelSecurity\Backend'),
    [string]$DataDir = (Join-Path $env:ProgramData 'TunnelSecurity\Backend'),
    # Thư mục đã publish sẵn; bỏ trống thì publish từ mã nguồn (cần .NET SDK).
    [string]$PublishDir,
    [string]$Urls = 'http://0.0.0.0:5080',
    [ValidateSet('Legacy', 'Dual', 'V1')][string]$ContractMode = 'Legacy',
    [string]$SqlServerConnection,
    [string]$TimescaleConnection,
    [securestring]$AdminPassword,
    [securestring]$MqttPassword,
    [securestring]$MqttProvisioningPassword,
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
$serviceName = 'TunnelSecurityBackend'
$serviceAccount = "NT SERVICE\$serviceName"
$eventSource = 'BackendV2'
$configPath = Join-Path $InstallDir 'appsettings.Production.json'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

function Assert-Administrator {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Cần chạy PowerShell bằng quyền Administrator (hoặc dùng -PrepareOnly).'
    }
}

function Invoke-Native([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What thất bại (mã $LASTEXITCODE)." }
}

function New-Secret {
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
}

function Read-Password([securestring]$Given, [string]$Prompt, [int]$MinLength) {
    $value = $Given ? $Given : (Read-Host -Prompt $Prompt -AsSecureString)
    $plain = ConvertFrom-SecureString -SecureString $value -AsPlainText
    if ($plain.Length -lt $MinLength -or $plain.StartsWith('dev-')) {
        throw "$Prompt phải có ít nhất $MinLength ký tự và không phải giá trị mẫu."
    }
    $plain
}

function Get-DatabaseSettings {
    if ([bool]$SqlServerConnection -ne [bool]$TimescaleConnection) {
        throw 'Truyền cả -SqlServerConnection và -TimescaleConnection, hoặc không truyền cái nào để dùng SQLite.'
    }
    if ($SqlServerConnection) {
        return @{
            Database = @{ Provider = 'SqlServer'; AutoMigrate = $true }
            ConnectionStrings = @{ DefaultConnection = $SqlServerConnection; TimeSeries = $TimescaleConnection }
        }
    }
    @{
        Database = @{ Provider = 'Sqlite' }
        ConnectionStrings = @{
            DefaultConnection = "Data Source=$(Join-Path $DataDir 'tunnel.db')"
            TimeSeries = "Data Source=$(Join-Path $DataDir 'timeseries.db')"
        }
    }
}

function New-Configuration {
    $settings = @{
        Urls = $Urls
        Jwt = @{
            Issuer = 'TunnelSecurityV2'; Audience = 'TunnelSecurityV2.Client'; Secret = (New-Secret)
            AccessTokenMinutes = 60; RefreshTokenDays = 30
        }
        LoginSecurity = @{ MaxFailedLoginAttempts = 5; FailedAttemptWindowMinutes = 15; LockoutMinutes = 15 }
        Auth = @{ BootstrapAdminPassword = (Read-Password $AdminPassword 'Mật khẩu đầu tiên của tài khoản admin' 10) }
        Mqtt = @{
            Password = (Read-Password $MqttPassword 'Mật khẩu MQTT của BackendV2 (tài khoản admin của broker)' 12)
            DynamicSecurity = @{
                ProvisioningPassword = (Read-Password $MqttProvisioningPassword 'Mật khẩu MQTT của tài khoản provision' 12)
            }
        }
        Camera = @{ IngestKey = (New-Secret) }
        Contract = @{ Mode = $ContractMode }
        DataProtection = @{ KeysPath = (Join-Path $DataDir 'keys') }
        Clips = @{ Folder = (Join-Path $DataDir 'clips') }
    }
    $settings + (Get-DatabaseSettings)
}

function Protect-Path([string]$Path, [string]$ServiceRights) {
    # Chỉ SYSTEM, Administrators (theo SID để chạy được trên Windows mọi ngôn ngữ) và tài khoản dịch vụ.
    Invoke-Native "Đặt quyền cho $Path" {
        icacls $Path /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' "${serviceAccount}:$ServiceRights" /Q | Out-Null
    }
}

function Protect-File([string]$Path) {
    Invoke-Native "Đặt quyền cho $Path" {
        icacls $Path /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' "${serviceAccount}:R" /Q | Out-Null
    }
}

function Register-Service([string]$Executable) {
    Invoke-Native 'Tạo dịch vụ' {
        sc.exe create $serviceName binPath= "`"$Executable`"" obj= $serviceAccount start= delayed-auto DisplayName= 'Tunnel Security Backend' | Out-Null
    }
    Invoke-Native 'Đặt mô tả' { sc.exe description $serviceName 'Máy chủ giám sát an ninh hầm (BackendV2)' | Out-Null }
    # Lỗi thì chạy lại sau 5 s, 15 s, rồi mỗi 60 s; bộ đếm về 0 sau một ngày chạy ổn định.
    Invoke-Native 'Đặt chế độ tự chạy lại' {
        sc.exe failure $serviceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
    }
    Invoke-Native 'Đặt chế độ tự chạy lại' { sc.exe failureflag $serviceName 1 | Out-Null }
}

if (-not $PrepareOnly) { Assert-Administrator }

$isNew = -not (Test-Path $configPath)
$configuration = $isNew ? (New-Configuration) : $null   # Hỏi và kiểm mật khẩu trước khi đụng tới máy.

$ownsPublishDir = -not $PublishDir
if ($ownsPublishDir) {
    $PublishDir = Join-Path ([IO.Path]::GetTempPath()) "tunnel-backend-$([guid]::NewGuid().ToString('N'))"
    Invoke-Native 'Publish BackendV2' {
        dotnet publish (Join-Path $repo 'BackendV2') -c Release -r win-x64 --self-contained -o $PublishDir --nologo -v quiet
    }
}
if (-not (Test-Path (Join-Path $PublishDir 'BackendV2.exe'))) { throw "Không thấy BackendV2.exe trong $PublishDir." }

$service = $PrepareOnly ? $null : (Get-Service $serviceName -ErrorAction SilentlyContinue)
if ($service) {
    Stop-Service $serviceName
    $service.WaitForStatus('Stopped', [timespan]::FromSeconds(60))
}

New-Item -ItemType Directory -Force $InstallDir, $DataDir | Out-Null
# Cấu hình phát triển chứa mật khẩu mẫu, cấu hình thật là của máy này: không bao giờ chép đè.
Get-ChildItem $PublishDir -Exclude 'appsettings.Development.json', 'appsettings.Production.json' |
    Copy-Item -Destination $InstallDir -Recurse -Force
if ($ownsPublishDir) { Remove-Item $PublishDir -Recurse -Force }

if ($isNew) { $null = New-Item -ItemType File $configPath }
if (-not $PrepareOnly) {
    if (-not $service) { Register-Service (Join-Path $InstallDir 'BackendV2.exe') }
    Protect-Path $DataDir '(OI)(CI)M'
    Protect-File $configPath   # Đặt quyền trước khi ghi bí mật vào tệp.
}
if ($isNew) { $configuration | ConvertTo-Json -Depth 5 | Set-Content $configPath -Encoding utf8NoBOM }

if ($PrepareOnly) {
    Write-Host "Đã chép vào $InstallDir. Chưa tạo dịch vụ."
    return
}

# Tài khoản dịch vụ không có quyền tạo nguồn Event Log nên tạo sẵn ở đây.
if (-not [Diagnostics.EventLog]::SourceExists($eventSource)) { [Diagnostics.EventLog]::CreateEventSource($eventSource, 'Application') }

Start-Service $serviceName
Start-Sleep -Seconds 5
$state = (Get-Service $serviceName).Status
if ($state -ne 'Running') {
    throw "Dịch vụ không chạy (trạng thái $state). Xem Event Viewer, Windows Logs, Application, nguồn $eventSource và .NET Runtime."
}
Write-Host "Dịch vụ $serviceName đang chạy. Khóa camera (Camera:IngestKey) nằm trong $configPath."
