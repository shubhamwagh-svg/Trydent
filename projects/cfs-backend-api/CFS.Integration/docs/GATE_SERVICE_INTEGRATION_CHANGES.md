# Gate service changes required for end-to-end integration

The Integration service is complete as an external integration boundary, but the existing Gate service
does not currently contain a gate-pass command consumer or a transactional outbox publisher.

For full end-to-end behavior add two capabilities to CFS.Gate:

1. **Consume `gate-commands`**
   - Message subjects:
     - `gate-pass.received.v1`
     - `gate-pass.updated.v1`
   - Body: `GatePassCommandMessageV1` documented in `docs/WIRE_CONTRACTS.md`.
   - Use `MessageId` as the idempotency key.
   - Persist the command/inbox state before completing the Service Bus message.
   - Never query the Integration database directly.

2. **Publish confirmed Gate business events**
   - After a confirmed Gate IN: `container.arrived`
   - After a confirmed Gate OUT: `container.departed`
   - Confirmed gate problem: `container.exception`
   - Write the event to a Gate outbox table in the same PostgreSQL transaction as the Gate event.
   - A Gate background publisher sends the outbox record to topic `cfs-business-events`.
   - Do not call third-party webhook URLs from Gate.

Recommended event body is `BusinessEventMessageV1` from `docs/WIRE_CONTRACTS.md`.

The uploaded Gate solution already has:
- .NET 9 + FastEndpoints + MediatR + FluentValidation
- PostgreSQL
- JWT validation from CFS.Admin
- correlation IDs and health endpoints
- Azure-ready Docker/Kubernetes structure

Keep those conventions when adding Gate Service Bus integration.
