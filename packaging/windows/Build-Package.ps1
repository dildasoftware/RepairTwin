<#
.SYNOPSIS
    RepairTwin masaüstü uygulaması için kişisel kurulum paketi üretir (yalnız bu bilgisayarda kullanım için).

.DESCRIPTION
    Uygulamayı .NET çalışma zamanıyla birlikte (self-contained, win-x64) yayınlar, kurulum ve kaldırma betiklerini
    ekler ve zip dosyasını varsayılan olarak %LOCALAPPDATA%\RepairTwin-kurulum-paketi klasörüne yazar. Bu klasör
    OneDrive gibi eşitlenen klasörlerin dışındadır; deneme dosyaları içeren paket buluta kopyalanmaz.

    UYARI: Paket DevExpress deneme sürümü dosyalarını içerir. Deneme lisansıyla dağıtım yasaktır; paketi GitHub'a
    koymayın, kimseyle paylaşmayın. Pakette parola, lisans anahtarı veya gerçek müşteri verisi yoktur.
    Ek araç kurulmaz; yalnız .NET SDK kullanılır.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'RepairTwin-kurulum-paketi')
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repo 'src\RepairTwin.Desktop\RepairTwin.Desktop.csproj'
$outRoot = [IO.Path]::GetFullPath($OutputDirectory)
if ($env:OneDrive -and $outRoot.StartsWith([IO.Path]::GetFullPath($env:OneDrive), [StringComparison]::OrdinalIgnoreCase)) {
    throw "Çıktı klasörü OneDrive içinde ($outRoot). Paket buluta eşitlenmesin diye OneDrive dışında bir klasör seçin."
}
$stage = Join-Path $outRoot 'RepairTwin'
$app = Join-Path $stage 'uygulama'

$commit = (git -C $repo rev-parse --short HEAD).Trim()
$dirty = git -C $repo status --porcelain --untracked-files=no
if ($dirty) {
    throw 'Depoda kaydedilmemiş değişiklik var. Paket yalnız kaydedilmiş koddan üretilir.'
}

if (Test-Path $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
New-Item -ItemType Directory -Path $app -Force | Out-Null

dotnet publish $project -c $Configuration -r win-x64 --self-contained true -p:PublishReadyToRun=false -o $app --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish başarısız oldu (çıkış kodu $LASTEXITCODE)."
}

# Lisans ve gizli bilgi taşıyabilecek dosyalar pakete girmez.
$forbidden = Get-ChildItem -LiteralPath $app -Recurse -File |
    Where-Object { $_.Name -match '(?i)(licen[cs]e.*\.txt|\.pfx|\.p12|\.key|appsettings\..*\.json|\.sqlite|\.db)$' }
if ($forbidden) {
    throw ('Pakete girmemesi gereken dosya bulundu: ' + ($forbidden.FullName -join ', '))
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Uninstall.ps1') -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'KURULUM.txt') -Destination $stage
Set-Content -LiteralPath (Join-Path $stage 'surum.txt') -Value "RepairTwin $commit · $(Get-Date -Format 'yyyy-MM-dd HH:mm')" -Encoding utf8

$zip = Join-Path $outRoot "RepairTwin-kurulum-$commit.zip"
if (Test-Path $zip) {
    Remove-Item -LiteralPath $zip -Force
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Paket hazır: $zip ($size MB). Yalnız bu bilgisayarda kullanın; paylaşmayın."
