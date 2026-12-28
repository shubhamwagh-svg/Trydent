# Azure Deployment Guide — CFS.ParkingAI v3.0.1

This guide is written for the current SmartYard environment:

```text
Resource group : rg-cfs-dev
AKS            : aks-cfs-dev
Namespace      : cfs
ACR            : cfsdevacr-atg4f8hgf0apg9e4.azurecr.io
App node pool  : appb2s (autoscaler min 1 / max 2 in DEV)
Envoy Gateway  : cfs-private-gateway
Envoy private IP: 10.224.0.7
APIM           : apim-cfs-dev
Public API     : https://api.smartyard.prosperinfotech.com
YardOps DB     : cfs_yardops
Gate DB        : cfs_gate
```

Commands are Windows PowerShell unless noted otherwise.

---

## 0. Rotate credentials from the original project

The original uploaded project contained plaintext credentials. They are not included as defaults in this package. Rotate any database/API credentials that were present in the original source before deployment.

Do not commit `.env`, PEM/private-key files, or generated Kubernetes Secret YAML.

---

## 1. Add the service to the existing backend repository

Recommended repository layout:

```text
cfs-backend-api
├─ CFS.Admin
├─ CFS.Gate
├─ CFS.Integration
├─ CFS.YardOps
├─ CFS.ParkingAI          <-- copy this packaged folder here
└─ .github\workflows
```

Example:

```powershell
cd "D:\Azure Paas Solution\Admin-Gate_BE\cfs-backend-api"
# Extract/copy the supplied folder as .\CFS.ParkingAI
```

The packaged workflow is inside `CFS.ParkingAI\.github\workflows` for portability. Copy it to the repository-level workflow folder:

```powershell
Copy-Item `
  .\CFS.ParkingAI\.github\workflows\parking-ai-dev.yml `
  .\.github\workflows\parking-ai-dev.yml
```

For manual deployment, work from:

```powershell
cd .\CFS.ParkingAI
```

Refresh AKS credentials:

```powershell
az account show -o table
az aks get-credentials -g rg-cfs-dev -n aks-cfs-dev --overwrite-existing
kubectl get nodes -L agentpool,node.kubernetes.io/instance-type
```

---

## 2. Install Python dependencies and run the packaged tests

```powershell
python -m pip install -r requirements.txt
python -m tests.run_all_tests
```

The packaged release was validated with 55 automated tests. Do not proceed if your environment produces test failures.

---

## 3. Create the AI coordination tables in `cfs_yardops`

The service does **not** need a separate database. It creates only AI-owned coordination/audit tables inside `cfs_yardops`.

Using `psql`:

```powershell
psql `
  -h pg-cfs-dev-ci-01.postgres.database.azure.com `
  -U <DDL_ADMIN_USER> `
  -d cfs_yardops `
  -v ON_ERROR_STOP=1 `
  -f .\db\001_ai_decision_store.sql
```

Or execute `db/001_ai_decision_store.sql` in pgAdmin against `cfs_yardops`.

Verify:

```sql
SELECT to_regclass('public.cfs_ai_recommendations'),
       to_regclass('public.cfs_ai_reservations'),
       to_regclass('public.cfs_ai_reservation_cells'),
       to_regclass('public.cfs_ai_parking_spot_policy'),
       to_regclass('public.cfs_ai_decision_audit');
```

All values should be non-NULL.

---

## 4. Map the authoritative source data

### 4.1 Surveyed parking geometry — `cfs_gate`

The current CFS solution stores surveyed `parking_spots` in the Gate database. The packaged ConfigMap therefore uses:

```text
PARKING_DB_NAME=cfs_gate
```

The adapter supports the existing `parking_spots` fields such as:

```text
id
client_id
site_id
code/name
bay_code/bay
row_code/row
stack_number
max_tier
centroid or latitude_center/longitude_center
polygon (optional)
```

Production direct DB reads require `client_id` and `site_id` for isolation.

### 4.2 Active inventory and reach stackers — `cfs_yardops`

Create stable read-only views if your native tables do not already match the expected contract:

```text
cfs_ai_inventory_source
cfs_ai_stacker_source
```

Use `db/002_source_views_template.sql` as the contract. **Do not execute that template unchanged.** Map each placeholder to your real YardOps schema.

### 4.3 Target container metadata — `cfs_gate`

Preferred direct read view:

```text
cfs_ai_gate_container_source
```

It should expose:

```text
client_id
site_id
container_number
size_ft
gross_weight_kg
cargo_type
hold_type
imo_class
etd_timestamp
```

If the view is absent, the adapter can inspect compatible fields in `public.visits`. If authoritative weight/cargo/hold data is unavailable, the caller must supply those values in the recommendation request; Production fails safely rather than inventing them.

### 4.4 API fallback

The packaged Production ConfigMap keeps `SMARTYARD_API_SYNC_ENABLED=false` because direct read-only Gate/YardOps adapters are the preferred production path. If a source view is temporarily unavailable during migration, you may enable the existing YardOps/Gate API compatibility adapter and provide a dedicated service account. Do not use API fallback as a substitute for tenant-scoped source data.

No direct Admin or Integration database connection is required: CFS.Admin is consumed through its RS256 JWT/public key, and CFS.Integration does not own parking geometry, inventory, equipment, hold, weight, or placement facts.

---

## 5. Create least-privilege PostgreSQL access

Do not run the service using the PostgreSQL admin account.

Example runtime role:

```sql
CREATE ROLE cfs_parking_ai_runtime
LOGIN
PASSWORD '<NEW_STRONG_ROTATED_PASSWORD>';
```

Use `db/003_runtime_grants_template.sql` as the grant checklist.

Recommended access:

```text
cfs_yardops
  SELECT: cfs_ai_inventory_source, cfs_ai_stacker_source
  SELECT/INSERT/UPDATE/DELETE: AI recommendation/reservation/audit tables
  SELECT: cfs_ai_parking_spot_policy

cfs_gate
  SELECT: parking_spots
  SELECT: cfs_ai_gate_container_source (or visits fallback)
```

The runtime role intentionally does **not** receive write access to authoritative YardOps inventory/tasks or Gate tables.

---

## 6. Build and review the parking safety-policy overlay

Production has:

```text
REQUIRE_PARKING_POLICY=true
```

The pod will not become Ready until every active surveyed parking spot has a reviewed row in `cfs_ai_parking_spot_policy` for the configured client/site.

Set local environment variables using a **policy administration account** that can write the policy table and a read-only parking DB account:

```powershell
$env:CFS_DB_HOST="pg-cfs-dev-ci-01.postgres.database.azure.com"
$env:CFS_DB_PORT="5432"
$env:CFS_DB_NAME="cfs_yardops"
$env:CFS_DB_USER="<POLICY_ADMIN_USER>"
$env:CFS_DB_PASSWORD="<POLICY_ADMIN_PASSWORD>"
$env:CFS_DB_SSLMODE="require"

$env:PARKING_DB_HOST="pg-cfs-dev-ci-01.postgres.database.azure.com"
$env:PARKING_DB_PORT="5432"
$env:PARKING_DB_NAME="cfs_gate"
$env:PARKING_DB_USER="<GATE_READ_ONLY_USER>"
$env:PARKING_DB_PASSWORD="<GATE_READ_ONLY_PASSWORD>"
$env:PARKING_DB_SSLMODE="require"

$env:CFS_CLIENT_ID="<CLIENT_GUID>"
$env:CFS_SITE_ID="<SITE_GUID>"
```

Export a review CSV:

```powershell
python .\tools\parking_policy_admin.py export `
  --out C:\Temp\parking_policy_review.csv
```

The export deliberately leaves safety fields blank when they are not guaranteed by surveyed geometry. Have site operations review/fill every row, especially:

```text
is_oog_approved
supports_45ft
is_customs_exam_zone
route_accessible
sensor_online
is_blocked
ground_bearing_ok
fire_lane_clear
max_container_weight_kg
allowed_line_operators (optional comma-separated list)
```

After review:

```powershell
python .\tools\parking_policy_admin.py import `
  --file C:\Temp\parking_policy_review.csv `
  --confirm-reviewed
```

Verify coverage in `cfs_yardops`:

```sql
SELECT client_id, site_id, COUNT(*)
FROM cfs_ai_parking_spot_policy
GROUP BY client_id, site_id;
```

Do not mark values as reviewed merely to make the health check green.

---

## 7. Create the Admin JWT public-key Secret

Parking AI validates the existing CFS.Admin RS256 access token. It needs only the **public key**, never Admin's private signing key.

Assuming the public key is stored securely at `C:\Secure\cfs-admin-public.pem`:

```powershell
kubectl create secret generic cfs-parking-ai-jwt `
  -n cfs `
  --from-file=public.pem=C:\Secure\cfs-admin-public.pem `
  --dry-run=client -o yaml | kubectl apply -f -
```

Verify metadata only:

```powershell
kubectl get secret cfs-parking-ai-jwt -n cfs
```

---

## 8. Create the runtime Secret

Generate a random YardOps-to-AI service key:

```powershell
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$ServiceKey = [Convert]::ToBase64String($bytes)
```

Create/update the Secret. The example below assumes Gate/YardOps are on the same Flexible Server; use separate read-only users if required:

```powershell
kubectl create secret generic cfs-parking-ai-secrets `
  -n cfs `
  --from-literal=CFS_DB_HOST="pg-cfs-dev-ci-01.postgres.database.azure.com" `
  --from-literal=CFS_DB_USER="cfs_parking_ai_runtime" `
  --from-literal=CFS_DB_PASSWORD="<NEW_DB_PASSWORD>" `
  --from-literal=CFS_CLIENT_ID="<CLIENT_GUID>" `
  --from-literal=CFS_SITE_ID="<SITE_GUID>" `
  --from-literal=PARKING_DB_HOST="pg-cfs-dev-ci-01.postgres.database.azure.com" `
  --from-literal=PARKING_DB_USER="<GATE_READ_ONLY_USER>" `
  --from-literal=PARKING_DB_PASSWORD="<GATE_READ_ONLY_PASSWORD>" `
  --from-literal=GATE_DB_HOST="pg-cfs-dev-ci-01.postgres.database.azure.com" `
  --from-literal=GATE_DB_USER="<GATE_READ_ONLY_USER>" `
  --from-literal=GATE_DB_PASSWORD="<GATE_READ_ONLY_PASSWORD>" `
  --from-literal=SERVICE_API_KEY="$ServiceKey" `
  --dry-run=client -o yaml | kubectl apply -f -
```

Never commit the rendered Secret. For a formal production environment, migrate these values to Azure Key Vault + Workload Identity / Secrets Store CSI when available in your platform.

---

## 9. Review production ConfigMap

File:

```text
k8s/parking-ai-configmap.yaml
```

Important packaged settings:

```text
APP_ENVIRONMENT=Production
ENABLE_DOCS=false
CFS_PERSISTENCE_ENABLED=true
CFS_AUTO_MIGRATE=false
PARKING_DB_NAME=cfs_gate
GATE_DB_ENABLED=true
SMARTYARD_API_SYNC_ENABLED=false
AUTH_ENABLED=true
JWT_AUTH_ENABLED=true
JWT_MANAGE_PERMISSION=site.manage
ALLOW_CSV_FALLBACK=false
ALLOW_SEED_INVENTORY=false
REQUIRE_CONTAINER_WEIGHT=true
REQUIRE_CARGO_CLASSIFICATION=true
REQUIRE_HOLD_STATUS=true
REQUIRE_PARKING_POLICY=true
REQUIRE_RESERVATION_IDEMPOTENCY_KEY=true
```

The safety-policy table is the authoritative way to approve 45FT positions. Do not enable 45FT globally just because a 40FT pair physically exists.

---

## 10. Build the image in the existing ACR

From `CFS.ParkingAI`:

```powershell
$ImageTag = "v3.0.1"

az acr build `
  --registry cfsdevacr-atg4f8hgf0apg9e4 `
  --image "cfs-parking-ai:$ImageTag" `
  .
```

Verify:

```powershell
az acr repository show-tags `
  --name cfsdevacr-atg4f8hgf0apg9e4 `
  --repository cfs-parking-ai `
  -o table
```

---

## 11. Deploy to AKS

Apply the workload resources:

```powershell
kubectl apply -f .\k8s\parking-ai-configmap.yaml
kubectl apply -f .\k8s\parking-ai-deployment.yaml
kubectl apply -f .\k8s\parking-ai-hpa.yaml
kubectl apply -f .\k8s\parking-ai-http-route.yaml
```

Pin the deployment to the immutable versioned image:

```powershell
kubectl set image deployment/cfs-parking-ai `
  cfs-parking-ai=cfsdevacr-atg4f8hgf0apg9e4.azurecr.io/cfs-parking-ai:$ImageTag `
  -n cfs
```

Check rollout:

```powershell
kubectl rollout status deployment/cfs-parking-ai -n cfs --timeout=300s
kubectl get pods -n cfs -l app=cfs-parking-ai -o wide
kubectl get svc cfs-parking-ai -n cfs
kubectl get endpointslice -n cfs -l kubernetes.io/service-name=cfs-parking-ai
kubectl logs deployment/cfs-parking-ai -n cfs --tail=300
```

The pod is pinned to `appb2s`. The current DEV app node pool already scales from 1 to 2 nodes, so scheduling pressure can add capacity.

If rollout stays Pending/NotReady, do not bypass the probes. Diagnose:

```powershell
kubectl describe pod -n cfs -l app=cfs-parking-ai
kubectl get events -n cfs --sort-by=.lastTimestamp | Select-Object -Last 30
```

---

## 12. Verify health and source coverage

Port-forward:

```powershell
kubectl port-forward service/cfs-parking-ai 8088:80 -n cfs
```

In another window:

```powershell
curl.exe -i http://localhost:8088/health/live
curl.exe -i http://localhost:8088/health/ready
```

Expected readiness:

```text
HTTP 200
status = READY
persistence.healthy = true
state.stale = false
state.parking_policy_verified = state.parking_policy_total
```

Production Swagger/OpenAPI is intentionally disabled. For APIM, use the packaged static schema:

```text
openapi/parking-ai-openapi.json
```

For developer-only Swagger, temporarily use the Development configuration through a local/port-forwarded process rather than exposing `/docs` publicly.

---

## 13. Verify Envoy HTTPRoute

```powershell
kubectl describe httproute cfs-parking-ai-route -n cfs
```

Confirm:

```text
Accepted=True
ResolvedRefs=True
```

Routing is:

```text
10.224.0.7/parking-ai/api/v2/...
       -> strip /parking-ai
       -> cfs-parking-ai:80/api/v2/...
```

---

## 14. Test recommendation directly through the ClusterIP service

Use the internal service key only from backend/service-to-service contexts:

```powershell
$Headers = @{
  "X-Service-Key" = $ServiceKey
  "X-Client-Id"   = "<CLIENT_GUID>"
  "X-Site-Id"     = "<SITE_GUID>"
}

$Body = @{
  container_number = "MSCU1234567"
  size = 40
  cargo_type = "DRY"
  weight_kg = 22000
  hold_type = "NONE"
  origin = @{ lat = 18.90394102; lon = 73.04664697 }
  top_k = 3
} | ConvertTo-Json -Depth 6

Invoke-RestMethod `
  -Method Post `
  -Uri "http://localhost:8088/api/v2/planning/locations/recommend" `
  -Headers $Headers `
  -ContentType "application/json" `
  -Body $Body
```

Expected: `SUCCESS` with `recommendation_id` and ranked candidates. Each candidate includes `rank`, `ai_score` (higher is better, ready for YardOps `aiScore`) and the detailed lower-is-better cost breakdown. `NO_FEASIBLE_LOCATION` is returned if every location legitimately fails constraints.

---

## 15. Integrate CFS.YardOps internally

From YardOps in the `cfs` namespace, use:

```text
http://cfs-parking-ai.cfs.svc.cluster.local
```

Do not send normal YardOps → Parking AI traffic out to APIM and back into AKS.

Use `INTEGRATION_GUIDE.md` for:

```text
recommend -> reserve -> execute YardOps move -> renew if needed
          -> authoritative inventory update -> commit/cancel
```

`/commit` intentionally force-refreshes YardOps state and will return `409` without releasing the lock until the authoritative placement matches the reserved destination.

and for the cascading/rehandle workflow.

---

## 16. Import the new API into APIM

Use the packaged OpenAPI file:

```powershell
az apim api import `
  --resource-group rg-cfs-dev `
  --service-name apim-cfs-dev `
  --api-id cfs-parking-ai `
  --path parking-ai `
  --display-name "CFS Parking AI API" `
  --specification-format OpenApiJson `
  --specification-path .\openapi\parking-ai-openapi.json `
  --service-url "http://10.224.0.7/parking-ai" `
  --protocols https
```

Public pattern:

```text
https://api.smartyard.prosperinfotech.com/parking-ai/api/v2/planning/locations/recommend
```

Frontend/user calls should forward the existing CFS.Admin Bearer token. **Never put `X-Service-Key` in Angular/browser code.**

Recommended APIM policy additions for this API:

- rate limiting;
- request-size limit;
- correlation header forwarding;
- optional JWT validation at APIM as defense-in-depth (the service still validates JWT itself).

---

## 17. Test through APIM

Use a fresh CFS.Admin token containing the configured client/site claims:

```powershell
$Token = "<FRESH_ADMIN_JWT>"

curl.exe -X POST `
  "https://api.smartyard.prosperinfotech.com/parking-ai/api/v2/planning/locations/recommend" `
  -H "Authorization: Bearer $Token" `
  -H "Content-Type: application/json" `
  -d '{"container_number":"MSCU1234567","size":40,"cargo_type":"DRY","weight_kg":22000,"hold_type":"NONE","origin":{"lat":18.90394102,"lon":73.04664697},"top_k":3}'
```

Also verify a wrong tenant/site token is rejected.

---

## 18. DEV versus formal production replicas

The packaged DEV deployment starts with one replica and HPA `min=1,max=3` for cost efficiency. PostgreSQL-backed reservations are safe across replicas.

For a formal production cluster, use at least two replicas on a production-sized/multi-node topology and apply the PDB:

```powershell
kubectl scale deployment cfs-parking-ai -n cfs --replicas=2
kubectl apply -f .\k8s\parking-ai-production-pdb.yaml
```

Do not treat the current cost-optimized DEV `appb2s` topology as a production HA design.

---

## 19. GitHub Actions deployment

The packaged workflow expects the service to exist at repository root as:

```text
CFS.ParkingAI
```

and the workflow to be copied to:

```text
.github/workflows/parking-ai-dev.yml
```

Configure your existing GitHub environment/repository OIDC values:

```text
AZURE_CLIENT_ID
AZURE_TENANT_ID
AZURE_SUBSCRIPTION_ID
```

The workflow:

1. installs dependencies;
2. runs the full test suite;
3. signs into Azure with OIDC;
4. builds `CFS.ParkingAI` in ACR with the Git SHA tag;
5. sets AKS context;
6. verifies runtime Secrets already exist;
7. deploys ConfigMap/Deployment/HPA/HTTPRoute;
8. waits for rollout and verifies endpoints/route.

Runtime secrets are not stored in GitHub workflow YAML.

---

## 20. Acceptance checklist before real container operations

Do not allow automated operational execution until all items pass:

1. `/health/ready` returns 200 after pod restart and after AKS stop/start.
2. Policy coverage equals active surveyed parking-spot count.
3. Correct Admin JWT works; expired/wrong tenant token is rejected.
4. Service-key works only with matching `X-Client-Id` / `X-Site-Id`.
5. 20FT recommendation uses one legal odd physical footprint.
6. 40FT recommendation uses the correct paired physical footprints.
7. 45FT is returned only on operations-approved 45FT footprints.
8. Unknown/occupied/reserved/blocked/fire-lane/unsafe-bearing positions are not returned.
9. Reefer/hazmat/OOG/customs and line-segregation policy matches real operations rules.
10. Unknown target weight/cargo/hold metadata produces 422 rather than an assumed decision.
11. Unknown support-container weight prevents upper-tier placement.
12. Two concurrent reservations for the same physical cell produce one winner; the other receives 409.
13. Repeating a reserve with the same idempotency key returns the same reservation rather than creating a duplicate.
14. Buried-container pick returns blockers top-down and non-overlapping buffer recommendations.
15. Cascading with incomplete blocker safety metadata withholds automatic buffer placement.
16. `/locations/commit` refuses to release the cell lock until refreshed YardOps inventory confirms the reserved destination.
17. Long-running physical moves can renew active reservations, and restart/scale events preserve them in PostgreSQL.
18. APIM → Envoy → Parking AI works with a fresh JWT.
19. `cfs_ai_decision_audit` records correlation IDs and decisions.
20. Site operations signs off representative real-yard recommendations before enabling automatic task generation.

---

## 21. Rollback

Because images are versioned, rollback is straightforward:

```powershell
kubectl rollout history deployment/cfs-parking-ai -n cfs
kubectl rollout undo deployment/cfs-parking-ai -n cfs
kubectl rollout status deployment/cfs-parking-ai -n cfs --timeout=300s
```

Do not drop AI coordination tables during application rollback; active reservation/audit history may still be needed.
