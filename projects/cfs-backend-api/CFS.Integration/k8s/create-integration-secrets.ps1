param(
  [Parameter(Mandatory=$true)][string]$PostgresConnectionString,
  [Parameter(Mandatory=$true)][string]$ServiceBusConnectionString,
  [Parameter(Mandatory=$true)][string]$PartnerApiKey,
  [Parameter(Mandatory=$true)][string]$WebhookSecret,
  [string]$Namespace = "cfs",
  [string]$JwtPublicKeyPath = ".\jwt-public.pem"
)

$ErrorActionPreference = "Stop"

kubectl create secret generic cfs-integration-secrets `
  -n $Namespace `
  --from-literal="ConnectionStrings__Postgres=$PostgresConnectionString" `
  --from-literal="ServiceBus__ConnectionString=$ServiceBusConnectionString" `
  --from-literal="PartnerBootstrap__ApiKey=$PartnerApiKey" `
  --from-literal="IntegrationSecrets__SarveshwarWebhookSecret=$WebhookSecret" `
  --dry-run=client -o yaml | kubectl apply -f -

kubectl create secret generic cfs-integration-jwt-public `
  -n $Namespace `
  --from-file="jwt-public.pem=$JwtPublicKeyPath" `
  --dry-run=client -o yaml | kubectl apply -f -

Write-Host "Integration Kubernetes secrets created/updated."
