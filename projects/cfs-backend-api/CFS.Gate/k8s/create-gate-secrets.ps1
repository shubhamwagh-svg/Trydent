param(
    [Parameter(Mandatory = $true)]
    [string]$AdminPublicKeyPath,

    [string]$Namespace = "cfs"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $AdminPublicKeyPath -PathType Leaf)) {
    throw "Admin public key file was not found: $AdminPublicKeyPath"
}

$dbConnectionString = $env:CFS_GATE_POSTGRES_CONNECTION_STRING
$blobConnectionString = $env:CFS_GATE_AZURE_BLOB_CONNECTION_STRING

if ([string]::IsNullOrWhiteSpace($dbConnectionString)) {
    throw "Set CFS_GATE_POSTGRES_CONNECTION_STRING in the current PowerShell session before running this script."
}

if ([string]::IsNullOrWhiteSpace($blobConnectionString)) {
    throw "Set CFS_GATE_AZURE_BLOB_CONNECTION_STRING in the current PowerShell session before running this script."
}

Write-Host "Applying cfs-gate-secrets in namespace '$Namespace'..."
$genericSecretYaml = kubectl create secret generic cfs-gate-secrets `
    --namespace $Namespace `
    --from-literal="ConnectionStrings__Postgres=$dbConnectionString" `
    --from-literal="AzureBlob__ConnectionString=$blobConnectionString" `
    --dry-run=client `
    -o yaml

if ($LASTEXITCODE -ne 0) {
    throw "kubectl failed while generating cfs-gate-secrets."
}

$genericSecretYaml | kubectl apply -f -
if ($LASTEXITCODE -ne 0) {
    throw "kubectl failed while applying cfs-gate-secrets."
}

Write-Host "Applying cfs-gate-jwt-public in namespace '$Namespace'..."
$jwtSecretYaml = kubectl create secret generic cfs-gate-jwt-public `
    --namespace $Namespace `
    --from-file="cfs-admin-rsa-1-public.pem=$AdminPublicKeyPath" `
    --dry-run=client `
    -o yaml

if ($LASTEXITCODE -ne 0) {
    throw "kubectl failed while generating cfs-gate-jwt-public."
}

$jwtSecretYaml | kubectl apply -f -
if ($LASTEXITCODE -ne 0) {
    throw "kubectl failed while applying cfs-gate-jwt-public."
}

# Reduce accidental persistence in the current shell after successful creation.
Remove-Item Env:CFS_GATE_POSTGRES_CONNECTION_STRING -ErrorAction SilentlyContinue
Remove-Item Env:CFS_GATE_AZURE_BLOB_CONNECTION_STRING -ErrorAction SilentlyContinue

Write-Host "Gate Kubernetes secrets applied successfully. Secret values were not written to files."
