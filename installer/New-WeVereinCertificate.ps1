# Erstellt ein selbstsigniertes TLS-Zertifikat und exportiert PFX- und CER-Datei fuer WeVerein.
# Meldungen verzichten auf Umlaute: Windows PowerShell 5.1 liest UTF-8 ohne BOM als Windows-1252.
[CmdletBinding()]
param(
    [string[]]$DnsName = @(),
    [string[]]$IpAddress = @(),
    [string]$PfxPath = 'C:\WeVerein\certs\site.pfx',
    [string]$CerPath = '',
    [int]$ValidYears = 1,
    [SecureString]$Password,
    [switch]$TrustOnThisComputer,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# Prueft Eingaben, Kennwort und Administratorrechte vor dem Erzeugen des Zertifikats.
function Assert-Input {
    if ($DnsName.Count -eq 0 -and $IpAddress.Count -eq 0) {
        throw 'Bitte mindestens einen DNS-Namen (-DnsName) oder eine IP-Adresse (-IpAddress) angeben.'
    }
    if ($ValidYears -lt 1) {
        throw 'ValidYears muss mindestens 1 sein.'
    }
    foreach ($name in $DnsName) {
        if ([string]::IsNullOrWhiteSpace($name)) {
            throw 'DNS-Name darf nicht leer sein.'
        }
    }
    foreach ($ip in $IpAddress) {
        $parsed = $null
        if (-not [System.Net.IPAddress]::TryParse($ip.Trim(), [ref]$parsed)) {
            throw "Ungueltige IP-Adresse: $ip"
        }
    }
    if ($TrustOnThisComputer) {
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        $principal = New-Object Security.Principal.WindowsPrincipal($identity)
        if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
            throw 'Fuer -TrustOnThisComputer muss die PowerShell als Administrator laufen.'
        }
    }
}

# Liest das PFX-Kennwort verdeckt ein, falls es nicht als Parameter uebergeben wurde.
function Read-PfxPassword {
    if ($Password) { return $Password }
    $prompt = Read-Host 'Kennwort fuer die PFX-Datei' -AsSecureString
    return $prompt
}

# Exportiert Zertifikat und privaten Schluessel als PFX sowie das oeffentliche Zertifikat als CER.
function Export-CertificateFiles([Security.Cryptography.X509Certificates.X509Certificate2]$certificate, [SecureString]$pfxPassword) {
    $pfxDirectory = Split-Path -Parent $PfxPath
    if ($pfxDirectory) {
        New-Item -ItemType Directory -Path $pfxDirectory -Force | Out-Null
    }
    $cerDirectory = Split-Path -Parent $CerPath
    if ($cerDirectory) {
        New-Item -ItemType Directory -Path $cerDirectory -Force | Out-Null
    }
    if (Test-Path -LiteralPath $PfxPath) { Remove-Item -LiteralPath $PfxPath -Force }
    if (Test-Path -LiteralPath $CerPath) { Remove-Item -LiteralPath $CerPath -Force }
    Export-PfxCertificate -Cert $certificate -FilePath $PfxPath -Password $pfxPassword | Out-Null
    Export-Certificate -Cert $certificate -FilePath $CerPath -Type CERT | Out-Null
}

Assert-Input

$PfxPath = [System.IO.Path]::GetFullPath($PfxPath)
if ([string]::IsNullOrWhiteSpace($CerPath)) {
    $CerPath = [System.IO.Path]::ChangeExtension($PfxPath, '.cer')
}
$CerPath = [System.IO.Path]::GetFullPath($CerPath)

foreach ($file in @($PfxPath, $CerPath)) {
    if ((Test-Path -LiteralPath $file) -and -not $Force) {
        throw "Datei existiert bereits: $file. Mit -Force ueberschreiben."
    }
}

$Password = Read-PfxPassword
if (-not $Password -or $Password.Length -eq 0) {
    throw 'Das Zertifikatskennwort darf nicht leer sein.'
}

$subjectName = if ($DnsName.Count -gt 0) { $DnsName[0].Trim() } else { $IpAddress[0].Trim() }
$sanParts = @()
foreach ($name in $DnsName) { $sanParts += "DNS=$($name.Trim())" }
foreach ($ip in $IpAddress) { $sanParts += "IPAddress=$($ip.Trim())" }
$san = $sanParts -join '&'

$certificate = New-SelfSignedCertificate `
    -Type SSLServerAuthentication `
    -Subject "CN=$subjectName" `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -KeyExportPolicy Exportable `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -NotAfter (Get-Date).AddYears($ValidYears) `
    -TextExtension @("2.5.29.17={text}$san")

if (-not $certificate.HasPrivateKey) {
    throw 'Das erzeugte Zertifikat enthaelt keinen privaten Schluessel.'
}

Export-CertificateFiles $certificate $Password

if ($TrustOnThisComputer) {
    Import-Certificate -FilePath $CerPath -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null
}

Write-Host "Zertifikat erstellt: $($certificate.Thumbprint)"
Write-Host "PFX-Datei: $PfxPath"
Write-Host "CER-Datei: $CerPath"
if ($TrustOnThisComputer) {
    Write-Host 'Das Zertifikat wurde auf diesem Rechner als vertrauenswuerdig eingetragen.'
} else {
    Write-Host 'Auf anderen Rechnern die CER-Datei als vertrauenswuerdige Stammzertifizierungsstelle importieren.'
}
Write-Host 'Im Installer die PFX-Datei und das Kennwort angeben.'
