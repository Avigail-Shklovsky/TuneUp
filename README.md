# TuneUp

A personal platform that analyzes your musical taste, helps you discover new music,
and matches songs to your level and goals as a bass player.

## Tech stack

- **Backend:** ASP.NET Core Web API (.NET 10), Entity Framework Core
- **Frontend:** Angular 22 (`client/`)
- **Database:** SQL Server

## Solution structure

```
TuneUp.slnx
src/
  TuneUp.Domain          Entities. No dependencies.
  TuneUp.Application     Business logic, services, DTOs. Depends on Domain.
  TuneUp.Infrastructure  EF Core, SQL Server, external integrations (Spotify). Depends on Application.
  TuneUp.Api             Controllers and HTTP pipeline. Composes everything.
tests/
  TuneUp.UnitTests         Business logic tests with in-memory fakes (no database).
  TuneUp.IntegrationTests  API tests against a real SQL Server test database.
client/                  Angular app.
docs/design-demos/       Static mockups of upcoming screens (open index.html in a browser).
```

Dependencies point inward: the recommendation logic in `Application` never
references Spotify or the database directly.

## Prerequisites

- .NET SDK 10 (pinned in `global.json`)
- SQL Server (local instance or LocalDB)
- Node.js LTS + Angular CLI (for the client)

## Running locally

The development connection string (`src/TuneUp.Api/appsettings.Development.json`)
points to a local SQL Server instance with Windows authentication and a database named `TuneUp`.

The API needs secrets that are **not** in the repository: the JWT signing key and the
Spotify app credentials (from the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard)).
Set them once per machine with the setup script. It generates the JWT key, asks for the Spotify
values (the secret is masked), stores everything in .NET user-secrets, and never prints values:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/setup-dev-secrets.ps1
```

The Spotify app must have this redirect URI registered (Spotify rejects `localhost`; use the loopback IP):
`http://127.0.0.1:5051/api/integrations/spotify/callback`

Then:

```bash
dotnet tool restore
dotnet ef database update --project src/TuneUp.Infrastructure --startup-project src/TuneUp.Api
dotnet run --project src/TuneUp.Api --launch-profile http
```

The API listens on `http://localhost:5051`.
Check it with `GET http://localhost:5051/api/health`, which also verifies the database connection.

### Client

```bash
cd client
npm install
npm start
```

Open `http://localhost:4200`. During development, requests to `/api` are proxied
to the API on port 5051 (`client/proxy.conf.json`), so the API must be running too.

### Tests

```bash
dotnet test
```

Integration tests (`tests/TuneUp.IntegrationTests`) boot the API in memory and use
throwaway `TuneUp_Tests_xxxxxxxx` databases, which are migrated before the tests and dropped after them.
Set `TUNEUP_TEST_CONNECTION` to point them at a different SQL Server.

### Adding a migration

```bash
dotnet ef migrations add <Name> --project src/TuneUp.Infrastructure --startup-project src/TuneUp.Api --output-dir Persistence/Migrations
```

## Roadmap

1. Project foundation  <- done
2. Users & authentication  <- next
3. Spotify integration
4. Music profile
5. Music discovery
6. Bass profile
7. Bass difficulty & recommendations
8. Practice tracker
