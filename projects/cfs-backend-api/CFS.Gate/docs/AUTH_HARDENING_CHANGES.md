# Authentication/authorization hardening changes

This revision is based on the latest uploaded `CFS.Gate.zip`.

Implemented changes:

1. Removed Admin private RSA key material and all build outputs from the Gate deliverable.
2. `.gitignore` now blocks private-key-like PEM filenames.
3. API project copies public PEM files only.
4. JWT validation is restricted to RS256.
5. JWT issuer, audience, expiration, signature, and `kid`-selected public key are validated.
6. Multiple public keys are supported for key rotation.
7. Duplicate/malformed key configuration fails at startup.
8. Production base config no longer contains DB credentials or a development key path.
9. Authorization configuration is validated at startup against known Gate permissions.
10. Unauthenticated application-context failures map to 401; authenticated authorization failures map to 403.
11. Non-SystemAdmin `X-Client-Id` can never override the signed `client_id` claim.
12. Site users/ClientAdmin must select a site present in signed token scope.
13. `site_access` supports `role`, `roleName`, and `roles` arrays.
14. Global roles are never spread across multiple site claims.
15. SystemAdmin requires explicit X-Client-Id and X-Site-Id selection context.
16. SystemAdmin is read-only by default in Gate, preventing arbitrary tenant-header writes.
17. X-Client-Id and X-Site-Id are exposed as Swagger headers on site-scoped endpoints.
18. Added API auth/key tests for tenant override prevention, site scope, SystemAdmin permissions, RSA public keys, private-key rejection, issuer/audience/lifetime, algorithm restriction, and unknown `kid`.
19. Added production key-rotation and security deployment documentation.
