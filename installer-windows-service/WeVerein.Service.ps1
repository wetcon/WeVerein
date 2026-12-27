# Fuehrt eine Aktion des Windows-Dienst-Setups aus. Die Parameter werden als JSON-Datei
# uebergeben und nach dem Lauf entfernt, damit Kennwoerter nicht zurueckbleiben.
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Validate', 'Install', 'PrepareUpgrade', 'CompleteUpgrade', 'RollbackUpgrade', 'ChangeCertificate', 'Uninstall')]
    [string]$Action,
    [Parameter(Mandatory = $true)]
    [string]$ParametersFile,
    [string]$ResultFile = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WeVerein.Service.Helpers.ps1')

# Schreibt eine Fehlermeldung fuer das Setup in die Ergebnismarke.
function Set-ResultMessage([string]$Message) {
    if ([string]::IsNullOrWhiteSpace($ResultFile)) { return }
    try { Write-TextFile $ResultFile $Message } catch { }
}

try {
    $parameters = Read-JsonFile $ParametersFile
    Invoke-WeVereinSetupAction -Action $Action -Parameters $parameters
    exit 0
}
catch {
    $message = $_.Exception.Message
    Set-ResultMessage $message
    Write-Host "[WeVerein] Fehler: $message"
    exit 1
}
finally {
    if (Test-Path -LiteralPath $ParametersFile) {
        Remove-Item -LiteralPath $ParametersFile -Force -ErrorAction SilentlyContinue
    }
}
