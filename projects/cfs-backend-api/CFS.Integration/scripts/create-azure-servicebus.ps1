param(
  [string]$ResourceGroup = "rg-cfs-dev",
  [string]$Location = "centralindia",
  [string]$NamespaceName = "sb-cfs-dev-ci-01"
)

$ErrorActionPreference = "Stop"

az servicebus namespace create `
  --resource-group $ResourceGroup `
  --name $NamespaceName `
  --location $Location `
  --sku Standard `
  --only-show-errors | Out-Null

az servicebus topic create `
  --resource-group $ResourceGroup `
  --namespace-name $NamespaceName `
  --name cfs-business-events `
  --enable-partitioning true `
  --only-show-errors | Out-Null

az servicebus topic subscription create `
  --resource-group $ResourceGroup `
  --namespace-name $NamespaceName `
  --topic-name cfs-business-events `
  --name integration-webhooks `
  --max-delivery-count 10 `
  --lock-duration PT1M `
  --only-show-errors | Out-Null

foreach ($queue in @("gate-commands","yard-commands")) {
  az servicebus queue create `
    --resource-group $ResourceGroup `
    --namespace-name $NamespaceName `
    --name $queue `
    --max-delivery-count 10 `
    --lock-duration PT1M `
    --enable-dead-lettering-on-message-expiration true `
    --only-show-errors | Out-Null
}

Write-Host "Service Bus created."
Write-Host "For DEV connection-string deployment, create a scoped authorization rule and store its value only in Kubernetes Secret."
Write-Host "For production, prefer AKS Workload Identity + Azure Service Bus Data Sender/Receiver roles."
