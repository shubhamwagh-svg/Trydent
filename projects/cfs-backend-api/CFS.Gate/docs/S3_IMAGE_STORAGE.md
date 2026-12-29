# AWS S3 Gate image storage

## Flow

For `POST /api/v1/gate/events`, each `Containers[*].Images[*].Image` value is Base64 image content.

1. Decode Base64 (data-URL prefixes are accepted).
2. Enforce maximum decoded byte size and maximum pixel count.
3. Accept JPEG, PNG, or WebP only.
4. Compute SHA-256 and image dimensions.
5. Upload to the configured S3 bucket/prefix.
6. Persist the S3 object key and image URL together with image metadata.
7. Save the Gate event transaction in PostgreSQL.

If an upload fails, the request returns `503` and the Gate event is not persisted. If a later upload or database write fails, already-uploaded objects from that request are deleted on a best-effort basis.

## Object key format

Objects are written under a tenant/event-specific path:

```text
<Folder>/<ClientId>/<SiteId>/<VisitId>/<EventType>/<GateEventId>/<CameraId>_<ImageType>_<UTC timestamp>.<ext>
```

This avoids filename collisions and keeps tenant/event data naturally grouped.

## Credentials

Production recommendation: use an IAM role/workload identity. If `AWS:AccessKey` and `AWS:SecretKey` are blank, the AWS SDK default credential chain is used.

For local Visual Studio debugging use **Manage User Secrets** on `CFS.Gate.Api`:

```json
{
  "AWS": {
    "AccessKey": "<local-access-key>",
    "SecretKey": "<local-secret-key>"
  }
}
```

Never commit long-lived credentials.

Recommended least-privilege S3 permissions for the Gate runtime are limited to the configured bucket/prefix and should include only the operations required by this implementation, primarily `s3:PutObject` and `s3:DeleteObject`.

## Database upgrade

New databases: run `database/001_create_cfs_gate.sql`.

Existing databases created before S3 support: run `database/002_add_s3_image_storage.sql`. The migration is non-destructive: legacy `image_data` rows remain available while all new uploads use `s3_key` and `image_url`.

## Public/private object access

The uploader does not make objects public. `image_url` is the canonical S3 URL unless `AWS:PublicBaseUrl` is configured (for example a CloudFront URL). If the bucket is private and browser clients need direct access, use CloudFront or add a pre-signed URL endpoint instead of making the bucket public.
