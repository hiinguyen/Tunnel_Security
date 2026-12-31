#Requires -Version 7.3
#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Gỡ dịch vụ Windows "TunnelSecurityBackend". Tệp chương trình, cấu hình và dữ liệu được giữ lại, muốn bỏ thì tự xóa.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$serviceName = 'TunnelSecurityBackend'

$service = Get-Service $serviceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host "Không có dịch vụ $serviceName."
    return
}

Stop-Service $serviceName
$service.WaitForStatus('Stopped', [timespan]::FromSeconds(60))
Remove-Service $serviceName
Write-Host "Đã gỡ dịch vụ $serviceName. Chương trình, cấu hình và dữ liệu còn nguyên trên máy."
