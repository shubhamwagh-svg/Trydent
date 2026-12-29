# CFS Admin Service (.NET 9)

Production-oriented CFS administration and identity service using **FastEndpoints + MediatR CQRS + FluentValidation + Mapster + Ardalis.Result**, backed by PostgreSQL/EF Core. It owns clients, sites, users, roles, user-site assignments, client-scoped administration, local password credentials, JWT issuance and rotating refresh-token sessions.

## Solution architecture

```text
src/
  CFS.Admin.Api             FastEndpoints, JWT transport, exception/result HTTP mapping
  CFS.Admin.Application     CQRS commands/queries/handlers/validators and abstractions
  CFS.Admin.Domain          entities, roles and permissions
  CFS.Admin.Infrastructure  PostgreSQL/EF, repository/UoW, JWT/password/SMTP/audit
tests/
  CFS.Admin.Tests           domain/application/security tests
```

The dependency direction is `Api -> Application -> Domain`, while `Infrastructure -> Application + Domain`. The Application project has no ASP.NET Core or EF Core dependency. See `ARCHITECTURE.md` for the full request flow and extension rules.

## Run locally
1. Install .NET 9 SDK and Docker Desktop.
2. From this folder run `docker compose up -d`.
3. Open `CFS.Admin.sln` in Visual Studio 2022, set `CFS.Admin.Api` as startup project and press F5.
4. Swagger UI opens at `/swagger` (FastEndpoints Swagger/NSwag integration).
5. Development bootstrap account: `sysadmin` / `CfsAdmin!ChangeMe2026`. Change it immediately for any shared environment.

## Authentication flow
- `POST /api/auth/login` returns a short-lived access token and rotating refresh token.
- `POST /api/auth/context` validates a selected client/site and issues a context-scoped JWT.
- Use `Authorization: Bearer <token>` for protected APIs.
- ClientAdmin is client scoped; SiteAdmin and User are site scoped.
- `POST /api/users` supports direct scoped creation: `Role=SystemAdmin` (system scope), `Role=ClientAdmin` + `ClientId` (client scope), or a site role + `SiteId` (site scope).
- Only an existing SystemAdmin can directly create another SystemAdmin. ClientAdmin creation is allowed only for a client the caller can manage.
- Deactivation/password change revokes refresh sessions and increments token version.

## Production configuration
Never commit production signing keys/passwords. Supply `ConnectionStrings__AdminDb`, `Jwt__PrivateKeyPath` and `Jwt__PublicKeyPath`, and bootstrap credentials from Key Vault/secret manager/environment variables. Disable/remove bootstrap credentials after the first administrator is created. The service runs the included EF migration at startup. For production, apply migrations as a controlled deployment step if your platform separates schema changes from application startup.


## Validation
Run `scripts/validate.ps1` on a workstation/CI agent with the .NET 9 SDK. This performs restore, Release build, and the automated test project. The delivery environment used to generate this package did not contain the .NET SDK, so the package was statically checked here but must still pass this build gate before promotion.

## Swagger endpoint grouping

The FastEndpoints OpenAPI document uses explicit business-capability tags instead of route-based auto-tagging. Swagger UI groups operations under **Authentication**, **Clients**, **Sites**, **Roles**, and **Users**. Keep new endpoints aligned by using `Description(x => x.WithTags(ApiTags.<Area>))` in `Configure()` and add any new area name to `src/CFS.Admin.Api/ApiTags.cs`.


## Administrative role hierarchy

- `SystemAdmin`: all clients, sites, users and roles; only role allowed to create/update/deactivate clients or grant SystemAdmin.
- `ClientAdmin`: role/users/sites APIs within assigned client(s), plus read access to its own client records.
- `SiteAdmin`: role/users/sites APIs only within assigned site(s).
- `User`: authentication/business access only; no CFS Admin management endpoints.

### JWT access claims
Login and refresh tokens include all assigned role names plus repeated `client_ids` and `site_ids` claims. They also include scoped `client_role` (`<clientId>|<role>`) and `site_role` (`<siteId>|<role>`) claims so handlers can enforce tenant scope. The singular `client_id` and `site_id` claims remain reserved for the active context selected by `POST /api/auth/context`. This prevents ambiguous multi-client tokens while still exposing the user's full assignment snapshot.

## Role hierarchy and enriched login JWT

Endpoint access is centrally defined in `src/CFS.Admin.Api/EndpointAccess.cs` and enforced again by Application handlers for client/site scope. Login/refresh JWTs include `first_name`, `last_name`, `user_name`, `email`, `role`, `role_names`, `client_ids`, `site_ids`, `client_role`, and `site_role`. See `ROLE_HIERARCHY_AND_JWT.md` for the exact matrix and claim semantics.


## FastEndpoints role authorization fix

JWTs emit both a simple `role` claim for external consumers and the standard ASP.NET Core `ClaimTypes.Role` claim. ASP.NET Core bearer authentication is configured with `RoleClaimType = ClaimTypes.Role` so FastEndpoints `Roles(...)` checks work for SystemAdmin, ClientAdmin, and SiteAdmin. Application handlers continue to enforce client/site scope.
