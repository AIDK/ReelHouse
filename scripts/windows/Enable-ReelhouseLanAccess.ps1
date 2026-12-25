<#
.SYNOPSIS
  Lets devices on your home network reach Reelhouse by allowing its port through Windows Firewall, on Private networks only.

.DESCRIPTION
  Run once in PowerShell as administrator. It creates one inbound rule named "Reelhouse (home network)" for TCP on the
  port you give, limited to the Private network profile, so the port stays closed on public Wi-Fi. Run it again to
  change the port. Use -WhatIf to see what it would do. Remove the rule with Disable-ReelhouseLanAccess.ps1.
  This does not make Reelhouse reachable from the internet and never touches your router.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [ValidateRange(1024, 65535)]
    [int]$Port = 7420
)

$ErrorActionPreference = 'Stop'
$ruleName = 'Reelhouse (home network)'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin = ([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin -and -not $WhatIfPreference) {
    throw 'Run this in PowerShell as administrator (right-click PowerShell, Run as administrator).'
}

if (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue) {
    if ($PSCmdlet.ShouldProcess($ruleName, 'Replace existing firewall rule')) {
        Remove-NetFirewallRule -DisplayName $ruleName
    }
}

if ($PSCmdlet.ShouldProcess("TCP $Port, Private profile", 'Create inbound firewall rule')) {
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Profile Private | Out-Null
    Write-Host "Done. Port $Port is open on Private networks. Turn on home network access in Reelhouse Settings and restart Reelhouse."
}
