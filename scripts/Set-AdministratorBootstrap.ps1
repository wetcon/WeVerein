$organizationName = (Read-Host -Prompt 'Vereinsname').Trim()
if ([string]::IsNullOrWhiteSpace($organizationName)) {
    throw 'Der Vereinsname darf nicht leer sein.'
}

$administratorEmail = (Read-Host -Prompt 'Administrator-Login-E-Mail').Trim()
try {
    $parsedEmail = [System.Net.Mail.MailAddress]::new($administratorEmail)
}
catch [FormatException] {
    throw 'Bitte eine gueltige Administrator-E-Mail-Adresse eingeben.'
}
if ($parsedEmail.Address -cne $administratorEmail) {
    throw 'Bitte eine gueltige Administrator-E-Mail-Adresse eingeben.'
}

$securePassword = $null
$passwordConfirmation = $null
$passwordPointer = [IntPtr]::Zero
$confirmationPointer = [IntPtr]::Zero
$password = $null
$confirmedPassword = $null

try {
    $securePassword = Read-Host -Prompt 'Administrator-Passwort (mind. 12 Zeichen)' -AsSecureString
    $passwordConfirmation = Read-Host -Prompt 'Administrator-Passwort wiederholen' -AsSecureString
    if ($null -eq $securePassword -or $securePassword.Length -lt 12) {
        throw 'Das Administrator-Passwort muss mindestens 12 Zeichen lang sein.'
    }

    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $confirmationPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($passwordConfirmation)
    $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    $confirmedPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($confirmationPointer)

    if ($password -cne $confirmedPassword) {
        throw 'Die Administrator-Passwoerter stimmen nicht ueberein.'
    }

    $hasUppercase = $false
    $hasLowercase = $false
    $hasDigit = $false
    $hasNonAlphanumeric = $false
    foreach ($character in $password.ToCharArray()) {
        if ([char]::IsUpper($character)) { $hasUppercase = $true }
        if ([char]::IsLower($character)) { $hasLowercase = $true }
        if ([char]::IsDigit($character)) { $hasDigit = $true }
        if (-not [char]::IsLetterOrDigit($character)) { $hasNonAlphanumeric = $true }
    }
    if (-not $hasUppercase -or -not $hasLowercase -or -not $hasDigit -or -not $hasNonAlphanumeric) {
        throw 'Das Passwort benoetigt Gross- und Kleinbuchstaben, eine Zahl und ein Sonderzeichen.'
    }

    $env:Bootstrap__OrganizationName = $organizationName
    $env:Bootstrap__AdministratorEmail = $administratorEmail
    $env:Bootstrap__AdministratorPassword = $password
    $env:Database__ApplyMigrationsOnStartup = 'true'
    Write-Host 'Bootstrap-Zugangsdaten fuer den Erststart gesetzt (nur in dieser PowerShell-Sitzung).'
    Write-Host 'Starte jetzt das Backend. Das Administratorkonto wird nur erstellt, wenn noch kein Konto existiert.'
}
finally {
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    if ($confirmationPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($confirmationPointer)
    }
    if ($null -ne $securePassword) {
        $securePassword.Dispose()
    }
    if ($null -ne $passwordConfirmation) {
        $passwordConfirmation.Dispose()
    }
    $password = $null
    $confirmedPassword = $null
}
