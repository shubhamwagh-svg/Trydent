param(
    [Parameter(Mandatory = $true)]
    [string]$GitHubOwner,

    [Parameter(Mandatory = $true)]
    [string]$GitHubRepository
)

$ErrorActionPreference = "Stop"

$SubscriptionId = "5948b499-8ee5-4ab0-8b56-00c9ab800134"
$ResourceGroup = "rg-cfs-dev"
$Location = "centralindia"
$IdentityName = "id-gha-cfs-dev"
$AcrName = "cfsdevacr"
$AksName = "aks-cfs-dev"
$GitHubEnvironment = "development"

Write-Host "Setting Azure subscription..."
az account set --subscription $SubscriptionId

Write-Host "Creating/reusing user-assigned managed identity '$IdentityName'..."
$identityExists = az identity show `
    --resource-group $ResourceGroup `
    --name $IdentityName `
    --query id `
    -o tsv 2>$null

if (-not $identityExists) {
    az identity create `
        --resource-group $ResourceGroup `
        --name $IdentityName `
        --location $Location `
        --only-show-errors | Out-Null
}

$ClientId = az identity show `
    --resource-group $ResourceGroup `
    --name $IdentityName `
    --query clientId `
    -o tsv

$PrincipalId = az identity show `
    --resource-group $ResourceGroup `
    --name $IdentityName `
    --query principalId `
    -o tsv

$TenantId = az account show --query tenantId -o tsv

$AcrId = az acr show `
    --resource-group $ResourceGroup `
    --name $AcrName `
    --query id `
    -o tsv

$AksId = az aks show `
    --resource-group $ResourceGroup `
    --name $AksName `
    --query id `
    -o tsv

function Ensure-RoleAssignment {
    param(
        [string]$Role,
        [string]$Scope
    )

    $existing = az role assignment list `
        --assignee-object-id $PrincipalId `
        --scope $Scope `
        --query "[?roleDefinitionName=='$Role'].id | [0]" `
        -o tsv

    if (-not $existing) {
        Write-Host "Assigning '$Role'..."
        az role assignment create `
            --assignee-object-id $PrincipalId `
            --assignee-principal-type ServicePrincipal `
            --role $Role `
            --scope $Scope `
            --only-show-errors | Out-Null
    }
    else {
        Write-Host "'$Role' already assigned."
    }
}

Ensure-RoleAssignment -Role "AcrPush" -Scope $AcrId
Ensure-RoleAssignment `
    -Role "Azure Kubernetes Service Cluster Admin Role" `
    -Scope $AksId

$FederatedCredentialName = "github-development"
$Subject = "repo:$GitHubOwner/$GitHubRepository`:environment:$GitHubEnvironment"

Write-Host "Creating/reusing GitHub OIDC federated credential..."
$ficExists = az identity federated-credential show `
    --resource-group $ResourceGroup `
    --identity-name $IdentityName `
    --name $FederatedCredentialName `
    --query name `
    -o tsv 2>$null

if (-not $ficExists) {
    az identity federated-credential create `
        --resource-group $ResourceGroup `
        --identity-name $IdentityName `
        --name $FederatedCredentialName `
        --issuer "https://token.actions.githubusercontent.com" `
        --subject $Subject `
        --audiences "api://AzureADTokenExchange" `
        --only-show-errors | Out-Null
}
else {
    Write-Host "Federated credential already exists."
}

Write-Host ""
Write-Host "Azure OIDC setup completed."
Write-Host ""
Write-Host "Create a GitHub Environment named: $GitHubEnvironment"
Write-Host "Then add these Environment secrets:"
Write-Host "AZURE_CLIENT_ID=$ClientId"
Write-Host "AZURE_TENANT_ID=$TenantId"
Write-Host "AZURE_SUBSCRIPTION_ID=$SubscriptionId"
Write-Host ""
Write-Host "OIDC subject:"
Write-Host $Subject
