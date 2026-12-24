<#
.SYNOPSIS
Startet das Frontend im Debug-Modus mit dem Vite-Entwicklungsserver.

.DESCRIPTION
Wechselt in das Verzeichnis code/frontend, installiert bei Bedarf die npm-Pakete mit
"npm ci" und startet anschließend "npm run dev". Anfragen an /api werden über den
Vite-Proxy an die angegebene Backend-Adresse weitergeleitet.

.PARAMETER ApiProxyTarget
Zieladresse des Backends für den /api-Proxy. Standard: http://localhost:5246.

.PARAMETER Port
Port des Vite-Entwicklungsservers. Standard: 5173.

.EXAMPLE
.\Start-Npm-Debug.ps1
.\Start-Npm-Debug.ps1 -Port 5180 -ApiProxyTarget "http://localhost:6000"
#>
param(
    [string]$ApiProxyTarget = "http://localhost:5246",
    [int]$Port = 5253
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

    $env:VITE_API_PROXY_TARGET = $ApiProxyTarget
    Write-Host "Frontend startet im Debug-Modus auf http://localhost:$Port (API-Proxy: $ApiProxyTarget)"
    & npm run dev -- --host localhost --port $Port --strictPort
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
