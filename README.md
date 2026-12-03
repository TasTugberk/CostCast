# CostCast

Proje maliyet öngörüsü ve teklif yönetimi. Replaces the departments' Excel sheets for calculating and negotiating project offers in rounds (Rev.0, Rev.1 …) with the client.

- Design prototype: [design/](design/) (14 screens, Turkish UI copy is final)
- Technical plan: [docs/technical-plan.md](docs/technical-plan.md)

## Rules

- Only free, open-source products and tools. No commercial products, no paid or commercially licensed libraries (e.g. Podman instead of Docker Desktop; no MediatR, AutoMapper or FluentAssertions 8+).
- Runs on an air-gapped network: nothing may be loaded from the internet at runtime (fonts and scripts are bundled).

## Development setup

Requirements: .NET 10 SDK, Node.js (LTS or newer), Podman.

```powershell
./scripts/dev-db.ps1                      # PostgreSQL in Podman on localhost:5433
cd src/CostCast.Web; npm install; npm run build; cd ../..
dotnet run --project src/CostCast.Api     # http://localhost:5050
```

For frontend work, run `npm run dev` in `src/CostCast.Web` (http://localhost:5173, `/api` is proxied to the API).

Development sign-in (test users from `appsettings.Development.json`, no real directory):

| User | Password | Role |
|---|---|---|
| `admin` | `dev-admin` | Admin (created on first sign-in) |
| `ekaya`, `sarslan`, `ademir` | `dev-pm`, `dev-pm`, `dev-lead` | must be added by the admin first |

Shortcut for development only: `http://localhost:5050/api/auth/dev-login?user=admin&to=/unvanlar` signs in a test user (exists only in the Development environment with the test directory).

Directory (LDAP) settings: the defaults are placeholders in the `Directory` section of `src/CostCast.Api/appsettings.json`. On the server, every setting (database, directory, Azure DevOps) is changed in one file only: `C:\CostCast\app\appsettings.Production.json`, which deploys never overwrite.

Tests: `dotnet test`

## Release and deploy

```powershell
./scripts/build-release.ps1      # tests + one zip in out/
```

On the server, run `deploy-iis.ps1` from the unzipped package as administrator. See [docs/deployment.md](docs/deployment.md), or the Turkish step-by-step guide with HTTPS certificates: [docs/kurulum-iis.md](docs/kurulum-iis.md).

## Branching

- `main` is always buildable.
- Every change gets its own branch, `feature/<name>` or `fix/<name>`, merged into `main` with a merge commit (`git merge --no-ff`).
