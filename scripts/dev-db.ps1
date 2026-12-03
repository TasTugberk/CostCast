<#
  Starts the development PostgreSQL in Podman (free, open source; no Docker Desktop).
  - Uses the local postgres:18-alpine image, pulls it only if missing.
  - Container "costcast-postgres", port 5433 (5432 is often used by other projects), data in volume "costcast-pgdata".
  Usage:  ./scripts/dev-db.ps1          start (create if needed)
          ./scripts/dev-db.ps1 -Stop    stop
          ./scripts/dev-db.ps1 -Reset   delete container and data, then start fresh
#>
param([switch]$Stop, [switch]$Reset)
$ErrorActionPreference = 'Stop'

$Image = 'docker.io/library/postgres:18-alpine'
$Name = 'costcast-postgres'
$Volume = 'costcast-pgdata'
$Port = 5433

# Podman on Windows runs in a WSL machine; make sure it is up.
$running = podman machine list --format '{{.Running}}' 2>$null
if ($running -notcontains 'true') { podman machine start | Out-Null }

if ($Stop) { podman stop $Name | Out-Null; Write-Host "Stopped $Name"; exit 0 }

if ($Reset) {
  podman rm -f $Name 2>$null | Out-Null
  podman volume rm $Volume 2>$null | Out-Null
}

podman image exists $Image
if ($LASTEXITCODE -ne 0) { podman pull $Image }

podman container exists $Name
if ($LASTEXITCODE -ne 0) {
  podman run -d --name $Name `
    -e POSTGRES_USER=costcast -e POSTGRES_PASSWORD=costcast_dev -e POSTGRES_DB=costcast `
    -p "127.0.0.1:${Port}:5432" -v "${Volume}:/var/lib/postgresql" $Image | Out-Null
} else {
  podman start $Name | Out-Null
}

# Wait until the server accepts connections (PostgreSQL 18 images keep data under /var/lib/postgresql).
$ok = $false
for ($i = 0; $i -lt 30; $i++) {
  podman exec $Name pg_isready -U costcast -d costcast 2>$null | Out-Null
  if ($LASTEXITCODE -eq 0) { $ok = $true; break }
  Start-Sleep -Seconds 1
}
if (-not $ok) { podman logs --tail 20 $Name; throw "PostgreSQL did not start. See the log above." }

Write-Host "PostgreSQL ready on localhost:$Port (db costcast, user costcast, password costcast_dev; development only)"
