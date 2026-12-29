# Migration from SpotLight.Authentication / Auth0

## Removed legacy responsibilities
- Remove the `src/Auth0` project, `ITokenFacade`, `IUserFacade`, Auth0 settings/DTOs and Auth0 rollback logic.
- `AuthId` and Auth0 claims are no longer identity keys. `User.Id` (UUID) is the JWT `sub`.
- Client/site scope is never trusted from arbitrary request headers. Scope comes from a validated contextual JWT.
- Global legacy `IsSuperAdmin` is replaced by `User.IsSystemAdmin` for platform administrators and `UserClientRoles(ClientAdmin)` for tenant administrators.
- IdScan, image/storage-token and unrelated operational integrations are intentionally not part of this clean Admin bounded context.

## Existing data
Migrate clients, sites, users, roles and user-site relationships into the new tables. Do not copy Auth0 passwords. Existing users must receive a local password-reset/setup link.

Suggested data order: `Clients -> Sites -> Users -> UserCredentials placeholder/reset -> UserClientRoles -> UserSites`. Keep legacy-to-new UUID mapping during cutover.

## Cutover sequence
1. Deploy CFS Admin with production RSA key paths, PostgreSQL connection, SMTP and CORS configuration.
2. Migrate business identity records and role/site memberships.
3. Require migrated users to set a local password.
4. Configure downstream CFS services to validate `/.well-known/jwks.json`, issuer `CFS.Admin`, audience `cfs-api`.
5. Switch UI login to `/api/auth/login` and site/client dropdown switching to `/api/auth/context`.
6. Disable Auth0 login only after user acceptance tests and authorization matrix tests pass.
