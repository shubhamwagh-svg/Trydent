# CFS.Integration

Production-oriented integration boundary for Prosper SmartYard.

## Responsibilities

- Accept Sarveshwar gate-pass batches (`POST` / `PUT /api/v1/integration/gate-pass`)
- Authenticate B2B partners
- Validate each item without losing valid records in a mixed batch
- Store inbound audit records and current gate-pass projection
- Use an Integration outbox before publishing commands to Azure Service Bus
- Consume confirmed Gate/Yard events from `cfs-business-events`
- Create durable webhook deliveries
- Send one event object per HTTPS POST
- Keep the same `eventId` across retries
- Retry timeout/network/429/5xx
- stop blind retry on 400/401/403/404
- record every delivery attempt
- support API key, Bearer and HMAC-SHA256 outbound authentication
- keep partner webhook secrets in configuration/Kubernetes Secrets or Azure Key Vault
- expose Admin-JWT protected manual webhook retry endpoint
- health/readiness endpoints for AKS

## Important compatibility rule

The inbound v1 contract intentionally keeps the field name **`Sendor`** because the supplied
Sarveshwar integration contract uses that spelling. Outbound webhook payloads use **`Sender`**.

## Local prerequisites

- .NET 9 SDK
- PostgreSQL
- Azure Service Bus Standard namespace
- CFS.Admin public JWT key

## Database

Create a dedicated database, recommended name:

`cfs_integration`

Run:

`database/001_create_cfs_integration.sql`

The service never reads or writes the Gate, Yard or Admin databases.

## Local secrets

Prefer .NET User Secrets:

```powershell
cd src/CFS.Integration.Api

dotnet user-secrets set "ConnectionStrings:Postgres" "<postgres connection string>"
dotnet user-secrets set "ServiceBus:ConnectionString" "<service bus connection string>"
dotnet user-secrets set "PartnerBootstrap:ApiKey" "<partner inbound api key>"
dotnet user-secrets set "IntegrationSecrets:SarveshwarWebhookSecret" "<outbound webhook secret>"
```

Copy only the CFS.Admin **public** key to `src/CFS.Integration.Api/keys/dev-public.pem`.

## Run

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/CFS.Integration.Api
```

Swagger: `http://localhost:5093/swagger`

## Inbound request headers

```text
X-Partner-Code: sarveshwar-cfs
X-Integration-Key: <secret>
Idempotency-Key: ERP-20261001-000001
X-Correlation-Id: optional-correlation-id
```

The `Idempotency-Key` is strongly recommended. Without it, the API generates a request identifier,
which prevents no duplicate replay at the batch level.

## Azure deployment

1. Create PostgreSQL DB `cfs_integration`.
2. Run `database/001_create_cfs_integration.sql`.
3. Run `scripts/create-azure-servicebus.ps1`.
4. Copy the Admin public JWT PEM locally.
5. Create Kubernetes secrets with `k8s/create-integration-secrets.ps1`.
6. Apply ConfigMap, API Deployment, Worker Deployment, Service and HTTPRoute.
7. Import `/integration` route into APIM.
8. Add APIM partner authentication/rate limits/IP restrictions as required.
9. Build/push `cfs-integration` image to ACR.
10. Verify `/health/ready`.
11. Configure GitHub workflow for automated deployments.

### Production recommendation

For first DEV deployment the solution supports a Service Bus connection string for simplicity.
For production, enable AKS Workload Identity and configure `ServiceBus:FullyQualifiedNamespace`
instead. Assign the pod identity only the required `Azure Service Bus Data Sender/Receiver` roles.
Use Azure Key Vault with workload identity for webhook secrets.

## Existing Gate service

See `docs/GATE_SERVICE_INTEGRATION_CHANGES.md`.

CFS.Integration deliberately does not write Gate tables directly.
Gate must consume `gate-commands`, and Gate/Yard must publish confirmed domain events via their own outboxes.


## Production process topology

The Kubernetes manifests intentionally split the same container image into two deployments:

- `cfs-integration` — 2 API replicas, background workers disabled.
- `cfs-integration-worker` — 1 active worker replica using `Recreate`, responsible for partner bootstrap,
  outbox publishing, Service Bus consumption and webhook delivery.

This avoids duplicate database-polling workers while keeping the public API highly available.
If you later need multiple worker replicas, replace the polling jobs with a distributed leasing strategy
(or separate each worker into a Service Bus-triggered/lease-aware process) before scaling worker replicas.
