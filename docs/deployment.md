# Deploying CostCast to IIS

CostCast runs as a single IIS site: the API and the React app together. The server needs no internet access, no
.NET SDK and no Node.js. Everything comes in one release package.

## 1. Server prerequisites (once)

| What | How (offline) |
|---|---|
| IIS with **Windows Authentication** | Server Manager → Web Server (IIS) → Security → Windows Authentication. Or: `Install-WindowsFeature Web-Server, Web-Windows-Auth, Web-AppInit` |
| **IIS Application Initialization** (recommended) | Included in the command above (`Web-AppInit`). It starts CostCast together with IIS, so meeting notes reach Azure DevOps even before anyone opens the site. |
| **ASP.NET Core 10 Hosting Bundle** | Download the offline installer (`dotnet-hosting-10.x.x-win.exe`) on a machine with internet, copy it over, install it, then run `iisreset`. |
| **PostgreSQL** (16 or later) | A database `costcast` and a user that owns it. It can be on the same server or elsewhere. |
| HTTPS certificate (recommended) | From the institution's certificate authority. Bind it to the site in IIS Manager after the first deploy. |

## 2. Build the package (on a build machine)

Needs the .NET 10 SDK, Node.js 22, and access to NuGet/npm (internet or the internal feed).

```powershell
./scripts/build-release.ps1
```

This runs all tests and writes `out/CostCast-<date>-<commit>.zip`, about 60 MB:

| In the package | What it is |
|---|---|
| `app/` | The published site |
| `migrate/efbundle.exe` | Applies database migrations (self-contained, no .NET needed) |
| `deploy-iis.ps1` | The deploy script |
| `appsettings.Production.template.json` | Server settings template |
| `version.txt` | Version |

### Or on Azure DevOps Server

`azure-pipelines.yml` runs the same script on every push to `main`, `feature/*` and `fix/*`, and shows each test in the run. Builds from `main` also publish the zip as the `CostCast` artifact.

To set it up:
1. Install a self-hosted Windows agent with the .NET 10 SDK and Node.js 22. It must reach the internal NuGet/npm feed.
2. Put the agent's pool name in `pool.name`; the file uses `Default`.
3. Create a pipeline from the file.

## 3. First deploy

Copy the zip to the server, unzip it, and open PowerShell **as administrator** in that folder.

```powershell
.\deploy-iis.ps1                 # site on port 80
.\deploy-iis.ps1 -Port 8080      # or another port
.\deploy-iis.ps1 -HostName costcast.kurum.local
```

The first run creates `C:\CostCast\app\appsettings.Production.json` and stops. Fill in that file, then run the
script again.

| Setting | What to enter |
|---|---|
| `ConnectionStrings:CostCast` | The PostgreSQL connection |
| `Directory` | Domain, LDAP server, base DN, and the first administrator account(s) as `DOMAIN\user`. These people become admins on their first sign-in and give everyone else their roles. |
| `AzureDevOps` | Leave `Enabled: false` until IT is ready. To connect, see "Connecting Azure DevOps Server" below. |

**This file is the only place to change server settings.** Deploys never overwrite it, and every value in it
overrides the defaults in `appsettings.json`.

The file holds the database password, so the script makes it readable only by:
- Administrators and SYSTEM
- the person who ran the script
- the CostCast app pool (read only)

Other local users can't open it. Edit it with an editor started **as administrator**. The `backups` and `keys` folders get the same protection. Backups contain a copy of the settings file.

The second run:

- checks the prerequisites
- creates the app pool and the site, with Anonymous and Windows Authentication both on and the site always running
- applies the database migrations
- copies the site into place
- calls `/api/health`, which must report that the database answers

### HTTP or HTTPS

CostCast works both ways, and you can switch at any time.

**Without a certificate (HTTP):** the site runs over HTTP, as installed above. The login page warns users that the connection isn't encrypted, and suggests Windows sign-in. With password sign-in, the password crosses the network readable. The deploy script prints a warning on every run.

**With a certificate (HTTPS, recommended):**
1. Get a certificate for the site's name from IT, for example `costcast.kurum.local`.
2. Import it into the computer's Personal store (`Cert:\LocalMachine\My`).
3. Run:

```powershell
.\deploy-iis.ps1 -HostName costcast.kurum.local -CertificateThumbprint <thumbprint>
```

The script adds the HTTPS binding (port 443, change it with `-HttpsPort`) and switches CostCast to HTTPS-only:
- HTTP addresses redirect to HTTPS (only `/api/health` stays on HTTP for the script's own check).
- Browsers are told to stay on HTTPS.
- The sign-in cookie never travels over HTTP.

The setting is stored as app pool environment variables (`Security__HttpsOnly`, `Security__HttpsPort`) and kept on later runs. To go back to HTTP: `.\deploy-iis.ps1 -DisableHttps`.

## 4. Updating

Unzip the new package and run `.\deploy-iis.ps1` again. During the update, users see a "CostCast güncelleniyor"
page for a few seconds. Before copying, the script backs up the current version to `C:\CostCast\backups\` and
keeps the last 5.

**Back up the database before updates that include migrations:**

```powershell
pg_dump -Fc -f costcast-<date>.dump costcast
```

## 5. Rolling back

```powershell
.\deploy-iis.ps1 -Rollback
```

This puts the newest backup back. **Database migrations are not undone.** If the failed version changed the
database, restore the database backup as well.

## Connecting Azure DevOps Server

CostCast lists each PM's Azure DevOps projects, so a CostCast project can be linked to one. It also turns meeting notes into work items in that project.

**How users sign in to Azure DevOps (default `"Auth": "UserPat"`):** each person uses their own personal access token (PAT). Nothing has to be set up for CostCast's own account.

1. In Azure DevOps, the person creates a token: their picture → *Security* → *Personal access tokens* → *New Token*. Scopes:
   - **Work Items: Read & write**
   - **Project and Team: Read**
   Azure DevOps shows the token once, together with its expiry date.
2. In CostCast, the person opens **Hesabım** (their name at the top right), pastes the token and the expiry date, and saves.
3. CostCast checks the token with the server before saving it. It stores the token encrypted with the server's Data Protection keys (`C:\CostCast\keys`, DPAPI) and never shows it again.
4. The PM then sees **the projects they can see** in Azure DevOps. Notes they mark for publishing become work items **created by them**.
5. **When a token expires or is revoked:** CostCast stops using it, shows "anahtarınız geçersiz" on Hesabım and on waiting notes, and publishes the notes once a new token is entered. Hesabım also reminds the person two weeks before the expiry date they entered.

If `C:\CostCast\keys` is lost, stored tokens can't be read anymore, and each person simply enters theirs again.

**Turning it on.** In `appsettings.Production.json`, set `AzureDevOps:BaseUrl` to the collection address, for example `https://azuredevops.kurum.local/KurumKoleksiyonu`, and `"Enabled": true`. Then run `iisreset` or recycle the app pool. Ask IT whether personal access tokens are allowed and what their longest lifetime is.

**Alternatives (one account for everyone):**
- `"Auth": "Windows"`: CostCast signs in with the app pool's Windows account. With the default identity that is the server's computer account (`KURUM\SUNUCU$`), so IT must add that account to the projects.
- `"Auth": "Pat"`: one service user's token, in `AzureDevOps:PersonalAccessToken` or the environment variable `AzureDevOps__PersonalAccessToken`.

In both alternatives every PM sees the same project list, and Azure shows CostCast's account as the creator of the work items.
## Folders on the server

| Folder | Contents |
|---|---|
| `C:\CostCast\app` | The site, plus `appsettings.Production.json` |
| `C:\CostCast\keys` | Sign-in cookie keys, encrypted with DPAPI. Keep them: if they are lost, everyone simply signs in again. |
| `C:\CostCast\backups` | Previous versions |

Use `-Root` to put these folders somewhere else.

## Logs

CostCast writes one file per day to `C:\CostCast\logs\costcast-YYYYMMDD.log` and keeps the last 30 days. Change this with `Logs:RetainDays`. Each line has the time, level, account and message:

```
2026-12-03 22:15:32.720 +03:00 [INF] kurum\ekaya Serilog.AspNetCore.RequestLoggingMiddleware: GET /api/projects → 200 in 294 ms
2026-12-03 22:15:33.112 +03:00 [WRN] - Auth: Failed sign-in (password): ekaya
```

**What is logged:**
- every API call, with its status and duration
- sign-ins, refused sign-ins and sign-outs
- errors, including directory and Azure DevOps failures
- startup failures

**What is never logged:** passwords, the database connection, file contents.

Levels are set in the `Serilog` section of `appsettings.json`. For more detail while troubleshooting, add this to `appsettings.Production.json`:

```json
"Serilog": { "MinimumLevel": { "Default": "Debug" } }
```

Only administrators and the app pool can read the logs folder.

## Troubleshooting

| Symptom | Where to look |
|---|---|
| HTTP 500.30 / 500.19 | Event Viewer → Windows Logs → Application, source "IIS AspNetCore Module V2". 500.19 usually means the Hosting Bundle is missing or IIS was not restarted after installing it. |
| Health check says the database does not answer | `ConnectionStrings:CostCast`; firewall to PostgreSQL; `pg_hba.conf` on the database server |
| Windows sign-in asks for a password, or fails | The site must be in the browser's Local intranet zone. The site's address must have an SPN if Kerberos is required (ask IT). |
| Users are signed out after every recycle | The app pool must be able to write to `C:\CostCast\keys`. The script grants this. |
