# CFS Admin Architecture

## Dependency direction

```text
CFS.Admin.Api
    |  FastEndpoints, HTTP/JWT transport, request context
    v
CFS.Admin.Application
    |  MediatR CQRS, FluentValidation, Mapster mappings,
    |  Ardalis.Result, authorization/workflow orchestration,
    |  interfaces for persistence/security/external services
    v
CFS.Admin.Domain
       entities, role/permission model, domain state

CFS.Admin.Infrastructure
    |-- implements Application abstractions
    |-- EF Core/PostgreSQL repositories and UnitOfWork
    |-- JWT signing/password hashing
    |-- SMTP password-reset delivery
    `-- auditing/database initialization
```

`Application` does not reference ASP.NET Core, Entity Framework Core, or Infrastructure.

## Request flow

```text
HTTP request
  -> FastEndpoint (bind transport DTO only)
  -> Mapster -> MediatR command/query
  -> RequestLoggingBehavior
  -> ValidationBehavior -> FluentValidation
  -> Handler
       -> authorize current client/site scope
       -> load through IAdminRepository
       -> coordinate domain state changes
       -> IUnitOfWork.SaveChangesAsync()
       -> audit / token / notification abstraction
       -> Ardalis.Result
  -> Ardalis.Result.AspNetCore mapping
  -> HTTP response
```

## Feature layout

Application use cases are grouped by business capability:

- `Authentication`: login, refresh, context selection, password lifecycle, logout, current-user queries, JWKS and access-token validation.
- `Clients`: list/create/update/activate/deactivate clients.
- `Sites`: list/create/update/activate/deactivate sites.
- `Users`: list/read/create/update/activate, system/client/site role assignment.
- `Roles`: role catalogue query.
- `Common`: authorization rules, password policy, validation and logging pipeline behaviors.
- `Abstractions`: current user/request context, repository, unit of work, token/password/reset notifier and audit contracts.

## Authorization boundary

Authorization is enforced inside Application handlers rather than in FastEndpoints. The API authenticates the JWT and exposes `ICurrentUser`; handlers enforce SystemAdmin, ClientAdmin and SiteAdmin scope. Site/client context in a JWT is revalidated against current database state during bearer-token validation.

## Validation

FastEndpoints performs HTTP model binding. Business/use-case validation is centralized in MediatR's `ValidationBehavior<TRequest,TResponse>`, which runs all FluentValidation validators registered from the Application assembly. Validation failures are converted to RFC-style HTTP validation responses by the API exception handler.

## Adding a use case

1. Add a command/query and response DTO under the relevant `CFS.Admin.Application` feature.
2. Add a FluentValidation validator when the request has input rules.
3. Add its MediatR handler; perform authorization and workflow orchestration there.
4. Add/extend an Application abstraction instead of referencing EF/HTTP/external implementation directly.
5. Implement the abstraction in Infrastructure.
6. Add a thin FastEndpoint that maps the request with Mapster and calls `ISender.Send()`.
7. Add Application unit tests and, when persistence/HTTP behavior matters, integration tests.
