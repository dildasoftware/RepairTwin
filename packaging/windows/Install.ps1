<#
.SYNOPSIS
    RepairTwin'i yalnız bu Windows kullanıcısı için kurar. Yönetici izni gerekmez, sistem ayarı değiştirilmez.

.DESCRIPTION
    Uygulamayı %LOCALAPPDATA%\Programs\RepairTwin klasörüne kopyalar ve Başlat menüsüne (isteğe bağlı masaüstüne)
    kısayol ekler. Veriler ayrı tutulur (%LOCALAPPDATA%\RepairTwin); yeniden kurulumda silinmez.
#>
[CmdletBinding()]
param(
    [switch]$MasaustuKisayolu
)

$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'uygulama'
$exeName = 'RepairTwin.Desktop.exe'
if (-not (Test-Path (Join-Path $source $exeName))) {
    throw "Paket eksik: $source içinde $exeName bulunamadı."
}

$target = Join-Path $env:LOCALAPPDATA 'Programs\RepairTwin'
if (Get-Process -Name 'RepairTwin.Desktop' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$target*" }) {
    throw 'RepairTwin açık. Kapatıp kurulumu yeniden çalıştırın.'
}

# Önce geçici klasöre kopyalanır; kopyalama tamamlanınca eski sürümün yerine geçer.
$staging = "$target.yeni"
if (Test-Path $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
Copy-Item -LiteralPath $source -Destination $staging -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Uninstall.ps1') -Destination $staging
if (Test-Path (Join-Path $PSScriptRoot 'surum.txt')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'surum.txt') -Destination $staging
}
if (Test-Path $target) {
    Remove-Item -LiteralPath $target -Recurse -Force
}
Move-Item -LiteralPath $staging -Destination $target

$shell = New-Object -ComObject WScript.Shell
function New-Shortcut([string]$path, [string]$arguments, [string]$description) {
    $link = $shell.CreateShortcut($path)
    $link.TargetPath = Join-Path $target $exeName
    $link.Arguments = $arguments
    $link.WorkingDirectory = $target
    $link.Description = $description
    $link.Save()
}

$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'RepairTwin'
New-Item -ItemType Directory -Path $menu -Force | Out-Null
New-Shortcut (Join-Path $menu 'RepairTwin.lnk') '' 'RepairTwin teknik servis (yerel SQLite)'
New-Shortcut (Join-Path $menu 'RepairTwin merkezî pilot.lnk') '--central-demo' 'RepairTwin merkezî pilot (API ve PostgreSQL gerekir)'
if ($MasaustuKisayolu) {
    New-Shortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) 'RepairTwin.lnk') '' 'RepairTwin teknik servis'
}

Write-Host "RepairTwin kuruldu: $target"
Write-Host 'Başlat menüsü > RepairTwin ile açabilirsiniz. Kaldırmak için kurulum klasöründeki Uninstall.ps1 dosyasını çalıştırın.'
