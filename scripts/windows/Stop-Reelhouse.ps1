<#
.SYNOPSIS
  Stops Reelhouse (the published copy), so you can update it or turn it off.

.DESCRIPTION
  Stops the sign-in task if it is running, then any Reelhouse process that runs from the publish folder
  (started by the task, by Start-Reelhouse.ps1, by dotnet, or by double-clicking Reelhouse.Web.exe). Only
  processes that belong to that folder are stopped, nothing else. Your data and media are not touched.
  The sign-in task is not removed: Reelhouse starts again at the next sign-in unless you run
  Uninstall-ReelhouseStartup.ps1.

.PARAMETER PublishFolder
  The folder Reelhouse was published to. Default: C:\Reelhouse\app.

.PARAMETER TaskName
  Name of the sign-in scheduled task. Default: Reelhouse.

.EXAMPLE
  .\Stop-Reelhouse.ps1
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string] $PublishFolder = 'C:\Reelhouse\app',

    [ValidatePattern('^[A-Za-z0-9 _.-]{1,64}$')]
    [string] $TaskName = 'Reelhouse'
)

$ErrorActionPreference = 'Stop'

# Load the CIM module once with -WhatIf switched off, so a -WhatIf run does not print a line for every alias the module defines.
& { $WhatIfPreference = $false; $null = Get-CimInstance -ClassName Win32_OperatingSystem }

if (-not [System.IO.Path]::IsPathRooted($PublishFolder)) {
    throw 'PublishFolder must be a full path such as C:\Reelhouse\app.'
}
$folder = [System.IO.Path]::GetFullPath($PublishFolder).TrimEnd('\')
$dll = Join-Path $folder 'Reelhouse.Web.dll'

function Get-ReelhouseProcess {
    $found = @()
    # dotnet Reelhouse.Web.dll started by the task, a script or a terminal.
    $found += @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" |
        Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($dll, [System.StringComparison]::OrdinalIgnoreCase) -ge 0 })
    # Reelhouse.Web.exe from this folder (double-click).
    $found += @(Get-CimInstance Win32_Process -Filter "Name = 'Reelhouse.Web.exe'" |
        Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($folder + '\', [System.StringComparison]::OrdinalIgnoreCase) })
    $found
}

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if ($task -and $task.State -eq 'Running') {
    if ($PSCmdlet.ShouldProcess("scheduled task '$TaskName'", 'Stop')) {
        Stop-ScheduledTask -TaskName $TaskName
    }
}

$processes = @(Get-ReelhouseProcess)
if ($processes.Count -eq 0) {
    Write-Host "Reelhouse is not running from $folder."
    return
}

foreach ($process in $processes) {
    if ($PSCmdlet.ShouldProcess("$($process.Name) (process $($process.ProcessId))", 'Stop')) {
        Stop-Process -Id $process.ProcessId -ErrorAction SilentlyContinue
    }
}

if (-not $WhatIfPreference) {
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and @(Get-ReelhouseProcess).Count -gt 0) { Start-Sleep -Milliseconds 300 }
    if (@(Get-ReelhouseProcess).Count -gt 0) {
        throw 'Reelhouse did not stop within 15 seconds. Close it from Task Manager (look for Reelhouse.Web or dotnet).'
    }
    Write-Host 'Reelhouse stopped.'
}
