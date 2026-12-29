# POST /api/v1/gate/events request contract

`POST /api/v1/gate/events` does not accept tenant identifiers from headers, route, query string, or JSON body.

## Tenant resolution

1. CFS.Gate validates the CFS.Admin RS256 access token.
2. The authenticated user id is read from `sub` / supported name-identifier claims.
3. The client scope is read from the signed `client_id` or `client_ids` claim. Gate event creation requires exactly one client scope.
4. Authorized sites and their roles are read from `site_role`, `site_access`, `site_id`, and `site_ids` claims.
5. `DeviceId` is matched against registered Gate devices only inside the token-authorized sites for which the user has `gate.events.create`.
6. The matching device's `SiteId` becomes the effective site for persistence.
7. If no matching device exists, it is inactive, or the same DeviceId is ambiguous across multiple authorized sites, the request is rejected.

For multi-site tokens, use site-specific `site_role` or `site_access` claims when roles differ by site. A generic role is not automatically spread across multiple sites.

## Request body

```json
{
  "VisitId": "VISIT-001",
  "EventType": "GATE_IN",
  "DeviceId": "EDGE-GATE-01",
  "CapturedAt": "2026-09-16T08:41:52.884Z",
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
      "ContainerNumberConfidence": 0.95,
      "Size": "20",
      "Position": "FRONT",
      "Images": [
        {
          "ImageType": "LEFT",
          "CameraId": "CAM-01",
          "CapturedAt": "2026-09-16T08:41:52.884Z",
          "Image": "data:image/jpeg;base64,<base64-data>"
        }
      ]
    },
    {
      "ContainerNumber": "TGHU7654321",
      "ContainerNumberConfidence": 0.93,
      "Size": "20",
      "Position": "REAR",
      "Images": [
        {
          "ImageType": "LEFT",
          "CameraId": "CAM-01",
          "CapturedAt": "2026-09-16T08:41:53.100Z",
          "Image": "data:image/jpeg;base64,<base64-data>"
        }
      ]
    }
  ]
}
```

`Driver` may be null/omitted. `DriverName` and `DriverId` may independently be null. `Containers` must contain one or two unique container numbers. `Position` is optional. Each container must contain between one and five images, and CameraId uniqueness is enforced within that container rather than across the whole Gate event. `SourceEventId` is generated internally from DeviceId + VisitId + EventType and is not accepted from callers. Truck confidence is no longer part of this endpoint's request contract; it is persisted as null for events created through this contract.

## Image persistence

`Containers[*].Images[*].Image` is Base64-encoded JPEG, PNG, or WebP data (a data-URL prefix is also accepted). Gate validates size/dimensions, uploads the decoded image to AWS S3, and stores `s3_key` and `image_url` in `gate_event_images`. New Gate events do not persist the image bytes in PostgreSQL.

If any S3 upload fails, the request fails and the Gate event is not saved. Images already uploaded during that request are deleted on a best-effort basis.


## Existing databases

Run `database/003_add_multi_container_support.sql` once after the existing schema/S3 migrations. It creates `visit_containers` and `gate_event_containers`, backfills the existing single-container data, adds `gate_event_container_id` to images, and replaces event-wide camera uniqueness with container-scoped camera uniqueness.
