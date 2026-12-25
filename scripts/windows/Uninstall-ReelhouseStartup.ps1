<#
.SYNOPSIS
  Removes the scheduled task made by Install-ReelhouseStartup.ps1. Your data and media are not touched.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [ValidatePattern('^[A-Za-z0-9 _.-]{1,64}$')]
    [string] $TaskName = 'Reelhouse'
)

$ErrorActionPreference = 'Stop'

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if (-not $task) {
    Write-Host "No scheduled task named '$TaskName' was found."
    return
}

if ($PSCmdlet.ShouldProcess($TaskName, 'Stop and remove the scheduled task')) {
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Removed '$TaskName'. If Reelhouse is still running, close it from Task Manager."
}
