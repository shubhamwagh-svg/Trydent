param(
    [string]$Root = "."
)

$ErrorActionPreference = "Stop"

$privateNamedFiles = Get-ChildItem -Path $Root -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match "private.*\.pem$|.*private.*\.pem$" }

if ($privateNamedFiles) {
    $paths = ($privateNamedFiles | ForEach-Object FullName) -join [Environment]::NewLine
    throw "Private-key-like PEM filenames were found:`n$paths"
}

$pemFiles = Get-ChildItem -Path $Root -Recurse -File -Filter "*.pem" -ErrorAction SilentlyContinue
foreach ($file in $pemFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw
    if ($content -match "BEGIN .*PRIVATE KEY") {
        throw "Private key material detected in $($file.FullName)"
    }
}

Write-Host "OK: no private PEM key material found under $Root"
