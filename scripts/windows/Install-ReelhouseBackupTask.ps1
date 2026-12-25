<#
.SYNOPSIS
  Makes Windows back up the Reelhouse database and pictures every night.

.DESCRIPTION
  Creates a scheduled task for your own account that runs "Reelhouse.Web.dll backup <folder>" daily. Backups are
  zip files named reelhouse-backup-<date>-<time>.zip; the newest ones are kept (default 10). They contain the
  database and pictures only, never your media. Choose a folder on another drive if you can.

.PARAMETER PublishFolder
  Folder that holds the published Reelhouse.Web.dll.

.PARAMETER BackupFolder
  Where the zip files go. Default: the "backups" folder inside the Reelhouse data folder.

.PARAMETER Time
  Time of day, 24 hour clock. Default 03:30.

.PARAMETER Keep
  How many backups to keep. Default 10.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true)]
    [string] $PublishFolder,

    [string] $BackupFolder,

    [ValidatePattern('^([01][0-9]|2[0-3]):[0-5][0-9]$')]
    [string] $Time = '03:30',

    [ValidateRange(1, 365)]
    [int] $Keep = 10,

    [ValidatePattern('^[A-Za-z0-9 _.-]{1,64}$')]
    [string] $TaskName = 'Reelhouse backup'
)

$ErrorActionPreference = 'Stop'

$folder = (Resolve-Path -LiteralPath $PublishFolder).Path
$dll = Join-Path $folder 'Reelhouse.Web.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Reelhouse.Web.dll was not found in '$folder'. Publish first: dotnet publish src\Reelhouse.Web -c Release -o <folder>"
}

$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
$user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name

function Quote([string] $text) { "'" + $text.Replace("'", "''") + "'" }
$target = if ($BackupFolder) { Quote $BackupFolder } else { '' }
$command = "Set-Location -LiteralPath $(Quote $folder); & $(Quote $dotnet) $(Quote $dll) backup $target --keep $Keep"

$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument ("-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -Command " + '"' + $command.Replace('"', '\"') + '"')
$trigger = New-ScheduledTaskTrigger -Daily -At $Time
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -Hidden `
    -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2)
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited

if ($PSCmdlet.ShouldProcess($TaskName, "Create the daily backup task at $Time")) {
    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal `
        -Description 'Backs up the Reelhouse database and pictures.' -Force | Out-Null
    Write-Host "Done. A backup runs every day at $Time (or when the PC is next on)."
    Write-Host "Remove it with:  Unregister-ScheduledTask -TaskName '$TaskName' -Confirm:`$false"
}
