# CFS Backend DEV CI/CD

Designed for the existing DEV deployment:

- Resource group: `rg-cfs-dev`
- AKS: `aks-cfs-dev`
- Namespace: `cfs`
- ACR: `cfsdevacr`
- ACR login server: `cfsdevacr-atg4f8hgf0apg9e4.azurecr.io`
- Branch: `development`
- GitHub Environment: `development`

## Expected repository structure

```text
repo-root/
  CFS.Admin/
    Dockerfile
    ...
  CFS.Gate/
    Dockerfile
    ...
  .github/
    workflows/
      admin-dev.yml
      gate-dev.yml
  scripts/
    setup-github-oidc.ps1
```

If `CFS.Admin` and `CFS.Gate` are not directly under the GitHub repository root,
update the workflow `paths:` and `working-directory:` values first.

## 1. Create Azure OIDC identity

```powershell
.\scripts\setup-github-oidc.ps1 `
  -GitHubOwner "YOUR_GITHUB_ORG_OR_USERNAME" `
  -GitHubRepository "YOUR_BACKEND_REPOSITORY_NAME"
```

The script creates/reuses `id-gha-cfs-dev`, grants ACR push access and DEV AKS
cluster access, then creates a GitHub federated identity credential. No Azure
client secret is created.

## 2. Create GitHub Environment

```text
Repository → Settings → Environments → New environment → development
```

Optionally restrict it to the `development` branch.

## 3. Add Environment secrets

```text
Settings → Environments → development → Environment secrets
```

Add the three values printed by the setup script:

```text
AZURE_CLIENT_ID
AZURE_TENANT_ID
AZURE_SUBSCRIPTION_ID
```

## 4. Copy workflows

Keep these paths exactly:

```text
.github/workflows/admin-dev.yml
.github/workflows/gate-dev.yml
```

## 5. Commit and push

```powershell
git add .github scripts
git commit -m "Add Azure AKS backend CI/CD"
git push origin development
```

Each workflow only runs when its service folder changes (or when started manually).

## Pipeline behavior

```text
Checkout
→ .NET 9 restore/build/test
→ OIDC Azure login
→ ACR login
→ Docker build linux/amd64
→ Push image tagged with Git commit SHA
→ Set AKS context
→ Update existing Deployment image
→ Wait for rollout
→ Roll back automatically if rollout fails
```

The pipeline does not recreate Kubernetes secrets. Existing Admin and Gate runtime
secrets remain in AKS.

## Security note

This DEV setup uses `Azure Kubernetes Service Cluster Admin Role` scoped only to
`aks-cfs-dev` because the current cluster is not configured for Microsoft Entra /
Azure RBAC Kubernetes authorization. For a production cluster, harden this with
Entra integration and namespace-scoped deployment permissions.
