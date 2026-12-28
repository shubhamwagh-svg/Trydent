# Visits and Devices API contract

## GET /api/v1/gate/visits

The endpoint remains paginated. The response envelope is `PagedResult<VisitListItemDto>` and every object in `items` has this shape:

```json
{
  "visitId": "string",
  "containerNumber": "string",
  "containerConfidence": 0,
  "containerSize": "string",
  "truckNumber": "string",
  "truckConfidence": 0,
  "driverName": "string",
  "driverId": "string",
  "status": "string",
  "createdAt": "2026-09-10T13:36:23.777Z",
  "events": [
    {
      "sourceEventId": "string",
      "eventType": "string",
      "deviceId": "string",
      "capturedAt": "2026-09-10T13:36:23.777Z",
      "createdByUserId": "00000000-0000-0000-0000-000000000000",
      "detectedContainerNumber": "string",
      "detectedContainerConfidence": 0,
      "detectedContainerSize": "string",
      "detectedTruckNumber": "string",
      "detectedTruckConfidence": 0,
      "images": [
        {
          "id": "00000000-0000-0000-0000-000000000000",
          "imageType": "string",
          "cameraId": "string",
          "capturedAt": "2026-09-10T13:36:23.777Z"
        }
      ]
    }
  ]
}
```

The complete response is therefore:

```json
{
  "items": [ /* visit objects using the shape above */ ],
  "page": 1,
  "pageSize": 50,
  "totalCount": 1,
  "totalPages": 1
}
```

Pagination is intentionally retained for production safety.

## GET /api/v1/gate/devices

The endpoint has no request body.

Required headers:

- `Authorization: Bearer <CFS.Admin access token>`
- `X-Client-Id: <client GUID>`
- `X-Site-Id: <site GUID>`

`X-Client-Id` is mandatory for this endpoint for all callers. For non-SystemAdmin callers it must match the signed client scope in the CFS.Admin token. A mismatched value returns `403 Forbidden`. Missing/invalid tenant headers return `400 Bad Request`.
