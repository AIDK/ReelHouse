<#
.SYNOPSIS
  Builds Reelhouse and publishes it to a folder you run it from (default C:\Reelhouse\app).

.DESCRIPTION
  Runs "dotnet publish" for the web project in Release mode and puts the result in the publish folder. Your data
  (database, pictures, logs, settings) lives in %LOCALAPPDATA%\Reelhouse and is never touched. Run it from anywhere;
  it finds the repository from its own location.

  If Reelhouse is running from the publish folder its files are locked, so the script stops with a message. Add
  -StopRunning to stop that Reelhouse first, and -Restart to start it again afterwards (through the scheduled task
  made by Install-ReelhouseStartup.ps1 if there is one, otherwise hidden with dotnet). Stale files from an earlier
  publish are removed first, but only when the folder already holds a Reelhouse publish or is empty.

.PARAMETER PublishFolder
  Where to publish. Default: C:\Reelhouse\app.

.PARAMETER StopRunning
  Stop a Reelhouse that runs from the publish folder before publishing.

.PARAMETER Restart
  Start Reelhouse again after publishing. Implies -StopRunning.

.PARAMETER TaskName
  Name of the startup scheduled task to use for -Restart. Default: Reelhouse.

.EXAMPLE
  .\Publish-Reelhouse.ps1 -WhatIf
.EXAMPLE
  .\Publish-Reelhouse.ps1 -PublishFolder D:\Apps\Reelhouse -Restart
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string] $PublishFolder = 'C:\Reelhouse\app',

    [switch] $StopRunning,

    [switch] $Restart,

    [ValidatePattern('^[A-Za-z0-9 _.-]{1,64}$')]
    [string] $TaskName = 'Reelhouse'
)

$ErrorActionPreference = 'Stop'

# Load the CIM module once with -WhatIf switched off, so a -WhatIf run does not print a line for every alias the module defines.
& { $WhatIfPreference = $false; $null = Get-CimInstance -ClassName Win32_OperatingSystem }
if ($Restart) { $StopRunning = $true }

$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repo 'src\Reelhouse.Web\Reelhouse.Web.csproj'
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Could not find src\Reelhouse.Web\Reelhouse.Web.csproj under '$repo'. Run this script from a Reelhouse checkout."
}
$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source

# Resolve the target without requiring that it exists yet.
if (-not [System.IO.Path]::IsPathRooted($PublishFolder)) {
    throw "PublishFolder must be a full path such as C:\Reelhouse\app."
}
$target = [System.IO.Path]::GetFullPath($PublishFolder).TrimEnd('\')
$dataFolder = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Reelhouse')).TrimEnd('\')

# Never publish into a drive root, the repository, the source tree or the data folder.
$root = [System.IO.Path]::GetPathRoot($target).TrimEnd('\')
if ($target -ieq $root) { throw "Refusing to publish into a drive root ($target)." }
foreach ($blocked in @($repo, (Join-Path $repo 'src'), $dataFolder)) {
    if ($target -ieq $blocked -or $target.StartsWith($blocked + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        if ($blocked -ieq $repo -and $target.StartsWith((Join-Path $repo 'publish') + '\', [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        throw "Refusing to publish into '$target': it is inside '$blocked'. Choose a separate folder such as C:\Reelhouse\app."
    }
}

$dll = Join-Path $target 'Reelhouse.Web.dll'
$exists = Test-Path -LiteralPath $target
$hasPublish = Test-Path -LiteralPath $dll -PathType Leaf
if ($exists -and -not $hasPublish -and (Get-ChildItem -LiteralPath $target -Force | Select-Object -First 1)) {
    throw "'$target' is not empty and does not hold a Reelhouse publish. Choose an empty folder or an earlier publish folder."
}

# Find a Reelhouse that runs from the publish folder.
$running = @()
if ($hasPublish) {
    $running = @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" |
        Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($dll, [System.StringComparison]::OrdinalIgnoreCase) -ge 0 })
}
if ($running.Count -gt 0 -and -not $StopRunning) {
    throw "Reelhouse is running from '$target' (process $($running.ProcessId -join ', ')). Stop it first, or run again with -StopRunning (or -Restart)."
}

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue

if ($running.Count -gt 0 -and $PSCmdlet.ShouldProcess("Reelhouse (process $($running.ProcessId -join ', '))", 'Stop')) {
    if ($task) { Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue }
    foreach ($process in $running) { Stop-Process -Id $process.ProcessId -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 2
}

if ($PSCmdlet.ShouldProcess($target, "Publish Reelhouse (Release)")) {
    if ($hasPublish) {
        # Remove the old publish, never anything else: the folder was checked above.
        Get-ChildItem -LiteralPath $target -Force | Remove-Item -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    & $dotnet publish $project -c Release -o $target --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit code $LASTEXITCODE). Nothing was started." }
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Publish finished but '$dll' is missing." }

    Write-Host "Published to $target"
    Write-Host "Your data in $dataFolder was not touched."

    if ($Restart) {
        if ($task) {
            Start-ScheduledTask -TaskName $TaskName
            Write-Host "Started the scheduled task '$TaskName'."
        } else {
            Start-Process -FilePath $dotnet -ArgumentList @($dll) -WorkingDirectory $target -WindowStyle Hidden
            Write-Host 'Started Reelhouse (hidden). Install-ReelhouseStartup.ps1 makes it start at sign-in.'
        }
    } else {
        Write-Host 'Start it with: Start-ScheduledTask -TaskName Reelhouse   (or run the Reelhouse.Web.dll with dotnet).'
    }
}
