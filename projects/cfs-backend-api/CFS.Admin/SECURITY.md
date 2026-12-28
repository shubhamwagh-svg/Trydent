# Security deployment requirements

The bundled RSA key pair and bootstrap password are development-only. Production startup refuses the bundled development private-key path and refuses missing SMTP configuration. Store the production private key and SMTP password in Key Vault/Secrets Manager/Kubernetes Secret or another approved secret store; never commit them.

Access tokens are short-lived and RSA-signed. Refresh tokens are random opaque values; only SHA-256 hashes are stored. Rotation/reuse detection revokes the token family. User deactivation, password change, and role changes increment token version so CFS Admin rejects stale tokens immediately.

Keep TLS enabled at the edge, configure explicit CORS origins, rotate RSA keys under an operational procedure, restrict database credentials, centralize audit logs, alert on refresh-token reuse and repeated failed logins, and back up PostgreSQL with tested restore procedures.
