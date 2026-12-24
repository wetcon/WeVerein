# Erstellt das Offline-Paket mit beiden Images und SHA-256-Prüfsumme.
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$ImagePrefix = 'ghcr.io/wetcon',
    [string]$OutputDirectory = '',
    [switch]$Build
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'release' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$utf8 = [System.Text.UTF8Encoding]::new($false)

# Fuehrt einen Docker-Befehl aus und meldet Fehler als Ausnahme.
function Invoke-Docker([string[]]$Arguments) {
    & docker @Arguments
    if ($LASTEXITCODE -ne 0) { throw "docker $($Arguments[0]) ist mit Exit-Code $LASTEXITCODE fehlgeschlagen." }
}

# Packt einen Paketordner als ZIP-Datei und legt die SHA-256-Pruefsumme daneben.
function New-Package([string]$Directory) {
    $zip = "$Directory.zip"
    Remove-Item -LiteralPath $zip, "$zip.sha256" -Force -ErrorAction SilentlyContinue
    [System.IO.Compression.ZipFile]::CreateFromDirectory($Directory, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$zip.sha256", "$hash  $(Split-Path -Leaf $zip)`n", $utf8)
    Write-Host "Paket: $zip ($([math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)) MB)"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
if (-not $Version) {
    $source = [System.IO.File]::ReadAllText((Join-Path $root 'code/backend/WeVerein.Api/Properties/AssemblyInfo.cs'))
    if ($source -notmatch 'const string Version = "(\d+\.\d+\.\d+)"') { throw 'Versionsnummer nicht in AssemblyInfo.cs gefunden.' }
    $Version = $Matches[1]
}
$images = @("$ImagePrefix/weverein-api:$Version", "$ImagePrefix/weverein-web:$Version")
if ($Build) {
    Invoke-Docker @('build', '-f', (Join-Path $root 'code/backend/WeVerein.Api/Dockerfile'), '-t', $images[0], $root)
    Invoke-Docker @('build', '-f', (Join-Path $root 'code/frontend/Dockerfile'), '-t', $images[1], $root)
}

$offline = Join-Path $OutputDirectory "WeVerein-Installer-$Version-Offline"
Remove-Item -LiteralPath $offline -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $offline | Out-Null
Get-ChildItem -LiteralPath (Join-Path $root 'installer') -Force | Copy-Item -Destination $offline -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $offline 'LICENSE.txt')
[System.IO.File]::WriteAllText((Join-Path $offline 'VERSION'), "$Version`n", $utf8)
$template = Join-Path $offline '.env.example'
$text = [System.IO.File]::ReadAllText($template) -replace '(?m)^WEVEREIN_VERSION=[^\r\n]*', "WEVEREIN_VERSION=$Version"
[System.IO.File]::WriteAllText($template, $text, $utf8)
$imageDirectory = Join-Path $offline 'images'
New-Item -ItemType Directory -Force -Path $imageDirectory | Out-Null
Invoke-Docker (@('save', '-o', (Join-Path $imageDirectory "weverein-$Version.tar")) + $images)
New-Package $offline
