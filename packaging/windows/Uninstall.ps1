<#
.SYNOPSIS
    Bu kullanıcı için kurulan RepairTwin'i kaldırır.

.DESCRIPTION
    Uygulama klasörünü ve kısayolları siler. Veriler (%LOCALAPPDATA%\RepairTwin) varsayılan olarak korunur;
    yalnız -VerileriDeSil verilirse ve onaylanırsa silinir.
#>
[CmdletBinding()]
param(
    [switch]$VerileriDeSil
)

$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\RepairTwin'
if (Get-Process -Name 'RepairTwin.Desktop' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$target*" }) {
    throw 'RepairTwin açık. Kapatıp yeniden deneyin.'
}

$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'RepairTwin'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'RepairTwin.lnk'
foreach ($path in @($menu, $desktop)) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}

# Betik kurulum klasörünün içinden çalışıyor olabilir; klasörü en son siler.
if (Test-Path -LiteralPath $target) {
    Set-Location $env:TEMP
    Remove-Item -LiteralPath $target -Recurse -Force
}

$data = Join-Path $env:LOCALAPPDATA 'RepairTwin'
if ($VerileriDeSil -and (Test-Path -LiteralPath $data)) {
    $answer = Read-Host "Bütün yerel RepairTwin verileri ($data) kalıcı olarak silinsin mi? Evet için E yazın"
    if ($answer -ceq 'E') {
        Remove-Item -LiteralPath $data -Recurse -Force
        Write-Host 'Veriler silindi.'
    }
    else {
        Write-Host 'Veriler korundu.'
    }
}

Write-Host 'RepairTwin kaldırıldı.'
