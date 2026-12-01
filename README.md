# TuneUp

A personal platform that analyzes your musical taste, helps you discover new music,
and matches songs to your level and goals as a bass player.

## Tech stack

- **Backend:** ASP.NET Core Web API (.NET 10), Entity Framework Core
- **Frontend:** Angular (coming soon)
- **Database:** SQL Server

## Solution structure

```
TuneUp.slnx
src/
  TuneUp.Domain          Entities. No dependencies.
  TuneUp.Application     Business logic, services, DTOs. Depends on Domain.
  TuneUp.Infrastructure  EF Core, SQL Server, external integrations (Spotify). Depends on Application.
  TuneUp.Api             Controllers and HTTP pipeline. Composes everything.
```

Dependencies point inward: the recommendation logic in `Application` never
references Spotify or the database directly.

## Prerequisites

- .NET SDK 10 (pinned in `global.json`)
- SQL Server (local instance or LocalDB)
- Node.js LTS + Angular CLI (for the client)

## Running locally

```bash
dotnet build
dotnet run --project src/TuneUp.Api
```

The API listens on `http://localhost:5051` (HTTP profile).

## Roadmap

1. Project foundation  <- in progress
2. Users & authentication
3. Spotify integration
4. Music profile
5. Music discovery
6. Bass profile
7. Bass difficulty & recommendations
8. Practice tracker
