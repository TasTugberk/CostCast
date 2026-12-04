<#
.SYNOPSIS
  Finds the Active Directory values CostCast needs and checks that CostCast can reach the directory.

.DESCRIPTION
  Run it on the machine that will run CostCast, signed in with a domain account (no administrator rights needed).
  It reads the domain of the current Windows session, finds a domain controller, checks the LDAP ports and
  connects the same way CostCast does by default: port 389, signed and encrypted with Kerberos, as the current
  user. It looks up the current user's display name and e-mail and prints a "Directory" block for
  appsettings.Production.json. Nothing is changed; no password is asked for.

  -TestLdaps also tries LDAPS (636). On a computer whose certificate store holds a smart card certificate
  (e-imza), Windows then asks for the smart card: press Cancel; the check goes on.

.EXAMPLE
  .\check-directory.ps1
  .\check-directory.ps1 -Server dc01.kurum.local
  .\check-directory.ps1 -TestLdaps
#>
param(
    # Directory server to use; default: the DNS domain itself (any domain controller).
    [string]$Server,
    # Also write the found "Directory" settings as JSON to this file (used by yerel-test.ps1).
    [string]$OutFile,
    # Also try LDAPS (636) and use it in the printed settings when it works.
    [switch]$TestLdaps
)

# ASCII only: Windows PowerShell 5.1 reads scripts without a BOM in the ANSI code page.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.DirectoryServices.Protocols
# LDAPS only: CostCast never sends a client certificate (Windows may still ask for a smart card, see -TestLdaps).
Add-Type -ReferencedAssemblies System.DirectoryServices.Protocols -TypeDefinition @'
public static class CostCastNoClientCert {
    public static void Apply(System.DirectoryServices.Protocols.LdapConnection c) {
        c.SessionOptions.QueryClientCertificate = (conn, cas) => null;
    }
}
'@

function Write-Ok($m) { Write-Host "[OK]   $m" -ForegroundColor Green }
function Write-Bad($m) { Write-Host "[FAIL] $m" -ForegroundColor Red }

$domain = $env:USERDOMAIN
$dns = $env:USERDNSDOMAIN
if (-not $dns) { Write-Bad 'This Windows session is not a domain account (USERDNSDOMAIN is empty). Sign in with a domain user.'; exit 1 }
$dns = $dns.ToLowerInvariant()
if (-not $Server) { $Server = $dns }
Write-Ok "Domain: $domain ($dns), user: $env:USERNAME"

try { $baseDn = ([ADSI]'LDAP://RootDSE').defaultNamingContext.ToString(); Write-Ok "Base DN: $baseDn" }
catch { $baseDn = ($dns.Split('.') | ForEach-Object { "DC=$_" }) -join ','; Write-Host "[INFO] RootDSE not readable, Base DN guessed: $baseDn" }

try { $dc = (nltest "/dsgetdc:$dns" 2>$null | Select-String 'DC:').ToString().Split('\')[-1].Trim(); Write-Ok "Domain controller found: $dc" }
catch { Write-Host '[INFO] nltest could not name a domain controller.' }

$ports = @{}
foreach ($p in 636, 389) {
    $t = New-Object Net.Sockets.TcpClient
    try { $t.Connect($Server, $p); $ports[$p] = $true; Write-Ok "$Server port $p reachable" }
    catch { $ports[$p] = $false; Write-Bad "$Server port $p not reachable" }
    finally { $t.Close() }
}

function Test-Ldap([int]$port, [bool]$ssl) {
    $c = New-Object System.DirectoryServices.Protocols.LdapConnection (New-Object System.DirectoryServices.Protocols.LdapDirectoryIdentifier($Server, $port))
    $c.AuthType = [System.DirectoryServices.Protocols.AuthType]::Negotiate
    $c.SessionOptions.ProtocolVersion = 3
    if ($ssl) { $c.SessionOptions.SecureSocketLayer = $true; [CostCastNoClientCert]::Apply($c) }
    else { $c.SessionOptions.Signing = $true; $c.SessionOptions.Sealing = $true } # Kerberos-encrypted, as CostCast
    $c.Timeout = [TimeSpan]::FromSeconds(10)
    try {
        $c.Bind()
        $req = New-Object System.DirectoryServices.Protocols.SearchRequest($baseDn, "(&(objectClass=user)(sAMAccountName=$env:USERNAME))",
            [System.DirectoryServices.Protocols.SearchScope]::Subtree, [string[]]@('displayName', 'mail'))
        $e = $c.SendRequest($req).Entries
        if ($e.Count -eq 0) { Write-Bad "Connected on $port, but $env:USERNAME was not found under $baseDn"; return $false }
        $name = if ($e[0].Attributes['displayName']) { $e[0].Attributes['displayName'][0] } else { '(no displayName)' }
        $mail = if ($e[0].Attributes['mail']) { $e[0].Attributes['mail'][0] } else { '(no mail)' }
        Write-Ok "Signed in to the directory on port $port and found: $name, $mail"
        return $true
    }
    catch { Write-Bad ("Port ${port}: " + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message })); return $false }
    finally { $c.Dispose() }
}

$useSsl = $false; $port = 389
$sealed = $ports[389] -and (Test-Ldap 389 $false)
if ($sealed) { Write-Ok 'Port 389 is signed and encrypted (Kerberos): the password never travels, no certificate needed.' }
if ($TestLdaps) {
    if ($ports[636]) {
        Write-Host '[INFO] Trying LDAPS (636). If Windows asks for a smart card, press Cancel (Iptal).'
        if (Test-Ldap 636 $true) { $useSsl = $true; $port = 636 }
        else { Write-Host '[INFO] LDAPS does not work: the domain controller has no certificate, this machine does not trust it, or the smart card prompt was cancelled.' }
    } else { Write-Host '[INFO] Port 636 is closed: LDAPS is not available.' }
}
if (-not $sealed -and -not $useSsl) {
    Write-Bad 'CostCast cannot reach the directory from this machine with these values.'
    if (-not $TestLdaps -and $ports[636]) { Write-Host '       Port 636 is open: try .\check-directory.ps1 -TestLdaps' }
    exit 1
}
if ($OutFile) {
    $json = [ordered]@{ Mode = 'Ldap'; Domain = $domain; DnsDomain = $dns; Server = $Server; Port = $port; UseSsl = $useSsl
        BaseDn = $baseDn; BootstrapAdmins = @("$domain\$env:USERNAME") } | ConvertTo-Json
    [IO.File]::WriteAllText($OutFile, $json, (New-Object Text.UTF8Encoding $false))
}

$admin = "$domain\$env:USERNAME".Replace('\', '\\')
Write-Host ''
Write-Host 'Put this "Directory" block into appsettings.Production.json (replace the existing one):' -ForegroundColor Cyan
Write-Host @"
  "Directory": {
    "Mode": "Ldap",
    "Domain": "$domain",
    "DnsDomain": "$dns",
    "Server": "$Server",
    "Port": $port,
    "UseSsl": $($useSsl.ToString().ToLowerInvariant()),
    "BaseDn": "$baseDn",
    "BootstrapAdmins": [ "$admin" ]
  },
"@
Write-Host "BootstrapAdmins: $domain\$env:USERNAME becomes CostCast admin on first sign-in; add others in Kullanicilar." -ForegroundColor Cyan
