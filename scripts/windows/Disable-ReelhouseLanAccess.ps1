<#
.SYNOPSIS
  Removes the Windows Firewall rule that Enable-ReelhouseLanAccess.ps1 created.
.DESCRIPTION
  Run in PowerShell as administrator. Use -WhatIf to see what it would do.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param()

$ErrorActionPreference = 'Stop'
$ruleName = 'Reelhouse (home network)'

if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
    Write-Host 'No Reelhouse firewall rule found. Nothing to do.'
    return
}

if ($PSCmdlet.ShouldProcess($ruleName, 'Remove firewall rule')) {
    Remove-NetFirewallRule -DisplayName $ruleName
    Write-Host 'The Reelhouse firewall rule was removed.'
}
