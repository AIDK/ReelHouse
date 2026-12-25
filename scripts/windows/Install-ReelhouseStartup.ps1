<#
.SYNOPSIS
  Makes Reelhouse start by itself when you sign in to Windows.

.DESCRIPTION
  Creates a scheduled task for your own account (no administrator rights needed) that runs the published
  Reelhouse.Web.dll with the .NET runtime, hidden, and restarts it if it stops. Nothing is opened to the
  network by this script: Reelhouse listens where its settings say (127.0.0.1 unless you changed BindAddress).

  Publish first (from the repository root):
    dotnet publish src\Reelhouse.Web -c Release -o C:\Reelhouse\app

.PARAMETER PublishFolder
  Folder that holds the published Reelhouse.Web.dll.

.PARAMETER TaskName
  Name of the scheduled task. Default: Reelhouse.

.PARAMETER DelaySeconds
  Wait this long after sign-in before starting, so drives and the network are ready. Default: 20.

.EXAMPLE
  .\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app -WhatIf
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true)]
    [string] $PublishFolder,

    [ValidatePattern('^[A-Za-z0-9 _.-]{1,64}$')]
    [string] $TaskName = 'Reelhouse',

    [ValidateRange(0, 600)]
    [int] $DelaySeconds = 20
)

$ErrorActionPreference = 'Stop'

$folder = (Resolve-Path -LiteralPath $PublishFolder).Path
$dll = Join-Path $folder 'Reelhouse.Web.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Reelhouse.Web.dll was not found in '$folder'. Publish first: dotnet publish src\Reelhouse.Web -c Release -o <folder>"
}

$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
$user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name

# The command runs in the publish folder so the app finds its settings and web assets. Paths are single-quoted
# for PowerShell, with any single quote doubled.
function Quote([string] $text) { "'" + $text.Replace("'", "''") + "'" }
$command = "Set-Location -LiteralPath $(Quote $folder); & $(Quote $dotnet) $(Quote $dll)"

$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument ("-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -Command " + '"' + $command.Replace('"', '\"') + '"')
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$trigger.Delay = 'PT' + $DelaySeconds + 'S'
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -StartWhenAvailable -Hidden -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited

if ($PSCmdlet.ShouldProcess($TaskName, "Create the scheduled task that starts Reelhouse from '$folder' when $user signs in")) {
    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal `
        -Description 'Starts the Reelhouse media server at sign-in.' -Force | Out-Null
    Write-Host "Done. Reelhouse will start $DelaySeconds seconds after you sign in."
    Write-Host "Start it now with:  Start-ScheduledTask -TaskName '$TaskName'"
    Write-Host "Remove it with:     .\Uninstall-ReelhouseStartup.ps1 -TaskName '$TaskName'"
}
