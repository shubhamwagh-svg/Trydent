# CFS Admin - Endpoint Role Hierarchy and JWT Claims

## Endpoint access matrix

The API enforces the following matrix at the FastEndpoints boundary. Application/MediatR handlers additionally enforce client/site ownership and assignment scope, so a valid role never grants cross-client or cross-site access by itself.

| API area | SystemAdmin | ClientAdmin | SiteAdmin | User |
|---|---|---|---|---|
| Clients - read | All clients | Assigned client(s) | No | No |
| Clients - create/update/activate | Yes | No | No | No |
| Sites - read | All sites | Sites in assigned client(s) | Assigned site(s) | No |
| Sites - create | Yes | Assigned client(s) | No | No |
| Sites - update/activate | Yes | Assigned client(s) | Own assigned site(s) | No |
| Users | All users | Users in assigned client(s) | Users in assigned site(s) | No |
| Roles - read | All roles | Client/site roles | Site roles | No |
| Grant/revoke SystemAdmin | Yes | No | No | No |
| Client-role assignment | Yes | Own assigned client(s) | No | No |
| Site-role assignment | Yes | Sites in assigned client(s) | Own assigned site(s) | No |

The centralized `EndpointAccess` class in `CFS.Admin.Api` is the single coarse-grained role matrix used by the FastEndpoints. Do not replace the Application-layer scope checks with endpoint role checks; both are required.

## Login and refresh JWT claims

A successful login (and each refresh) builds a fresh access snapshot from the database and includes the user's identity and all current assignments.

Identity claims:

- `sub` - public user UUID.
- `unique_name` - username (existing compatibility claim).
- `user_name` - username for UI clients.
- `first_name` - first name.
- `last_name` - last name.
- `email` - email address when one is configured.
- `token_version` - server-side revocation/version number.
- `jti` - unique token identifier.

Authorization/access claims:

- `role` - repeated role names. This is the authoritative ASP.NET/FastEndpoints role claim.
- `role_names` - repeated role names for browser/mobile clients.
- `permission` - coarse permissions derived from role names.
- `client_ids` - repeated UUIDs of all clients reachable by the user through active client roles or active site memberships.
- `site_ids` - repeated UUIDs of all actively assigned sites.
- `client_role` - repeated scoped client assignments as `<client-guid>|<role>`.
- `site_role` - repeated scoped site assignments as `<site-guid>|<role>`.

The legacy URI form of `ClaimTypes.Role` is also emitted for backward compatibility with existing consumers. New consumers should use `role` or `role_names`.

### Example SiteAdmin login token payload

```json
{
  "sub": "USER-GUID",
  "unique_name": "nam11",
  "user_name": "nam11",
  "first_name": "Namrata",
  "last_name": "Bha",
  "email": "nam11@example.com",
  "token_version": "1",
  "role": "SiteAdmin",
  "role_names": "SiteAdmin",
  "permission": [
    "site.view",
    "site.manage",
    "user.view",
    "user.manage",
    "role.assign"
  ],
  "client_ids": "CLIENT-GUID",
  "site_ids": "SITE-GUID",
  "site_role": "SITE-GUID|SiteAdmin"
}
```

When multiple roles/client IDs/site IDs exist, JWT decoders may render repeated claims as arrays. A single repeated claim is commonly rendered as a string. Clients should support either representation or use their JWT library's claim collection API.

## Active client/site context

`client_ids` and `site_ids` describe assignments. They are not the active operating context.

The singular `client_id` and `site_id` claims are reserved for the token produced by `POST /api/auth/context`. This prevents ambiguity and keeps tenant/site isolation strict.

Typical UI flow:

1. `POST /api/auth/login` -> context-free token with identity + all roles/client IDs/site IDs.
2. UI reads available assignments / calls `/api/auth/me/sites`.
3. User selects a client/site.
4. UI calls `POST /api/auth/context` with the selected client/site.
5. API validates the selection against the database and returns a contextual token containing singular `client_id` and optional `site_id`.
6. Administrative/business operations use that contextual token where an active context is required.

## Role recognition

JWT bearer validation sets `MapInboundClaims = false` and `RoleClaimType = "role"`. This keeps the token's claim names stable and makes FastEndpoints `Roles(...)` checks consume the simple `role` claim directly. `CurrentUser` also understands the legacy `ClaimTypes.Role` URI claim for compatibility.

## Scope rules

- SystemAdmin: unrestricted administrative scope across all clients/sites.
- ClientAdmin: only assigned client(s), their sites, and users belonging to those scopes.
- SiteAdmin: only assigned site(s) and users belonging to those sites.
- User: no administrative endpoints from the matrix above.

Role assignment/removal and SystemAdmin changes increment `Users.TokenVersion`. Bearer validation checks the database-backed token version so stale tokens are rejected after security-sensitive changes.


## Role claim used by FastEndpoints

The JWT contains both `role` and the standard ASP.NET Core role claim. `TokenValidationParameters.RoleClaimType` is intentionally set to `ClaimTypes.Role`. This makes `ClaimsPrincipal.IsInRole()` and FastEndpoints `Roles(...)` authorize correctly, including existing tokens that expose the URI-form role claim. The simple `role` claim remains available to the frontend and downstream services.
