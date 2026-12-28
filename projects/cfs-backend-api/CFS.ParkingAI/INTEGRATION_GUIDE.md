# CFS.YardOps Integration Guide

## Recommended internal URL

Inside the `cfs` AKS namespace, YardOps should call the Kubernetes service directly:

```text
http://cfs-parking-ai.cfs.svc.cluster.local/api/v2/planning/locations/recommend
```

Do not route routine YardOps-to-AI traffic out through APIM and back into the cluster. APIM remains useful for frontend/developer/external API access.

## Authentication for service-to-service calls

Send:

```text
X-Service-Key: <secret value>
X-Client-Id: <client GUID>
X-Site-Id: <site GUID>
Content-Type: application/json
```

The service key and scope must match the deployment's Kubernetes Secret. User-facing calls may instead forward the existing CFS.Admin RS256 Bearer token; the token must contain the configured `client_ids` and `site_ids`.

## Inbound parking flow

1. YardOps/Gate has the container metadata.
2. Call `/api/v2/planning/locations/recommend`.
3. Select the AI Rank #1 candidate unless an authorized operator overrides it.
4. Call `/api/v2/planning/locations/reserve` with `recommendation_id` + `candidate_id`.
5. In YardOps, create/execute the DROP/REHANDLE task. Keep the AI reservation active while the physical move is in progress; call `/api/v2/planning/locations/renew` before its TTL expires when needed.
6. After YardOps updates authoritative inventory to the reserved destination, call `/api/v2/planning/locations/commit` with the AI `reservation_id` and real `yardops_task_id`. Parking AI force-refreshes YardOps state and refuses to release the lock until the authoritative placement matches.
7. If YardOps fails/cancels, call `/api/v2/planning/locations/cancel` so the cell lock is released immediately.

### Recommend request

```json
{
  "container_number": "MSCU1234567",
  "size": 40,
  "cargo_type": "DRY",
  "weight_kg": 22000,
  "hold_type": "NONE",
  "origin": { "lat": 18.90394102, "lon": 73.04664697 },
  "top_k": 3
}
```

### Reserve request

```json
{
  "idempotency_key": "DROP-TSK-001304-BUFFER-1",
  "recommendation_id": "<recommendation-guid>",
  "candidate_id": "<candidate-guid>",
  "ttl_minutes": 15
}
```

### Renew request (only when execution needs more time)

```json
{
  "reservation_id": "<reservation-guid>",
  "ttl_minutes": 15
}
```

### Commit request

```json
{
  "reservation_id": "<reservation-guid>",
  "yardops_task_id": "TSK-001304",
  "note": "Authoritative YardOps DROP task created"
}
```

## Cascading / dig-out flow

Call:

```http
POST /api/v2/planning/containers/pick
```

```json
{ "container_number": "MSCU1234567" }
```

If the target is buried, the response contains top-down `cascading_steps`. Each step contains:

- blocker container and current location;
- ranked `suggested_buffer_slots`;
- `buffer_recommendation_id` persisted by the service;
- instruction text.

For every blocker, reserve the chosen buffer using the normal `/locations/reserve` endpoint with a stable operation-specific `idempotency_key`, that step's `buffer_recommendation_id` and candidate ID, create the corresponding YardOps `CASCADING`/`REHANDLE` task, renew the lock if execution exceeds its TTL, and commit only after authoritative YardOps inventory reflects the completed buffer move.

The planner excludes target footprint cells and the buffer cells already selected for earlier cascade steps, preventing two blockers in the same plan from being assigned the same physical buffer footprint.

## .NET HttpClient example

Register a typed/named client in YardOps:

```csharp
builder.Services.AddHttpClient("ParkingAI", client =>
{
    client.BaseAddress = new Uri("http://cfs-parking-ai.cfs.svc.cluster.local");
    client.Timeout = TimeSpan.FromSeconds(10);
});
```

Call the recommendation endpoint:

```csharp
using var request = new HttpRequestMessage(
    HttpMethod.Post,
    "/api/v2/planning/locations/recommend");

request.Headers.Add("X-Service-Key", serviceKey);
request.Headers.Add("X-Client-Id", clientId.ToString());
request.Headers.Add("X-Site-Id", siteId.ToString());
request.Content = JsonContent.Create(new
{
    container_number = containerNo,
    size = sizeFt,
    cargo_type = cargoType,
    weight_kg = weightKg,
    hold_type = holdType,
    origin = new { lat = stackerLat, lon = stackerLon },
    top_k = 3
});

using var response = await httpClient.SendAsync(request, cancellationToken);
response.EnsureSuccessStatusCode();
```

For enterprise resilience, use bounded retries only for transient network/5xx failures, keep a short timeout, and never blindly retry a reservation without its stable idempotency key. Use the candidate `ai_score` directly for the existing YardOps `aiScore` field; `score.total_cost` is the inverse optimization cost (lower is better).

Do not expose the service key in Angular/mobile clients. Browser/user calls may request recommendations with a CFS.Admin JWT, but reserve/renew/commit/cancel should normally be driven by trusted YardOps backend workflows.

## Source-of-truth rule

Never update YardOps inventory directly from the Parking AI process. The service's `/commit` endpoint only closes the AI reservation after YardOps has completed its own authoritative transaction.
