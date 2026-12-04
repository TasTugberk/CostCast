<#
.SYNOPSIS
  Builds a CostCast release package (one .zip) for the IIS server.

.DESCRIPTION
  Runs on a build machine that has the .NET 10 SDK, Node.js and access to the NuGet/npm packages
  (internet or the internal feed). The server needs none of these: the package holds the published
  site, a self-contained migration tool and the deploy script.

    out/CostCast-<version>.zip
      app/                       published site (API + React app in wwwroot)
      migrate/efbundle.exe       applies database migrations (no SDK needed)
      deploy-iis.ps1             installs or updates the IIS site
      check-directory.ps1        finds the Active Directory settings and checks the connection
      yerel-test.ps1, YEREL-TEST.md  runs CostCast on a local PC without IIS, for testing
      appsettings.Production.template.json
      version.txt

.EXAMPLE
  ./scripts/build-release.ps1
  ./scripts/build-release.ps1 -SkipTests
#>
[CmdletBinding()]
param(
    # Where the package goes (relative to the repo root).
    [string]$Output = 'out',
    # Skip the .NET and frontend tests (not recommended).
    [switch]$SkipTests,
    # Also write .NET test results as .trx files here (used by the Azure DevOps pipeline to show each test).
    [string]$TestResults = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

function Invoke-Step([string]$Name, [scriptblock]$Body) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    # Tools write warnings to stderr; Windows PowerShell would turn those into errors. The exit code decides.
    $ErrorActionPreference = 'Continue'
    try { & $Body } finally { $ErrorActionPreference = 'Stop' }
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "$Name failed (exit code $LASTEXITCODE)." }
}

$sha = (git rev-parse --short HEAD).Trim()
$dirty = [bool](git status --porcelain)
$version = (Get-Date -Format 'yyyyMMdd-HHmm') + "-$sha" + ($(if ($dirty) { '-dirty' } else { '' }))
$out = Join-Path $repo $Output
$stage = Join-Path $out "CostCast-$version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

$web = Join-Path $repo 'src/CostCast.Web'
Invoke-Step 'npm ci' { Push-Location $web; try { npm ci --no-audit --no-fund } finally { Pop-Location } }
if (-not $SkipTests) {
    Invoke-Step 'Frontend tests' { Push-Location $web; try { npm test } finally { Pop-Location } }
}
Invoke-Step 'Frontend build (into the API wwwroot)' { Push-Location $web; try { npm run build } finally { Pop-Location } }

Invoke-Step 'dotnet tool restore' { dotnet tool restore }
if (-not $SkipTests) {
    Invoke-Step '.NET tests' {
        if ($TestResults) { dotnet test CostCast.sln --configuration Release --nologo --logger trx --results-directory $TestResults }
        else { dotnet test CostCast.sln --configuration Release --nologo }
    }
}
Invoke-Step 'Publish the site' {
    dotnet publish src/CostCast.Api/CostCast.Api.csproj --configuration Release --output (Join-Path $stage 'app') --nologo
}
Invoke-Step 'Migration tool (efbundle.exe)' {
    dotnet ef migrations bundle --project src/CostCast.Infrastructure --startup-project src/CostCast.Api `
        --configuration Release --self-contained --target-runtime win-x64 `
        --output (Join-Path $stage 'migrate/efbundle.exe') --force
}

# The server keeps its own settings; never ship development settings.
Get-ChildItem (Join-Path $stage 'app') -Filter 'appsettings.Development*.json' | Remove-Item -Force
Copy-Item (Join-Path $PSScriptRoot 'deploy/deploy-iis.ps1') $stage
Copy-Item (Join-Path $PSScriptRoot 'deploy/check-directory.ps1') $stage
Copy-Item (Join-Path $PSScriptRoot 'deploy/yerel-test.ps1') $stage
Copy-Item (Join-Path $repo 'docs/yerel-test.md') (Join-Path $stage 'YEREL-TEST.md')
Copy-Item (Join-Path $PSScriptRoot 'deploy/appsettings.Production.template.json') $stage
Set-Content -Path (Join-Path $stage 'version.txt') -Value $version -Encoding utf8

$zip = "$stage.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Invoke-Step 'Zip' { Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip }
Remove-Item $stage -Recurse -Force

Write-Host ''
Write-Host "Package: $zip" -ForegroundColor Green
Write-Host 'Copy it to the server, unzip it and run deploy-iis.ps1 as administrator (see docs/deployment.md).'
