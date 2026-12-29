param(
  [string]$ResourceGroup = "rg-cfs-dev",
  [string]$NamespaceName = "sb-cfs-dev-ci-01",
  [string]$RuleName = "cfs-integration-dev"
)

$ErrorActionPreference = "Stop"

$existing = az servicebus namespace authorization-rule list `
  --resource-group $ResourceGroup `
  --namespace-name $NamespaceName `
  --query "[?name=='$RuleName'].name | [0]" -o tsv

if ([string]::IsNullOrWhiteSpace($existing)) {
  az servicebus namespace authorization-rule create `
    --resource-group $ResourceGroup `
    --namespace-name $NamespaceName `
    --name $RuleName `
    --rights Listen Send `
    --only-show-errors | Out-Null
}

Write-Host "Retrieve the connection string only when creating the Kubernetes Secret."
Write-Host "Do not commit it to Git or appsettings."
az servicebus namespace authorization-rule keys list `
  --resource-group $ResourceGroup `
  --namespace-name $NamespaceName `
  --name $RuleName `
  --query primaryConnectionString `
  -o tsv
