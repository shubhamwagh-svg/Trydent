# CFS Backend API

CFS (Container Freight Station) Backend Microservices built with .NET 9, FastEndpoints, MediatR CQRS, FluentValidation, and PostgreSQL / EF Core.

## Microservices Architecture

The repository consists of two core backend microservices:

1. **CFS.Admin** (`CFS.Admin/`)
   - Production administration and identity service.
   - Manages clients, sites, users, roles, user-site assignments, and client-scoped administration.
   - Issues RSA-signed JWT access tokens and rotating refresh tokens.
   - Enforces administrative role hierarchy (`SystemAdmin`, `ClientAdmin`, `SiteAdmin`, `User`).
   - See [CFS.Admin/README.md](CFS.Admin/README.md) and [CFS.Admin/ARCHITECTURE.md](CFS.Admin/ARCHITECTURE.md) for details.

2. **CFS.Gate** (`CFS.Gate/`)
   - CFS Gate microservice for container Gate IN / Gate OUT processing.
   - Handles gate events, truck & container tracking, driver records, and camera image capture.
   - Integrates with AWS S3 for image storage and PostgreSQL for persistence.
   - Validates CFS.Admin-issued RSA JWT tokens using public keys.
   - See [CFS.Gate/README.md](CFS.Gate/README.md) for details.

## Development Requirements

- .NET 9 SDK
- Visual Studio 2022 or VS Code with C# Dev Kit
- PostgreSQL 15+
- Docker Desktop (optional, for local containerized setup)
