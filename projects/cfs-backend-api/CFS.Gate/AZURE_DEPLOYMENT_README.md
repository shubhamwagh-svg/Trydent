# CFS.Gate Azure/AKS replacement package

This package contains the files to replace/add in the existing CFS.Gate solution before building `cfs-gate:1.0.0`.

## What changed

- Removed hard-coded PostgreSQL credentials from all supplied `appsettings*.json` files.
- Removed hard-coded Azure Blob connection strings/account keys from all supplied `appsettings*.json` files.
- Production JWT validation now expects the CFS.Admin **public** key mounted at `/mnt/jwt/cfs-admin-rsa-1-public.pem`.
- Removed the runtime fallback that embedded a development public key in source. Missing/wrong key configuration now fails fast.
- `CFS.Gate.Api.csproj` no longer copies public PEM files into published output.
- Removed `UseHttpsRedirection()` because public TLS terminates at APIM and Envoy forwards HTTP privately to the pod.
- CORS now fails closed when no direct origins are configured; APIM remains the browser-facing CORS boundary in Azure.
- Azure Blob startup now fails fast if no credential is configured instead of creating an anonymous client that would fail later during upload.
- Added a .NET 9 multi-stage Dockerfile and `.dockerignore` that excludes PEM files and local-development settings.
- Added AKS ConfigMap, Deployment, ClusterIP Service, Gateway API HTTPRoute, and a PowerShell secret-creation helper.

## Replace/add paths

Copy the contents of this package over the root of your existing `CFS.Gate` solution, preserving paths.

## Runtime secret creation

Do not put secret values in YAML or source control. In PowerShell set them only for the current session:

```powershell
$env:CFS_GATE_POSTGRES_CONNECTION_STRING = "<your Azure PostgreSQL cfs_gate connection string>"
$env:CFS_GATE_AZURE_BLOB_CONNECTION_STRING = "<your Azure Blob connection string>"

.\k8s\create-gate-secrets.ps1 `
  -AdminPublicKeyPath "<path-to-the-current-CFS.Admin-public-key.pem>"
```

The script creates/updates:

- `cfs-gate-secrets` containing `ConnectionStrings__Postgres` and `AzureBlob__ConnectionString`
- `cfs-gate-jwt-public` containing only the CFS.Admin public signing key

The Gate public key must match the private key currently used by CFS.Admin and its `kid` must remain `cfs-admin-rsa-1` unless you intentionally change both services.

## Build image

Run from the **CFS.Gate solution root** (the folder containing this Dockerfile):

```powershell
dotnet clean
dotnet build

az acr login --name cfsdevacr

docker build `
  --no-cache `
  --platform linux/amd64 `
  -t cfsdevacr-atg4f8hgf0apg9e4.azurecr.io/cfs-gate:1.0.0 `
  .

docker push cfsdevacr-atg4f8hgf0apg9e4.azurecr.io/cfs-gate:1.0.0
```

## Deploy to AKS

```powershell
kubectl apply -f .\k8s\gate-configmap.yaml
kubectl apply -f .\k8s\gate-service.yaml
kubectl apply -f .\k8s\gate-deployment.yaml

kubectl rollout status deployment/cfs-gate -n cfs --timeout=300s
kubectl get pods -n cfs -o wide
kubectl get svc cfs-gate -n cfs
```

Verify the pod is `1/1 Running` on `aks-apppool-...` and the service remains `ClusterIP`.

## Test before routing

```powershell
kubectl port-forward -n cfs service/cfs-gate 8081:80
```

Then, from another PowerShell window:

```powershell
Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:8081/health/live"
Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:8081/health/ready"
```

Both should return HTTP 200 before you attach the Envoy route.

## Attach Gate to the existing shared Envoy gateway

```powershell
kubectl apply -f .\k8s\gate-http-route.yaml
kubectl get httproute cfs-gate-route -n cfs
kubectl describe httproute cfs-gate-route -n cfs
```

The route should show `Accepted=True` and `ResolvedRefs=True`.

The shared private Envoy IP remains `10.224.0.7`. No new Azure LoadBalancer is created for Gate.

## APIM (after private testing succeeds)

Export Gate OpenAPI from `/swagger/v1/swagger.json`, import it as a new APIM API with suffix `gate`, and keep backend `http://10.224.0.7`.

Public Gate operations will then be under a URL like:

`https://apim-cfs-dev.azure-api.net/gate/api/v1/gate/...`

Configure APIM CORS for the Static Web App exactly as was done for CFS.Admin. Do not embed an APIM subscription key in Angular.

## Security note

Credentials that previously existed in Git or an older image should be treated as exposed. Rotate the old PostgreSQL password and Azure Storage key/connection string before relying on the deployment as hardened.
