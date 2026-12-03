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

Tests: `dotnet test`

## Branching

- `main` is always buildable.
- Every change gets its own branch, `feature/<name>` or `fix/<name>`, merged into `main` with a merge commit (`git merge --no-ff`).
