param(
    [Parameter(Mandatory = $true)]
    [string]$AdminPublicKeyPath,

    [string]$Destination = "src/CFS.Alerts.Api/keys/dev-public.pem"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $AdminPublicKeyPath)) {
    throw "Admin public key not found: $AdminPublicKeyPath"
}

$pem = Get-Content -LiteralPath $AdminPublicKeyPath -Raw

if ($pem -match "PRIVATE KEY") {
    throw "Refusing to copy a private key. CFS.Alerts accepts the CFS.Admin PUBLIC key only."
}

if ($pem -notmatch "BEGIN (RSA )?PUBLIC KEY") {
    throw "The supplied file does not look like a PEM public key."
}

$destinationPath = Join-Path $PSScriptRoot "..\$Destination"
$destinationDirectory = Split-Path -Parent $destinationPath
New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
Copy-Item -LiteralPath $AdminPublicKeyPath -Destination $destinationPath -Force

Write-Host "Copied CFS.Admin public key to $destinationPath"
Write-Host "No private key was copied."
