# Security deployment checklist

## Required before production

- [ ] Rotate any AWS access key that has ever been pasted into chat, email, tickets, logs, or source code; configure the replacement only through IAM/workload identity or your secret store.
- [ ] Prefer an IAM role/workload identity over long-lived static S3 credentials.
- [ ] Confirm the Gate IAM principal can `s3:PutObject` and `s3:DeleteObject` only for the intended bucket/prefix.

- [ ] Rotate the CFS.Admin RSA signing key pair if any private key was ever copied into, committed to, uploaded with, or published from a Gate solution.
- [ ] Confirm CFS.Gate contains public key(s) only.
- [ ] Configure `Jwt:Keys[*].KeyId` to match Admin JWT `kid` values.
- [ ] Keep only RS256 enabled (already enforced in code).
- [ ] Configure production PostgreSQL credentials outside source control.
- [ ] Configure production CORS origins explicitly.
- [ ] Run all Domain and API authentication/authorization tests.
- [ ] Verify no private-key PEM exists in the publish artifact.
- [ ] Verify a no-token request returns 401.
- [ ] Verify wrong issuer/audience/signature/expired tokens return 401.
- [ ] Verify non-SystemAdmin cannot override `client_id` with `X-Client-Id`.
- [ ] Verify site users cannot select a site outside signed token scope.
- [ ] Verify SystemAdmin remains read-only unless an authoritative Admin target-scope validation mechanism is deliberately added.

## Key rotation procedure

1. Generate a new RSA pair in CFS.Admin.
2. Start issuing new tokens with a new `kid`.
3. Configure both old and new public keys in CFS.Gate `Jwt:Keys`.
4. Deploy Gate.
5. Deploy Admin to sign new tokens with the new private key.
6. Wait at least the maximum access-token lifetime plus clock skew.
7. Remove the old Gate public key.
8. Retire/delete the old Admin private key according to your organization's key-retention policy.

Gate never needs an Admin private key during this procedure.
