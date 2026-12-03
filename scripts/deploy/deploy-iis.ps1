<#
.SYNOPSIS
  Installs or updates CostCast on IIS. Run as administrator on the server, from the unzipped release package.

.DESCRIPTION
  First run: creates the folders and the server settings file (appsettings.Production.json), then stops so you
  can fill it in. Second and later runs:
    1. checks the server prerequisites (IIS, Windows Authentication, ASP.NET Core 10 Hosting Bundle)
    2. creates or updates the app pool and the site (Anonymous + Windows Authentication, always running)
    3. takes the site offline, backs up the current version, applies database migrations, copies the new version
    4. brings the site back and checks /api/health

  Folders (under -Root, default C:\CostCast):
    app\       the site; appsettings.Production.json in here is never overwritten
    keys\      sign-in cookie keys (kept across deploys so nobody is signed out)
    logs\      daily log files (costcast-YYYYMMDD.log, last 30 days)
    backups\   previous versions (the newest -KeepBackups are kept)

  -Rollback puts the newest backup back. Database migrations are not undone, so roll back only to a version
  whose migrations are the same, or restore the database backup as well.

.EXAMPLE
  .\deploy-iis.ps1
  .\deploy-iis.ps1 -Port 8080
  .\deploy-iis.ps1 -HostName costcast.kurum.local
  .\deploy-iis.ps1 -HostName costcast.kurum.local -CertificateThumbprint 3F2A...   (HTTPS)
  .\deploy-iis.ps1 -Rollback
#>
[CmdletBinding()]
param(
    # Unzipped release package (defaults to this script's folder) or the .zip itself.
    [string]$Package = '',
    [string]$Root = 'C:\CostCast',
    [string]$SiteName = 'CostCast',
    [string]$AppPool = 'CostCast',
    # Used only when the site is created; later binding changes (e.g. HTTPS) are made in IIS Manager and kept.
    [int]$Port = 80,
    [string]$HostName = '',
    # Certificate (thumbprint, from Cert:\LocalMachine\My) for HTTPS. Without one the site runs over HTTP.
    [string]$CertificateThumbprint = '',
    [int]$HttpsPort = 443,
    # Remove the HTTPS binding and go back to HTTP only.
    [switch]$DisableHttps,
    [int]$KeepBackups = 5,
    [switch]$SkipMigrations,
    [switch]$SkipHealthCheck,
    [switch]$Rollback
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults, so the default is set here.
if (-not $Package) { $Package = $PSScriptRoot }
$settingsName = 'appsettings.Production.json'
$app = Join-Path $Root 'app'
$keys = Join-Path $Root 'keys'
$logs = Join-Path $Root 'logs'
$backups = Join-Path $Root 'backups'
$settings = Join-Path $app $settingsName
$offline = Join-Path $app 'app_offline.htm'

function Write-Step([string]$Text) { Write-Host "==> $Text" -ForegroundColor Cyan }
function Stop-Deploy([string]$Text) { Write-Host $Text -ForegroundColor Red; exit 1 }

# Robocopy exit codes 0-7 mean success (files copied, extra files removed, ...); 8 and above mean failure.
function Sync-Folder([string]$From, [string]$To) {
    robocopy $From $To /MIR /XF $settingsName 'app_offline.htm' /XD logs /R:10 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying $From to $To failed (robocopy exit code $LASTEXITCODE)." }
    $global:LASTEXITCODE = 0
}

function Set-Offline {
    if (-not (Test-Path $app)) { return }
    $html = '<!doctype html><html lang="tr"><head><meta charset="utf-8"><title>CostCast</title></head>' +
            '<body style="font-family:sans-serif;padding:40px"><h1>CostCast g&uuml;ncelleniyor</h1>' +
            '<p>Birka&ccedil; dakika i&ccedil;inde yeniden a&ccedil;&#305;lacak. L&uuml;tfen sayfay&#305; biraz sonra yenileyin.</p></body></html>'
    [IO.File]::WriteAllText($offline, $html, (New-Object Text.UTF8Encoding $false))
    Start-Sleep -Seconds 3   # the ASP.NET Core module stops the app when app_offline.htm appears
}

function Set-Online { if (Test-Path $offline) { Remove-Item $offline -Force } }

# Secrets (database password, keys, backups that contain the settings) must not be readable by every local user,
# which is the default for folders under C:\. Inherited rights are removed; only Administrators, SYSTEM, the person
# running this script and (when given) the CostCast app pool get access. SIDs are used because group names are
# localised (Administrators is "Yoneticiler" on Turkish Windows).
function Protect-Path([string]$Path, [string]$PoolRights = '', [switch]$Folder) {
    $inherit = if ($Folder) { '(OI)(CI)' } else { '' }
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $grants = @("*S-1-5-32-544:${inherit}F", "*S-1-5-18:${inherit}F", "${me}:${inherit}F")
    if ($PoolRights) { $grants += "IIS AppPool\${AppPool}:${inherit}$PoolRights" }
    $icaclsArgs = @($Path, '/inheritance:r') + ($grants | ForEach-Object { '/grant:r'; $_ }) + @('/Q')
    icacls @icaclsArgs | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not set permissions on $Path (icacls exit code $LASTEXITCODE)." }
}

function Test-Health {
    if ($SkipHealthCheck) { return }
    $binding = (Get-Website -Name $SiteName).bindings.Collection | Where-Object protocol -eq 'http' | Select-Object -First 1
    if (-not $binding) { Write-Warning 'The site has no http binding; check https://<server>/api/health yourself.'; return }
    $parts = $binding.bindingInformation -split ':'
    $url = "http://localhost:$($parts[1])/api/health"
    $headers = @{}
    if ($parts[2]) { $headers['Host'] = $parts[2] }
    Write-Step "Health check: $url"
    for ($i = 1; $i -le 10; $i++) {
        try {
            $r = Invoke-WebRequest -Uri $url -Headers $headers -UseBasicParsing -TimeoutSec 30
            $h = $r.Content | ConvertFrom-Json
            if ($h.database) { Write-Host "Site is up and the database answers." -ForegroundColor Green; return }
            Stop-Deploy "The site is up but cannot reach the database. Check ConnectionStrings in $settings."
        } catch {
            if ($i -eq 10) { Stop-Deploy "The site did not answer: $($_.Exception.Message)`nSee Windows Event Viewer > Application (source: IIS AspNetCore Module V2). To go back: .\deploy-iis.ps1 -Rollback" }
            Start-Sleep -Seconds 3
        }
    }
}

# ---- Administrator and prerequisites -------------------------------------------------------------------------

$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Stop-Deploy 'Run this script as administrator.' }

Write-Step 'Checking prerequisites'
$missing = @()
if (-not (Get-Service W3SVC -ErrorAction SilentlyContinue)) { $missing += 'IIS (Web Server role)' }
else {
    Import-Module WebAdministration
    if (-not (Get-WebGlobalModule -Name WindowsAuthenticationModule -ErrorAction SilentlyContinue)) { $missing += 'IIS Windows Authentication (Web-Windows-Auth)' }
    if (-not (Test-Path "$env:windir\System32\inetsrv\aspnetcorev2.dll")) { $missing += 'ASP.NET Core Module (install the ASP.NET Core 10 Hosting Bundle)' }
}
if (-not (Test-Path "$env:ProgramFiles\dotnet\shared\Microsoft.AspNetCore.App\10.*")) { $missing += 'ASP.NET Core 10 runtime (install the ASP.NET Core 10 Hosting Bundle)' }
if ($missing) { Stop-Deploy ("Missing on this server:`n  - " + ($missing -join "`n  - ") + "`nSee docs/deployment.md.") }
if (-not (Get-WebGlobalModule -Name ApplicationInitializationModule -ErrorAction SilentlyContinue)) {
    Write-Warning 'IIS Application Initialization is not installed. The site starts on its first request instead of with IIS (meeting notes reach Azure DevOps only while the site runs).'
}

# ---- Rollback -------------------------------------------------------------------------------------------------

if ($Rollback) {
    $last = Get-ChildItem $backups -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $last) { Stop-Deploy "No backup in $backups." }
    Write-Step "Rolling back to $($last.Name) (database migrations are not undone)"
    Set-Offline
    try { Sync-Folder $last.FullName $app } finally { Set-Online }
    Test-Health
    exit 0
}

# ---- Package --------------------------------------------------------------------------------------------------

if ($Package -like '*.zip') {
    $unzipped = Join-Path $env:TEMP ('costcast-' + [IO.Path]::GetFileNameWithoutExtension($Package))
    if (Test-Path $unzipped) { Remove-Item $unzipped -Recurse -Force }
    Expand-Archive -Path $Package -DestinationPath $unzipped
    $Package = $unzipped
}
foreach ($p in 'app\CostCast.Api.dll', 'migrate\efbundle.exe', 'appsettings.Production.template.json') {
    if (-not (Test-Path (Join-Path $Package $p))) { Stop-Deploy "Not a CostCast release package: $p is missing in $Package." }
}
$version = Get-Content (Join-Path $Package 'version.txt') -ErrorAction SilentlyContinue
Write-Host "Package version: $version"

# ---- Folders and the server settings file ---------------------------------------------------------------------

foreach ($d in $app, $keys, $logs, $backups) { New-Item -ItemType Directory -Force $d | Out-Null }

if (-not (Test-Path $settings)) {
    $json = Get-Content (Join-Path $Package 'appsettings.Production.template.json') -Raw -Encoding UTF8
    $json = $json.Replace('__KEYS_PATH__', $keys.Replace('\', '\\')).Replace('__LOGS_PATH__', $logs.Replace('\', '\\'))
    [IO.File]::WriteAllText($settings, $json, (New-Object Text.UTF8Encoding $false))
    Protect-Path $settings
    Protect-Path $backups -Folder
    Write-Host ''
    Write-Host "Created $settings" -ForegroundColor Yellow
    Write-Host 'Fill in the database connection and the directory (LDAP) settings in that file, then run this script again.' -ForegroundColor Yellow
    Write-Host 'Only administrators can read it: open it with an editor started as administrator.' -ForegroundColor Yellow
    exit 0
}

$raw = Get-Content $settings -Raw -Encoding UTF8
if ($raw -match 'CHANGE_ME') { Stop-Deploy "$settings still has CHANGE_ME values. Fill them in and run this script again." }
try { $cfg = $raw | ConvertFrom-Json } catch { Stop-Deploy "$settings is not valid JSON: $($_.Exception.Message)" }
$connection = $cfg.ConnectionStrings.CostCast
if (-not $connection) { Stop-Deploy "ConnectionStrings.CostCast is empty in $settings." }

# ---- App pool and site ----------------------------------------------------------------------------------------

Write-Step "App pool '$AppPool'"
$poolPath = "IIS:\AppPools\$AppPool"
if (-not (Test-Path $poolPath)) { New-WebAppPool -Name $AppPool | Out-Null }
Set-ItemProperty $poolPath -Name managedRuntimeVersion -Value ''          # No Managed Code: ASP.NET Core runs its own runtime
Set-ItemProperty $poolPath -Name managedPipelineMode -Value 'Integrated'
Set-ItemProperty $poolPath -Name startMode -Value 'AlwaysRunning'         # the meeting-note publisher runs in the background
Set-ItemProperty $poolPath -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Set-ItemProperty $poolPath -Name processModel.loadUserProfile -Value $true  # needed to protect the cookie keys with DPAPI

Write-Step "Site '$SiteName'"
if (-not (Get-Website -Name $SiteName)) {
    foreach ($s in Get-Website) {
        foreach ($b in $s.bindings.Collection) {
            if ($b.protocol -eq 'http' -and $b.bindingInformation -eq "*:${Port}:$HostName") {
                Stop-Deploy "Site '$($s.name)' already uses port $Port$(if ($HostName) { " for $HostName" }). Use -Port or -HostName."
            }
        }
    }
    New-Website -Name $SiteName -PhysicalPath $app -ApplicationPool $AppPool -Port $Port -HostHeader $HostName | Out-Null
} else {
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name physicalPath -Value $app
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationPool -Value $AppPool
}
Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationDefaults.preloadEnabled -Value $true
# ---- HTTPS (optional) -------------------------------------------------------------------------------------------
# With a certificate: an HTTPS binding is added and CostCast switches to HTTPS-only (HTTP redirects to HTTPS, the
# sign-in cookie never travels over HTTP). The mode is kept on later runs; -DisableHttps goes back to HTTP only.
$appcmd = "$env:windir\System32\inetsrv\appcmd.exe"
function Set-PoolVariable([string]$Name, [string]$Value) {
    & $appcmd set config -section:system.applicationHost/applicationPools "/-[name='$AppPool'].environmentVariables.[name='$Name']" /commit:apphost 2>$null | Out-Null
    if ($Value) {
        & $appcmd set config -section:system.applicationHost/applicationPools "/+[name='$AppPool'].environmentVariables.[name='$Name',value='$Value']" /commit:apphost | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Could not set $Name on the app pool (appcmd exit code $LASTEXITCODE)." }
    }
    $global:LASTEXITCODE = 0
}
if ($CertificateThumbprint) {
    $thumb = $CertificateThumbprint -replace '\s', ''
    if (-not (Test-Path "Cert:\LocalMachine\My\$thumb")) { Stop-Deploy "Certificate $thumb is not in the computer's Personal store (Cert:\LocalMachine\My)." }
    Write-Step "HTTPS on port $HttpsPort"
    $https = Get-WebBinding -Name $SiteName -Protocol https
    if (-not $https) {
        New-WebBinding -Name $SiteName -Protocol https -Port $HttpsPort -HostHeader $HostName -SslFlags $(if ($HostName) { 1 } else { 0 }) | Out-Null
        $https = Get-WebBinding -Name $SiteName -Protocol https
    }
    # A binding that already has a certificate (re-run, or a renewed certificate) must release it first.
    $current = "$($https.certificateHash)"
    if ($current -ne $thumb) {
        if ($current) { $https.RemoveSslCertificate() }
        $https.AddSslCertificate($thumb, 'My')
    }
    Set-PoolVariable 'Security__HttpsOnly' 'true'
    Set-PoolVariable 'Security__HttpsPort' "$HttpsPort"
} elseif ($DisableHttps) {
    Write-Step 'Back to HTTP only'
    Write-Warning 'Browsers that opened the site over HTTPS remember it (HSTS, 30 days) and refuse plain HTTP until then. Prefer keeping HTTPS; a renewed certificate only needs -CertificateThumbprint again.'
    Get-WebBinding -Name $SiteName -Protocol https | Remove-WebBinding
    Set-PoolVariable 'Security__HttpsOnly' ''
    Set-PoolVariable 'Security__HttpsPort' ''
} elseif (-not (Get-WebBinding -Name $SiteName -Protocol https)) {
    Write-Warning 'The site runs over HTTP: passwords typed on the login page cross the network unencrypted. With a certificate from IT: .\deploy-iis.ps1 -CertificateThumbprint <thumbprint>'
}

# Both are needed: pages and the API are anonymous at the IIS level (the app checks its own sign-in cookie),
# and /api/auth/windows asks the browser for the Windows sign-in.
$apphost = 'MACHINE/WEBROOT/APPHOST'
Set-WebConfigurationProperty -PSPath $apphost -Location $SiteName -Filter 'system.webServer/security/authentication/anonymousAuthentication' -Name enabled -Value $true
Set-WebConfigurationProperty -PSPath $apphost -Location $SiteName -Filter 'system.webServer/security/authentication/windowsAuthentication' -Name enabled -Value $true

$identity = "IIS AppPool\$AppPool"
icacls $app /grant "${identity}:(OI)(CI)RX" /Q | Out-Null
Protect-Path $settings -PoolRights 'R'
Protect-Path $keys -PoolRights 'M' -Folder
Protect-Path $logs -PoolRights 'M' -Folder
Protect-Path $backups -Folder

# ---- Deploy ---------------------------------------------------------------------------------------------------

$hasCurrent = Test-Path (Join-Path $app 'CostCast.Api.dll')
$backup = $null
$copyFailed = $false
Set-Offline
try {
    if ($hasCurrent) {
        $backup = Join-Path $backups (Get-Date -Format 'yyyyMMdd-HHmmss')
        Write-Step "Backing up the current version to $backup"
        robocopy $app $backup /MIR /XF 'app_offline.htm' /XD logs /R:10 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Backup failed (robocopy exit code $LASTEXITCODE)." }
    }

    if (-not $SkipMigrations) {
        Write-Step 'Applying database migrations'
        # The connection (with its password) goes to the tool as an environment variable of this process only,
        # not on its command line, where other users of the server could read it in the process list.
        $env:ConnectionStrings__CostCast = $connection
        try { & (Join-Path $Package 'migrate\efbundle.exe') } finally { Remove-Item Env:ConnectionStrings__CostCast -ErrorAction SilentlyContinue }
        if ($LASTEXITCODE -ne 0) { throw "Database migrations failed (exit code $LASTEXITCODE). The previous version is still in place." }
    }

    Write-Step "Copying the new version to $app"
    try { Sync-Folder (Join-Path $Package 'app') $app }
    catch {
        # A half-copied site must not go online: put the backup back and stay offline for the operator to decide.
        $copyFailed = $true
        if ($backup) {
            Write-Warning "Copy failed: $($_.Exception.Message) Restoring $backup ..."
            try { Sync-Folder $backup $app } catch { Write-Warning "Restoring the backup failed too: $($_.Exception.Message)" }
        }
        throw
    }
} finally {
    if ($copyFailed) {
        Write-Host ''
        Write-Host 'The site stays OFFLINE (app_offline.htm): the copy failed and the previous version was put back.' -ForegroundColor Red
        Write-Host 'Database migrations of the new version are already applied. Fix the cause (locked file, disk space) and run' -ForegroundColor Red
        Write-Host 'this script again, or bring the previous version online with: .\deploy-iis.ps1 -Rollback' -ForegroundColor Red
    } else {
        Set-Online
    }
}

if ((Get-WebAppPoolState -Name $AppPool).Value -ne 'Started') { Start-WebAppPool -Name $AppPool }
if ((Get-WebsiteState -Name $SiteName).Value -ne 'Started') { Start-Website -Name $SiteName }

Get-ChildItem $backups -Directory | Sort-Object Name -Descending | Select-Object -Skip $KeepBackups | Remove-Item -Recurse -Force

Test-Health
Write-Host "CostCast $version is deployed." -ForegroundColor Green
