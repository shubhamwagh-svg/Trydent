# CFS.Gate (.NET 9)

CFS Gate microservice for container Gate IN/Gate OUT processing. The solution uses Clean Architecture, FastEndpoints, MediatR CQRS, FluentValidation, EF Core/PostgreSQL, zero-allocation binary image parser, and RSA validation of CFS.Admin-issued JWT access tokens.

## Projects

- `CFS.Gate.Domain` — Visit aggregate and Gate business invariants; no EF/HTTP/JWT dependency.
- `CFS.Gate.Application` — CQRS, validation, persistence/security abstractions; no EF Core dependency.
- `CFS.Gate.Infrastructure` — PostgreSQL/EF Core, repositories, AWS S3 image storage, health checks.
- `CFS.Gate.Api` — FastEndpoints, RSA JWT validation, site/permission authorization, ProblemDetails, Swagger.
- `CFS.Gate.Test` — Gate lifecycle tests.
- `CFS.Gate.Test` — authentication/authorization and RSA-key tests.

## Security model

CFS.Admin is the only user authentication/token authority. Gate never performs login, never issues user access/refresh tokens, and never stores refresh tokens.

Admin signs access tokens with an RSA private key. Gate validates with public keys only.

Current contract:

- `alg = RS256`
- `iss = CFS.Admin`
- `aud = cfs-api`
- Gate explicitly rejects other JWT algorithms.
- Multiple public keys can be configured by `kid` for zero-downtime key rotation.

**Important:** this solution intentionally contains no Admin private key. Never copy `dev-private.pem` or any private signing key into Gate.

See `docs/AUTHENTICATION_CONTRACT.md` for the complete token/site/role contract.

## Local Visual Studio setup

1. Install Visual Studio with .NET 9 support and PostgreSQL.
2. Create database `cfs_gate`.
3. For a new database, execute `database/001_create_cfs_gate.sql`. For an existing database created by an earlier Gate build, execute `database/002_add_s3_image_storage.sql` if needed and then execute `database/003_add_multi_container_support.sql` once.
4. Copy the exact CFS.Admin **public** key to `src/CFS.Gate.Api/keys/dev-public.pem` if the included development public key does not match the Admin instance you are running.
5. Confirm that the Admin JWT header `kid` matches `Jwt:Keys:0:KeyId` in `appsettings.Development.json` (currently `cfs-admin-rsa-1`).
6. Configure local AWS credentials with Visual Studio **Manage User Secrets** (or use an AWS profile/default credential chain). Do not put access keys in `appsettings*.json`.
7. Open `CFS.Gate.sln`.
8. Set `CFS.Gate.Api` as startup project.
9. Restore NuGet packages, Rebuild Solution, then Run/Debug.
10. Swagger opens at `https://localhost:7248/swagger`.
11. Login through CFS.Admin and paste a fresh `accessToken` into Swagger Authorize.

PowerShell helper:

```powershell
.\scripts\Copy-AdminPublicKey.ps1 `
  -AdminPublicKeyPath "C:\path\to\CFS.Admin\keys\dev-public.pem"
```

## Tenant headers

All site-scoped endpoints require:

```http
Authorization: Bearer <accessToken>
X-Site-Id: <site-guid>
```

SystemAdmin additionally requires:

```http
X-Client-Id: <client-guid>
```

Swagger exposes both headers. `X-Client-Id` is optional because ordinary tenant users obtain the ClientId exclusively from the signed `client_id` claim.

A non-SystemAdmin cannot override `client_id` with an `X-Client-Id` header. If supplied, the header must exactly match the token.

## Least privilege for SystemAdmin

CFS.Admin SystemAdmin tokens are global and can omit tenant claims. Gate permits SystemAdmin to select a client/site for **read operations only** by default.

SystemAdmin cannot create Gate events or register/update Gate devices in the supplied production defaults. This prevents a global Admin token plus arbitrary header GUIDs from creating tenant data without an Admin-signed site assignment.

ClientAdmin and site users must have the selected site in the signed token site scope.

## Gate device setup

Register devices using a tenant-scoped identity with `gate.devices.manage`, such as `GateAdmin`, `SiteAdmin`, or an appropriately scoped ClientAdmin.

`POST /api/v1/gate/devices`

```json
{
  "deviceId": "EDGE-GATE-01",
  "name": "Main Gate Edge",
  "isActive": true
}
```

Gate events are rejected if the specified device is not active for the authenticated ClientId/SiteId.

## Gate event endpoint

`POST /api/v1/gate/events`

This endpoint does **not** accept `ClientId`, `SiteId`, `X-Client-Id`, or `X-Site-Id`. Tenant scope is resolved only from the signed CFS.Admin token. `DeviceId` is then matched to a registered device within one of the token-authorized sites; that device determines the effective SiteId.

```json
{
  "VisitId": "VISIT-20260909-00001",
  "EventType": "GATE_IN",
  "DeviceId": "EDGE-GATE-01",
  "CapturedAt": "2026-09-09T12:18:06.526Z",
  "Truck": {
    "TruckNumber": "MH12AB1234"
  },
  "Driver": {
    "DriverName": null,
    "DriverId": null
  },
  "Containers": [
    {
      "ContainerNumber": "MSCU1234567",
      "ContainerNumberConfidence": 0.98,
      "Size": "20",
      "Position": "FRONT",
      "Images": [
        {
          "ImageType": "LEFT",
          "CameraId": "GATE-CAM-01",
          "CapturedAt": "2026-09-09T12:18:06.526Z",
          "Image": "data:image/jpeg;base64,<base64>"
        }
      ]
    },
    {
      "ContainerNumber": "TGHU7654321",
      "ContainerNumberConfidence": 0.96,
      "Size": "20",
      "Position": "REAR",
      "Images": [
        {
          "ImageType": "RIGHT",
          "CameraId": "GATE-CAM-01",
          "CapturedAt": "2026-09-09T12:18:06.700Z",
          "Image": "data:image/jpeg;base64,<base64>"
        }
      ]
    }
  ]
}
```

`Driver` may be omitted/null, and `DriverName` and `DriverId` may independently be null. `Containers` must contain one or two containers. Each container owns its own image collection, so two 20-foot containers may use the same CameraId independently. `SourceEventId` is generated internally and is not part of the request contract.


## AWS S3 image storage

`POST /api/v1/gate/events` accepts Base64 image data in `Containers[*].Images[*].Image`. Gate validates and decodes each JPEG/PNG/WebP image, uploads it to S3, then persists the S3 key and image URL in PostgreSQL. The Base64/blob is not stored for new events. Existing legacy `image_data` rows remain readable after the non-destructive `002` migration.

Configuration keys:

```json
{
  "AWS": {
    "AccessKey": "",
    "SecretKey": "",
    "SessionToken": "",
    "BucketName": "atlyms",
    "Region": "us-east-1",
    "Folder": "SmartYard",
    "PublicBaseUrl": "",
    "MaxInputBytes": 10485760,
    "MaxPixels": 40000000
  }
}
```

Do not commit AWS access keys. For Visual Studio local debugging, right-click `CFS.Gate.Api` -> **Manage User Secrets** and add only your local credentials:

```json
{
  "AWS": {
    "AccessKey": "<local-access-key>",
    "SecretKey": "<local-secret-key>"
  }
}
```

For production, prefer an IAM role/workload identity and leave `AccessKey`/`SecretKey` empty. The AWS SDK default credential chain will then be used. If static credentials are unavoidable, inject them from your deployment secret store/environment variables (`AWS__AccessKey`, `AWS__SecretKey`) rather than source-controlled configuration.

S3 failures are fail-closed: the Gate event is not committed if an image cannot be uploaded. If earlier images in the same request were uploaded before a later failure or database conflict, Gate attempts compensating deletes to avoid orphaned S3 objects.

The stored URL is the configured `PublicBaseUrl` (for example CloudFront) plus the object key when provided; otherwise Gate stores the standard regional S3 object URL. Gate does not make objects public. If the bucket is private, use CloudFront or a future pre-signed URL workflow for browser access.

## Endpoints

- `POST /api/v1/gate/events`
- `GET /api/v1/gate/visits/{visitId}`
- `GET /api/v1/gate/visits`
- `GET /api/v1/gate/visits/{visitId}/images/{imageId}`
- `POST /api/v1/gate/devices`
- `GET /api/v1/gate/devices`
- `GET /health/live`
- `GET /health/ready`

## Production configuration

The base `appsettings.json` contains neither a PostgreSQL password nor a development JWT public-key path. Supply production values using environment variables, mounted configuration, User Secrets for local-only secrets, or your deployment secret/configuration provider.

Example environment settings:

```text
ConnectionStrings__Postgres=Host=...;Database=cfs_gate;Username=...;Password=...
Jwt__Issuer=CFS.Admin
Jwt__Audience=cfs-api
Jwt__Keys__0__KeyId=cfs-admin-rsa-1
Jwt__Keys__0__PublicKeyPath=/run/secrets/cfs-admin-rsa-1-public.pem
```

Public RSA keys are not confidential, but the CFS.Admin private signing key is a critical secret and must never be deployed to Gate.

## Verification before deployment

Run:

```text
Build -> Rebuild Solution
Test -> Run All Tests
```

The authorization test suite covers SystemAdmin headers/read-only behavior, tenant override prevention, signed site scope, `site_access` role arrays, RSA public-key loading, private-key rejection, and key-id rotation configuration.

## GET visits response and GET devices headers

`GET /api/v1/gate/visits` returns paged visit items containing visit/container/truck/driver fields plus nested Gate events and image metadata. See `docs/VISITS_AND_DEVICES_API.md`.

`GET /api/v1/gate/devices` has no body and requires both `X-Client-Id` and `X-Site-Id` headers. For tenant-scoped users `X-Client-Id` must match the signed CFS.Admin token client scope.
