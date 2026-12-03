# CostCast: technical plan (v1.1)

Status: draft for approval · 3 Dec 2026
Design prototype: `design/` (open `canvas.json` boards in the design canvas, or read the `.dc.html` files; all UI copy is final Turkish text).

## 1. Decisions

| Topic | Decision |
|---|---|
| Backend | .NET 10 (LTS, supported to Nov 2028), ASP.NET Core Web API, EF Core 10 + Npgsql. .NET 8 was dropped: its support ended on 10 Nov 2026. |
| Frontend | React 18 + TypeScript, built with Vite, served by the same ASP.NET Core site (one IIS site, one deploy) |
| Database | PostgreSQL (16 or the version IT already runs) |
| Hosting | IIS on Windows Server with the ASP.NET Core 10 Hosting Bundle (offline installer). Nothing is loaded from the internet at runtime: fonts (Lexend, Source Sans 3) and all JS/CSS are bundled. |
| Sign-in | Windows sign-in (Negotiate/Kerberos via IIS) with a username/password fallback checked against the institution directory (LDAP bind). Passwords are never stored. |
| Roles | Assigned by an admin inside CostCast: `Admin`, `TeamLead`, `PM`. A user can hold more than one. |
| Source control | Git (this repo). Azure DevOps Server integration (server build `AzureDevOpsServer_20260729.4`) comes later; the code talks to it through an interface with a dummy address for now. |
| Language | Turkish UI only; tr-TR formats (36.879.866 ₺, %7, 3 Ara 2026). |
| Licences | Only free, open-source products and tools; no commercial products or commercially licensed libraries. Examples: Podman (not Docker Desktop), PostgreSQL, OpenXML SDK (MIT), xUnit. Not allowed: MediatR, AutoMapper, FluentAssertions 8+ (commercial licences since 2025). |
| Local database | PostgreSQL 18 in Podman (`scripts/dev-db.ps1`, port 5433). |

## 2. Who can do what

| Action | PM | TeamLead | Admin |
|---|---|---|---|
| See projects | Only projects where they are one of the (max 2) PMs | All | All |
| Create project, open Rev, edit draft Rev, mark as sent, unlock | On own projects | All | All |
| Notes and open issues (also on sent Revs) | On own projects | All | All |
| Ekip view | – | Yes | Yes |
| Title-cost tables, default rates, USD default rate, units | Read | Edit | Edit |
| Users and roles | – | – | Edit |

Every write is logged with user and time (`AuditLog`), which also covers "who marked Rev.3 as sent".

## 3. Solution layout

```
src/
  CostCast.Domain/          entities, cost engine (pure C#, no I/O), rules (freeze, checklist)
  CostCast.Infrastructure/  EF Core + migrations, LDAP, Word (OpenXML SDK), file store, Azure DevOps client
  CostCast.Api/             controllers, auth, hosts the React build from wwwroot
  CostCast.Web/             React app (Vite), screens from design/
tests/
  CostCast.Domain.Tests/    xUnit, incl. golden numbers from the design (Rev.3 = 36.879.866 ₺)
  CostCast.Api.Tests/       API tests against a local PostgreSQL
design/                     clickable prototype (source of truth for screens and copy)
docs/                       this plan, deployment notes
```

## 4. Data model (main tables)

- `User` (directory account, display name, roles, active)
- `Project` (name, client, start month, duration, status: open / won / lost / cancelled + reason, Azure DevOps project id, optional)
- `ProjectMember` (project, user, role in project = PM; max 2 enforced)
- `Rev` (project, number, kind: contract / price-only / specification, status: Draft / Sent, sent at/by, unlock history, copied-from Rev)
- `RevAssumptions` (salary raise %, price increase %, kurum payı %, tolerans %, price date, USD rate + date, title-cost table used) — copied into the Rev and frozen when sent
- `PersonnelRow` (unit, title, people, start month, duration, work ratio %) and `OtherCost` (name, price, purchase month)
- `TitleCostTable` (effective date, saved by/at) + `TitleCostEntry` (title, monthly cost); `Title`, `Unit`
- `Document` (Rev, kind: client contract / our contract / offer letter / backing file, file name, size, hash, version, uploaded by/at, content in PostgreSQL `bytea`, max 25 MB)
- `ContractChange` (Rev, article no, title, kind, before, after, client comment, impact: yes/no/unknown, manual or detected) — detection in phase 2, manual entry from phase 1
- `Note` (Rev, author, text, Azure work item id, publish state: pending / published / failed)
- `Issue` (project, text, Rev, article, done)
- `Scenario` (Rev, note, duration, people per row, other-cost prices, flags) — phase 2
- `OfferLetter` (Rev, amount at generation, template, settings, payment plan rows) — "current" = amount equals the Rev's offer amount
- `AuditLog`, `AppSetting` (default rates, USD default)

## 5. Cost engine

One C# implementation in `CostCast.Domain`, used by every screen through the API (`POST /api/revs/{id}/calculate` for live edits, debounced). `decimal` throughout, rounding only for display.

- Calendar: month index from the title-cost table date. Salary updates on calendar January and July whatever the project start month; a newer title-cost table replaces the assumed raise from its effective month.
- Personnel row: Σ over active months of people × ratio × title cost × raise factor.
- Other cost: price × (1 + yearly increase)^((purchase month − price date) / 12).
- Offer = cost × (1 + kurum payı + tolerans). USD = offer / user-entered rate (display only).
- Differences (Rev.3 vs Rev.2, scenario vs Rev) are taken between the rounded amounts shown on screen, so the numbers on a screen always add up.
- Golden tests reproduce the design numbers (cost 30.229.398 ₺, offer 36.879.866 ₺, Rev.2 36.069.206 ₺, title-cost update +842.489 ₺, 20-month scenario, etc.) so the app and the prototype cannot drift.

## 6. Word documents (OpenXML SDK)

- Phase 1: store and version uploaded .docx files; generate the offer letter from a .docx template with placeholders (`{{ToplamTutar}}`, `{{TutarYazıyla}}`, `{{OdemePlani}}` …). Until the real template arrives, a built-in template is used.
- Phase 2: compare two contract versions (paragraph/article level, tracked changes and comments read from the file) and list changed articles. Manual entry stays as the fallback. Needs real sample contracts before it starts.

## 7. Azure DevOps Server integration

Behind `IAzureDevOpsClient` with two implementations:
- `FakeAzureDevOpsClient` (default now): returns sample projects, "publishes" notes with generated ids, so all screens work end to end.
- `AzureDevOpsServerClient` (later): REST API of the on-premises server, configured in `appsettings.json`:

```json
"AzureDevOps": {
  "Enabled": false,
  "BaseUrl": "https://azuredevops.kurum.local/KurumKoleksiyonu",
  "WorkItemType": "Task",
  "ApiVersion": "7.1",
  "Auth": "Windows"
}
```

Server: `AzureDevOpsServer_20260729.4` (July 2026 build). The REST API version is a setting, not hard-coded: it starts at `7.1` (the version current Azure DevOps Server releases accept for projects and work items) and is checked against the real server before go-live, e.g. `GET {BaseUrl}/_apis/projects?api-version=7.1`. If the server offers a newer version, only the setting changes.

Features: list my Azure DevOps projects (pick when creating a project, or link later), publish each meeting note as a work item ("Rev.3 toplantısı · 2 Ara 2026", body = note text, link back to CostCast), show its state. Publishing goes through an outbox table with retry, so a server outage never blocks writing a note. The REST `api-version` comes from configuration (see above).

## 8. Phase plan

**Phase 1: first usable version** (replace Excel for one project end to end)
1. Skeleton: solution, React app, IIS-ready hosting, PostgreSQL migrations, seed data, CI-free local build script.
2. Sign-in (Windows + directory password), users and roles admin screen (not in the design yet; simple table).
3. Cost engine + golden tests.
4. Unvanlar ve Maliyetler: title-cost tables, default rates, USD default.
5. Projects: list by role (Projelerim / Ekibin projeleri), new project (incl. Azure project pick via fake client), project page, two PMs, Sonuçlandır.
6. Rev: open Rev (copy previous, title-cost choice), Rev summary, upload files, manual contract changes + impact marking, notes (+ publish via fake client), open issues, checklist, mark as sent / freeze / unlock.
7. Maliyet hesabı and Varsayımlar ve dönemler screens.
8. Teklif belgesi: settings, payment plan, generate .docx, "current / stale" status.
9. Ekip view.

**Phase 2**: automatic Word contract comparison (done, first version), Rev karşılaştırması (done), Pazarlık (done), sensitivity on Varsayımlar (done).

**Word contract comparison** (`ContractText`, `ContractComparer`):
- When the client's .docx is uploaded to a Contract Rev, it is compared with the previous Rev's contract: ours, or the client's when ours is missing. The changed, added and removed articles are filled in automatically.
- **Headings recognised:**
  - "MADDE 5 – KAPSAM" and "Madde 5.3"
  - "5.3 …" (sub-levels with 1–2 digits, so amounts like "1.500.000 TL" are not taken)
  - Word's automatic decimal numbering, including "Madde %1"-style labels
  - Plain "1." / "1)" only when the contract has no "Madde" headings
- **Matching rules:**
  - Tracked changes are read as accepted.
  - Whitespace and quote/dash differences are ignored.
  - A renumbered article with the same text is not a change.
- **On re-upload:** hand-entered articles stay, and the cost assessment of an unchanged article is kept. When no articles are recognised, nothing is guessed and the PM enters them by hand.
- **Still to do:** tune it with real sample contracts from the institution.

**Pazarlık** (Rev tab):
- The client's target amount is stored on the Rev and can be set after sending.
- A scenario stores only its changes, keyed by the Rev's line ids: project duration, head count per personnel line, price per other cost; 0 removes a line. Saving the cost keeps line ids, so saved scenarios stay valid.
- A different duration keeps the same team: every start month, line length and purchase month scales in proportion.
- Saved scenarios are recalculated against the Rev's current lines, title costs and assumptions each time.
- A scenario can be applied to a draft Rev (lines, months and duration change; optimistic concurrency applies). Or a sent latest Rev can open the next Rev from it: the new Rev's copied lines get the changes, and a note records which scenario was used.

Rev karşılaştırması explains the offer difference step by step, so the items always add up to it (`RevComparer`):
1. Each changed personnel or other-cost line, priced with the earlier Rev's assumptions. Lines are matched through the copy chain, even across several Revs.
2. The schedule: start, duration and price date.
3. The rates: title costs, salary raise and price increase.
4. Kurum payı and tolerans.

Steps 1–3 include the earlier Rev's kurum payı and tolerans. Rounding (a few TL) goes to the largest item.
**Phase 3**: real Azure DevOps Server client, CI/CD pipeline on Azure DevOps Server, Excel import.

## 9. Air-gapped build and deploy

- Packages: NuGet and npm packages must come from an internal feed (Azure Artifacts on the Azure DevOps Server can host both) or from an offline cache prepared once. To check with IT.
- Build: `scripts/build-release.ps1` runs the tests and makes one zip: the published site, a self-contained migration tool (`efbundle.exe`) and the deploy script. The pipeline comes with phase 3 and can call the same script.
- Deploy: `deploy-iis.ps1` on the server (details in [deployment.md](deployment.md)). It creates the app pool and the site, applies migrations, backs up the previous version, does a health check, and can roll back.
- IIS site: enable both Anonymous and Windows Authentication (the app decides per endpoint; only /api/auth/windows asks for the Windows sign-in). The app pool is always running for the meeting-note publisher.
- Server settings: one file, `appsettings.Production.json` next to the site. Deploys never overwrite it. Sign-in cookie keys are kept in a separate folder, so deploys don't sign users out.
- Server prerequisites: ASP.NET Core 10 Hosting Bundle, IIS Windows Authentication (and Application Initialization), PostgreSQL. No directory service account: the password sign-in binds to LDAP as the user.
- Operations: errors go to the Windows Application event log (IIS AspNetCore Module); `/api/health`; nightly `pg_dump` backup (to set up with IT).

## 10. Open items

- Real offer-letter template and sample contracts (needed for phase 1 step 8 polish and phase 2).
- Internal NuGet/npm feed availability.
- Directory details: domain name, LDAP server, base DN.
- Server: IIS server name, HTTPS certificate, PostgreSQL connection.
- PostgreSQL server OS and version.
