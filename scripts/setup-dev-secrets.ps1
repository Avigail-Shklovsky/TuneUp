# One-time local setup of the API's development secrets (.NET user-secrets).
# - Jwt:SigningKey      generated randomly if missing
# - Spotify:ClientId    asked for if missing
# - Spotify:ClientSecret asked for if missing (input is masked)
# Values are never printed. Safe to run again: existing values are kept.
#
# Usage (from anywhere):
#   powershell -ExecutionPolicy Bypass -File scripts/setup-dev-secrets.ps1

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\TuneUp.Api'

function Get-SecretKeys {
    # `dotnet user-secrets list` prints "Key = Value"; keep only the keys.
    $lines = dotnet user-secrets list --project $project 2>$null
    if ($LASTEXITCODE -ne 0) { return @() }
    return @($lines | Where-Object { $_ -match ' = ' } | ForEach-Object { ($_ -split ' = ', 2)[0].Trim() })
}

function Set-Secret([string] $key, [string] $value) {
    # dotnet echoes the value, so its output is discarded.
    dotnet user-secrets set $key $value --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Failed to save $key." }
    Write-Host "  saved   $key" -ForegroundColor Green
}

$existing = Get-SecretKeys
Write-Host 'TuneUp development secrets:'

if ($existing -contains 'Jwt:SigningKey') {
    Write-Host '  exists  Jwt:SigningKey'
} else {
    $bytes = New-Object byte[] 48
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    Set-Secret 'Jwt:SigningKey' ([Convert]::ToBase64String($bytes))
}

if ($existing -contains 'Spotify:ClientId') {
    Write-Host '  exists  Spotify:ClientId'
} else {
    $clientId = Read-Host 'Spotify Client ID'
    if ([string]::IsNullOrWhiteSpace($clientId)) { throw 'Spotify Client ID is required.' }
    Set-Secret 'Spotify:ClientId' $clientId.Trim()
}

if ($existing -contains 'Spotify:ClientSecret') {
    Write-Host '  exists  Spotify:ClientSecret'
} else {
    $secure = Read-Host 'Spotify Client Secret (hidden)' -AsSecureString
    $clientSecret = [Runtime.InteropServices.Marshal]::PtrToStringBSTR(
        [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    if ([string]::IsNullOrWhiteSpace($clientSecret)) { throw 'Spotify Client Secret is required.' }
    Set-Secret 'Spotify:ClientSecret' $clientSecret.Trim()
}

Write-Host 'Done.' -ForegroundColor Green
