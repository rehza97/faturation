<#
Builds the installer: dist\FacturationSetup-<version>.exe. The version is in Directory.Build.props.

    installer\build.ps1 -ServerAddress https://shop.example.com -ServerPublicKey <key>

The key is what https://<server>/api/v1/updates/public-key answers. A release for shops needs both: with the key built in, only that server
can give licences and updates to the program. Without them the build is for tests.

Add -SupportContact "Name, 05 55 00 00 00" to say in the program who to call when something is wrong.

Add -InspectorPassword "..." (at least 12 characters) to open the read-only account of the tax inspector in every new shop (docs/adr/0034).
Only its hash goes into the program. Without it that account is made switched off. Never write the password in a file that git keeps.

    installer\build.ps1 -TesterDays 90

makes FacturationSetup-<version>-testeurs.exe: it needs no key and no server, says "Version de test", and stops selling after that many days.
#>
param([string]$ServerAddress = '', [string]$ServerPublicKey = '', [string]$SupportContact = '', [string]$InspectorPassword = '', [ValidateRange(0, 365)][int]$TesterDays = 0)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
if ($ServerAddress -and $ServerAddress -notmatch '^https://[^"''\s]+$') { throw 'The server address must start with https://' }
if ($ServerPublicKey -and $ServerPublicKey -notmatch '^[A-Za-z0-9+/]{43}=$') { throw 'The server key must be 44 characters of base64' }
if ($SupportContact -match '[;"]') { throw 'The support contact may not hold ; or "' }
if ($InspectorPassword -and $InspectorPassword.Length -lt 12) { throw 'The password of the inspector needs at least 12 characters' }
if ([bool]$ServerAddress -ne [bool]$ServerPublicKey) { Write-Warning 'Only one of the two was given: do not give this build to a shop.' }

$testersUntil = if ($TesterDays) { [DateTime]::UtcNow.Date.AddDays($TesterDays).ToString('yyyy-MM-dd') } else { '' }
$suffix = if ($TesterDays) { '-testeurs' } else { '' }

# The form that PasswordHasher stores and checks.
$inspectorHash = ''
if ($InspectorPassword) {
    $rounds = 100000
    $salt = New-Object byte[] 16
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($salt)
    $random.Dispose()
    $derive = New-Object Security.Cryptography.Rfc2898DeriveBytes ([Text.Encoding]::UTF8.GetBytes($InspectorPassword)), $salt, $rounds, ([Security.Cryptography.HashAlgorithmName]::SHA256)
    $inspectorHash = 'pbkdf2-sha256', $rounds, [Convert]::ToBase64String($salt), [Convert]::ToBase64String($derive.GetBytes(32)) -join '$'
    $derive.Dispose()
}

foreach ($project in 'Facturation.Service', 'Facturation.App') {
    dotnet build "$repo\src\$project" -c Release -nologo -v q "-p:ServerPublicKey=$ServerPublicKey" "-p:TestersUntil=$testersUntil" "-p:SupportContact=$($SupportContact.Replace(',', '%2C'))" "-p:InspectorHash=$inspectorHash"
    if ($LASTEXITCODE) { throw "$project was not built" }
}

$compiler = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 is not installed' }
& $compiler /Q "/DServerAddress=$ServerAddress" "/DSuffix=$suffix" "$repo\installer\facturation.iss"
if ($LASTEXITCODE) { throw 'The installer was not built' }
Get-ChildItem "$repo\dist\FacturationSetup-*.exe" | Sort-Object LastWriteTime | Select-Object -Last 1
