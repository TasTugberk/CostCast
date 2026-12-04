<#
.SYNOPSIS
  Runs CostCast on a local Windows PC for testing, without IIS: real Active Directory (LDAPS) sign-in and the full UI.

.DESCRIPTION
  Run it from the unzipped release package, signed in with a domain account. Needs: ASP.NET Core 10 runtime
  (or the .NET 10 SDK), PostgreSQL 17 (or newer) on this PC, and the domain controller reachable.

  First run (setup, then start):
    1. checks the .NET runtime and finds PostgreSQL's psql.exe;
    2. creates the "costcast" database user and database (asks once for the postgres superuser password);
    3. runs check-directory.ps1 to find the Active Directory values and test the LDAPS connection;
    4. writes yerel-ayarlar.json (database, directory, keys and logs folders) next to this script;
    5. starts CostCast on http://localhost:<Port>; the database tables are created on the first start.
  Later runs: start only (settings and data are kept). -Reset redoes steps 2-4.

  yerel-ayarlar.json is copied into app\appsettings.Production.json at every start, so a newer package can be
  unzipped over this folder without losing the settings. Stop CostCast with Ctrl+C.

.EXAMPLE
  .\yerel-test.ps1
  .\yerel-test.ps1 -Port 5090
  .\yerel-test.ps1 -Reset
#>
param(
    [int]$Port = 5080,
    # Folder of psql.exe; default: the newest C:\Program Files\PostgreSQL\<version>\bin.
    [string]$PgBin,
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [string]$PgSuperUser = 'postgres',
    # Directory server; default: the domain itself (any domain controller).
    [string]$LdapServer,
    # Set up again: new database password, directory values checked again. Data in the database is kept.
    [switch]$Reset,
    # Don't open the browser after the start.
    [switch]$NoBrowser
)

# ASCII only: Windows PowerShell 5.1 reads scripts without a BOM in the ANSI code page.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$app = Join-Path $root 'app'
$settings = Join-Path $root 'yerel-ayarlar.json'
$data = Join-Path $root 'veri'

function Step($m) { Write-Host ''; Write-Host "==> $m" -ForegroundColor Cyan }
function Fail($m) { Write-Host "[HATA] $m" -ForegroundColor Red; exit 1 }

if (-not (Test-Path (Join-Path $app 'CostCast.Api.exe'))) { Fail "app\CostCast.Api.exe yok. Betigi paketin acildigi klasorde calistirin." }
# Files copied from another computer may be marked as downloaded; Windows then refuses to run them.
Get-ChildItem $root -Recurse -File | Unblock-File

Step '.NET calisma ortami'
$runtimes = & dotnet --list-runtimes 2>$null
if (-not ($runtimes | Select-String 'Microsoft.AspNetCore.App 10\.')) {
    Fail 'ASP.NET Core 10 calisma ortami bulunamadi. .NET 10 SDK ya da ASP.NET Core 10 Runtime / Hosting Bundle kurun.'
}
Write-Host '[OK] ASP.NET Core 10 kurulu.' -ForegroundColor Green

if ($Reset -or -not (Test-Path $settings)) {
    Step 'PostgreSQL'
    if (-not $PgBin) {
        $PgBin = Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
            Sort-Object { [int]($_.Name -replace '\D', '') } -Descending |
            ForEach-Object { Join-Path $_.FullName 'bin' } | Where-Object { Test-Path (Join-Path $_ 'psql.exe') } | Select-Object -First 1
    }
    $psql = if ($PgBin) { Join-Path $PgBin 'psql.exe' } else { $null }
    if (-not $psql -or -not (Test-Path $psql)) { Fail 'psql.exe bulunamadi. -PgBin "C:\Program Files\PostgreSQL\17\bin" ile yolunu verin.' }
    Write-Host "[OK] $psql" -ForegroundColor Green

    # Letters and digits only, so it needs no escaping in SQL or in the connection string.
    $chars = [char[]]'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
    $bytes = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $dbPassword = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })

    $sql = @'
DO $$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'costcast') THEN
    CREATE ROLE costcast LOGIN PASSWORD '__PW__';
  ELSE
    ALTER ROLE costcast LOGIN PASSWORD '__PW__';
  END IF;
END $$;
SELECT 'CREATE DATABASE costcast OWNER costcast ENCODING ''UTF8'' TEMPLATE template0'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'costcast')\gexec
'@.Replace('__PW__', $dbPassword)
    $sqlFile = Join-Path $env:TEMP ("costcast-" + [guid]::NewGuid() + '.sql')
    [IO.File]::WriteAllText($sqlFile, $sql, (New-Object Text.UTF8Encoding $false))
    Write-Host "PostgreSQL '$PgSuperUser' kullanicisinin parolasi sorulacak (PostgreSQL kurulurken belirlediginiz parola)."
    try {
        $ErrorActionPreference = 'Continue'
        & $psql -h $PgHost -p $PgPort -U $PgSuperUser -d postgres -v ON_ERROR_STOP=1 -q -f $sqlFile
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = 'Stop'; Remove-Item $sqlFile -Force -ErrorAction SilentlyContinue }
    if ($code -ne 0) { Fail 'Veritabani olusturulamadi (parola yanlis ya da PostgreSQL calismiyor olabilir).' }
    Write-Host '[OK] "costcast" kullanicisi ve veritabani hazir.' -ForegroundColor Green

    Step 'Active Directory (LDAPS)'
    $dirFile = Join-Path $env:TEMP ("costcast-dir-" + [guid]::NewGuid() + '.json')
    $checkArgs = @{ OutFile = $dirFile }
    if ($LdapServer) { $checkArgs.Server = $LdapServer }
    & (Join-Path $root 'check-directory.ps1') @checkArgs
    if (-not (Test-Path $dirFile)) { Fail 'Active Directory ayarlari bulunamadi; yukaridaki hatalara bakin (YEREL-TEST.md, Sorun giderme).' }
    $directory = Get-Content $dirFile -Raw | ConvertFrom-Json
    Remove-Item $dirFile -Force

    New-Item -ItemType Directory -Force (Join-Path $data 'keys'), (Join-Path $data 'logs') | Out-Null
    $config = [ordered]@{
        _comment = 'yerel-test.ps1 tarafindan yazildi. Her baslatmada app\appsettings.Production.json dosyasina kopyalanir.'
        ConnectionStrings = [ordered]@{ CostCast = "Host=$PgHost;Port=$PgPort;Database=costcast;Username=costcast;Password=$dbPassword" }
        Database = [ordered]@{ MigrateOnStartup = $true }
        Directory = $directory
        AzureDevOps = [ordered]@{ Enabled = $false }
        DataProtection = [ordered]@{ KeysPath = (Join-Path $data 'keys') }
        Logs = [ordered]@{ Directory = (Join-Path $data 'logs'); RetainDays = 30 }
    }
    [IO.File]::WriteAllText($settings, ($config | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    Write-Host "[OK] Ayarlar yazildi: $settings" -ForegroundColor Green
}

Step "CostCast baslatiliyor: http://localhost:$Port"
Copy-Item $settings (Join-Path $app 'appsettings.Production.json') -Force
$version = if (Test-Path (Join-Path $root 'version.txt')) { (Get-Content (Join-Path $root 'version.txt') -Raw).Trim() } else { '?' }
Write-Host "Surum: $version"
Write-Host "Tarayicida acin: http://localhost:$Port   (durdurmak icin bu pencerede Ctrl+C)"
Write-Host "Gunlukler: $(Join-Path $data 'logs')"
$env:ASPNETCORE_ENVIRONMENT = 'Production'
# Same console: Ctrl+C here stops CostCast too. Production writes its log to files only, so check health from here.
$proc = Start-Process (Join-Path $app 'CostCast.Api.exe') -ArgumentList "--urls http://localhost:$Port" -WorkingDirectory $app -NoNewWindow -PassThru
$ok = $false
for ($i = 0; $i -lt 120 -and -not $proc.HasExited; $i++) {
    try { $h = Invoke-RestMethod "http://localhost:$Port/api/health" -TimeoutSec 2; if ($h.database) { $ok = $true; break } } catch { }
    Start-Sleep -Milliseconds 500
}
if (-not $ok) {
    Write-Host '[HATA] CostCast ayaga kalkmadi. Gunlugun son satirlari:' -ForegroundColor Red
    $log = Get-ChildItem (Join-Path $data 'logs') -Filter 'costcast-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
    if ($log) { Get-Content $log.FullName -Tail 25 }
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    exit 1
}
Write-Host "[OK] CostCast calisiyor, veritabani bagli: http://localhost:$Port" -ForegroundColor Green
if (-not $NoBrowser) { Start-Process "http://localhost:$Port" }
try { Wait-Process -Id $proc.Id } finally { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
