<#
.SYNOPSIS
  Starts Reelhouse (the published copy), for example after an update.

.DESCRIPTION
  Starts the sign-in scheduled task if there is one, otherwise runs Reelhouse.Web.dll hidden with dotnet,
  then waits until the health check answers. If Reelhouse is already running from the publish folder it says
  so and does nothing. With -Visible it runs in this window instead (close the window or press Ctrl+C to stop it).

.PARAMETER PublishFolder
  The folder Reelhouse was published to. Default: C:\Reelhouse\app.

.PARAMETER Port
  The port to check after starting. Default: 7420 (use the same value as Reelhouse:Port if you changed it).

.PARAMETER Visible
  Run in this window, with logs on screen, instead of hidden in the background.

.PARAMETER TaskName
  Name of the sign-in scheduled task. Default: Reelhouse.

.EXAMPLE
  .\Start-Reelhouse.ps1
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string] $PublishFolder = 'C:\Reelhouse\app',

    [ValidateRange(1024, 65535)]
    [int] $Port = 7420,

    [switch] $Visible,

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
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Reelhouse.Web.dll was not found in '$folder'. Publish first: .\scripts\windows\Publish-Reelhouse.ps1"
}

function Test-Healthy {
    try {
        $response = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/health" -UseBasicParsing -TimeoutSec 2
        return ($response.StatusCode -eq 200)
    } catch {
        return $false
    }
}

$running = @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" |
    Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($dll, [System.StringComparison]::OrdinalIgnoreCase) -ge 0 }) +
    @(Get-CimInstance Win32_Process -Filter "Name = 'Reelhouse.Web.exe'" |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($folder + '\', [System.StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) {
    Write-Host "Reelhouse is already running from $folder (open http://127.0.0.1:$Port)."
    return
}

$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue

if ($Visible) {
    if ($PSCmdlet.ShouldProcess($dll, 'Run Reelhouse in this window')) {
        Set-Location -LiteralPath $folder
        & $dotnet $dll
    }
    return
}

if ($task) {
    if ($PSCmdlet.ShouldProcess("scheduled task '$TaskName'", 'Start')) {
        Start-ScheduledTask -TaskName $TaskName
    }
} elseif ($PSCmdlet.ShouldProcess($dll, 'Start hidden with dotnet')) {
    Start-Process -FilePath $dotnet -ArgumentList @($dll) -WorkingDirectory $folder -WindowStyle Hidden
}

if (-not $WhatIfPreference) {
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and -not (Test-Healthy)) { Start-Sleep -Milliseconds 500 }
    if (Test-Healthy) {
        Write-Host "Reelhouse is running: http://127.0.0.1:$Port"
    } else {
        throw "Reelhouse did not answer on port $Port within 30 seconds. Look at the newest file in %LOCALAPPDATA%\Reelhouse\logs, or run: .\Start-Reelhouse.ps1 -Visible"
    }
}
