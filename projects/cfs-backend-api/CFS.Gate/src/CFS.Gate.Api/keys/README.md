# JWT public keys

This folder may contain **CFS.Admin public keys only**.

For local Visual Studio development, `dev-public.pem` is copied to the API output directory and is configured with `kid = cfs-admin-rsa-1` in `appsettings.Development.json`.

Never place `dev-private.pem`, `private.pem`, a PKCS#8 private key, or any Admin signing private key in this project. The `.gitignore`, project file, runtime key loader, and packaging checks are intentionally designed to prevent that.

For production, prefer an externally mounted public-key path or configuration provider instead of committing production trust material into the source repository.
