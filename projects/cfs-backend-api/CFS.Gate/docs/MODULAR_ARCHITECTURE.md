# CFS.Gate Modular Architecture

This solution uses feature-oriented organization and Single Responsibility Principle without changing API contracts or business behavior.

## API

`CFS.Gate.Api/Endpoints` contains one folder per feature. All endpoint, request, response, and API DTO classes for a feature live directly in that feature folder; there are no nested Create/Get/Request/Response/Dto folders.

```text
Endpoints/
  Common/
  GateEvents/
  Visits/
  Devices/
  Images/
```

## Application

Each feature contains direct `Command`, `Query`, and/or `Dto` folders. Command and Query folders contain their command/query, handler, and validator files directly, with no operation-level subfolders.

```text
GateEvents/
  Command/
  Dto/
Devices/
  Command/
  Query/
  Dto/
Visits/
  Query/
  Dto/
Images/
  Query/
  Dto/
```

## Domain

Domain entities remain one type per file under `Entities`, with `Enums` and `Exceptions` as peer folders.

## Infrastructure

Repositories remain under `Repositories`; EF Core context/configuration remains under `Data`, with `Config`, `Migrations`, and `Interceptors`.

## Tests

All unit tests are consolidated into a single `CFS.Gate.Test` project. Test folders may group tests by concern while keeping one test assembly for the solution.
