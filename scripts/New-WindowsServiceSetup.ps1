# Erstellt das Windows-Dienst-Setup mit Inno Setup und SHA-256-Pruefsumme.
# Verwendet die veroeffentlichte Anwendung fuer win-x64 (self-contained) und die Dateien
# aus installer-windows-service/.
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$OutputDirectory = '',
    [string]$IsccPath = '',
    [switch]$Build,
    [switch]$SkipFrontendBuild
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'release' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$utf8 = [System.Text.UTF8Encoding]::new($false)

# Liest die Anwendungsversion aus AssemblyInfo.cs, wenn keine Version uebergeben wurde.
function Get-PackageVersion {
    if ($Version) { return $Version }
    $source = [System.IO.File]::ReadAllText((Join-Path $root 'code/backend/WeVerein.Api/Properties/AssemblyInfo.cs'))
    if ($source -notmatch 'const string Version = "(\d+\.\d+\.\d+)"') {
        throw 'Versionsnummer nicht in AssemblyInfo.cs gefunden.'
    }
    return $Matches[1]
}

# Sucht ISCC.exe auf PATH oder unter den ueblichen Installationsordnern.
function Resolve-Iscc {
    if ($IsccPath) {
        if (-not (Test-Path -LiteralPath $IsccPath -PathType Leaf)) { throw "ISCC.exe nicht gefunden: $IsccPath" }
        return (Resolve-Path -LiteralPath $IsccPath).Path
    }
    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    foreach ($candidate in @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return $candidate }
    }
    throw 'ISCC.exe von Inno Setup 6 wurde nicht gefunden. Bitte Inno Setup installieren oder -IsccPath angeben.'
}

# Schreibt eine Paketpruefsumme neben die Setup-Datei.
function Write-Checksum([string]$FilePath) {
    $hash = (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$FilePath.sha256", "$hash  $(Split-Path -Leaf $FilePath)`n", $utf8)
}

$packageVersion = Get-PackageVersion
$iscc = Resolve-Iscc
$staging = Join-Path ([System.IO.Path]::GetTempPath()) ('weverein-windows-setup-' + [Guid]::NewGuid().ToString('N'))
$filesDirectory = Join-Path $staging 'files'
New-Item -ItemType Directory -Force -Path $staging, $filesDirectory | Out-Null
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
try {
    Write-Host "Veroeffentliche WeVerein $packageVersion fuer Windows x64 ..."
    $publishArguments = @(
        'publish', (Join-Path $root 'code/backend/WeVerein.Api/WeVerein.Api.csproj'),
        '--configuration', 'Release', '--runtime', 'win-x64', '--self-contained', 'true',
        '--output', $filesDirectory, '--nologo'
    )
    if ($SkipFrontendBuild) { $publishArguments += '-p:SkipFrontendBuild=true' }
    & dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish ist mit Exit-Code $LASTEXITCODE fehlgeschlagen." }

    Copy-Item -LiteralPath (Join-Path $root 'installer-windows-service/WeVerein.Service.ps1') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $root 'installer-windows-service/WeVerein.Service.Helpers.ps1') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $root 'installer-windows-service/WeVereinSetup.iss') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $root 'installer-windows-service/LIESMICH.md') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $staging 'LICENSE.txt') -Force

    $setupPath = Join-Path $OutputDirectory "WeVerein-Setup-$packageVersion.exe"
    Remove-Item -LiteralPath $setupPath, "$setupPath.sha256" -Force -ErrorAction SilentlyContinue
    & $iscc "/DAppVersion=$packageVersion" "/DBuildDir=$staging" "/O$OutputDirectory" (Join-Path $staging 'WeVereinSetup.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC.exe ist mit Exit-Code $LASTEXITCODE fehlgeschlagen." }
    if (-not (Test-Path -LiteralPath $setupPath -PathType Leaf)) {
        throw "Das Setup wurde nicht erstellt: $setupPath"
    }
    Write-Checksum $setupPath
    $sizeMb = [math]::Round((Get-Item -LiteralPath $setupPath).Length / 1MB, 1)
    Write-Host "Setup: $setupPath ($sizeMb MB)"
}
finally {
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
}
