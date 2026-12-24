<#
.SYNOPSIS
Startet das Frontend im Release-Modus mit Produktions-Build und Vorschau-Server.

.DESCRIPTION
Wechselt in das Verzeichnis code/frontend, installiert bei Bedarf die npm-Pakete mit
"npm ci", erstellt den Produktions-Build mit "npm run build" und startet anschließend
den Vite-Vorschau-Server mit "npm run preview". Der Vorschau-Server liefert den Ordner
dist aus und leitet Anfragen an /api über den Vite-Proxy an die angegebene
Backend-Adresse weiter.

.PARAMETER ApiProxyTarget
Zieladresse des Backends für den /api-Proxy. Standard: http://localhost:5246.

.PARAMETER Port
Port des Vorschau-Servers. Standard: 4173.

.EXAMPLE
.\Start-Npm-Release.ps1
.\Start-Npm-Release.ps1 -Port 4180 -ApiProxyTarget "http://localhost:6000"
#>
param(
    [string]$ApiProxyTarget = "http://localhost:5246",
    [int]$Port = 4173
)

$ErrorActionPreference = "Stop"

$frontendDirectory = Join-Path $PSScriptRoot "code\frontend"
if (-not (Test-Path -LiteralPath $frontendDirectory -PathType Container)) {
    throw "Frontend-Verzeichnis nicht gefunden: $frontendDirectory"
}
if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
    throw "npm wurde nicht gefunden. Bitte Node.js installieren."
}

Push-Location $frontendDirectory
try {
    if (-not (Test-Path -LiteralPath (Join-Path $frontendDirectory "node_modules") -PathType Container)) {
        Write-Host "npm-Pakete werden installiert..."
        & npm ci
        if ($LASTEXITCODE -ne 0) {
            exit $LASTEXITCODE
        }
    }

    Write-Host "Produktions-Build wird erstellt..."
    & npm run build
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $env:VITE_API_PROXY_TARGET = $ApiProxyTarget
    Write-Host "Frontend startet im Release-Modus auf http://localhost:$Port (API-Proxy: $ApiProxyTarget)"
    & npm run preview -- --host localhost --port $Port --strictPort
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
