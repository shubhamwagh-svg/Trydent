# Internal wire contracts

## Inbound gate command (`gate-commands`)

```json
{
  "schemaVersion": 1,
  "messageId": "00000000-0000-0000-0000-000000000001",
  "partnerId": "00000000-0000-0000-0000-000000000002",
  "clientId": null,
  "siteId": null,
  "action": "CREATE",
  "gatePassNumber": "GP-SAR-2026-00981",
  "containerNumber": "MSCU1234567",
  "containerSize": "20",
  "cargoStatus": "LOADED",
  "cycleType": "IMPORT",
  "gateType": "GATE_IN",
  "gatePassStatus": "GATEPASS_CREATED",
  "receivedAt": "2026-10-01T08:00:00Z",
  "correlationId": "trace-id"
}
```

## Confirmed business event (`cfs-business-events` topic)

```json
{
  "schemaVersion": 1,
  "eventId": "a1111111-1111-4111-8111-000000000001",
  "eventType": "container.arrived",
  "occurredAt": "2026-09-23T07:31:00Z",
  "clientId": null,
  "siteId": "e2222222-2222-4222-8222-222222222222",
  "containerNumber": "MSCU1234567",
  "gatePassNumber": "GP-SAR-2026-00981",
  "visitId": "6c9ecb91-1d81-4c0e-9f95-19a272121111",
  "data": {
    "gateType": "GATE_IN",
    "deviceId": "GATE-01",
    "truckNumber": "MH04AB1234"
  }
}
```

Allowed webhook event types in v1:
`container.arrived`, `container.moved`, `container.on_truck`, `container.departed`,
`container.exception`, `task.completed`, `hold.changed`.
