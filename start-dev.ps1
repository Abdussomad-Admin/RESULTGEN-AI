# Starts ResultGen AI for local development:
#   1. the API   (http://localhost:5033) in its own PowerShell window
#   2. the web app (http://localhost:5173, or the next free port if another program uses it) in its own PowerShell window
# then waits for the API to answer and opens the app in your browser.
# Any ResultGen API or web server already running (from an earlier start, dotnet run or Visual Studio) is stopped
# first, so the build never fails on locked files. Other programs are never touched.
#
# Easiest: double-click start-dev.cmd. Or run from anywhere:  powershell -ExecutionPolicy Bypass -File .\start-dev.ps1
# Close the two windows, or run .\stop-dev.ps1, to stop the servers.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$apiUrl = 'http://localhost:5033'

. (Join-Path $root 'scripts-dev-common.ps1')

# One way at a time: an API left running (from an earlier start, dotnet run or Visual Studio) locks the DLLs in
# bin\Debug and the next build fails with MSB3027/MSB3021 "file is being used by another process". So stop any
# ResultGen server on our ports first; never touch other programs.
$others = @(Stop-ResultGenServers (@(5033) + $ResultGenWebPorts) $root | Where-Object { $_.Port -eq 5033 })
if ($others.Count -gt 0) {
    foreach ($o in $others) {
        Write-Host "Port $($o.Port) is used by $($o.Name) (process $($o.Id)), which is not ResultGen." -ForegroundColor Red
    }
    Write-Host 'Close that program (or free the port) and run this script again.' -ForegroundColor Red
    exit 1
}
Start-Sleep -Seconds 1
$webPort = Get-FreeWebPort $ResultGenWebPorts
if (-not $webPort) {
    Write-Host "Ports $($ResultGenWebPorts[0]) to $($ResultGenWebPorts[-1]) are all in use. Close another web project and try again." -ForegroundColor Red
    exit 1
}
$webUrl = "http://localhost:$webPort"
if ($webPort -ne 5173) { Write-Host "Port 5173 is used by another program, so ResultGen will use $webUrl instead." -ForegroundColor Yellow }

Write-Host 'Starting the API...'
Start-Process powershell -WorkingDirectory $root -ArgumentList @(
    '-NoExit', '-Command',
    "`$Host.UI.RawUI.WindowTitle = 'ResultGen API'; dotnet run --project src/ResultGen.Api --launch-profile http")

if (-not (Test-Path (Join-Path $root 'web\node_modules'))) {
    Write-Host 'Installing web packages (first run only)...'
    Push-Location (Join-Path $root 'web'); npm.cmd install; Pop-Location
}
Write-Host 'Starting the web app...'
Start-Process powershell -WorkingDirectory (Join-Path $root 'web') -ArgumentList @(
    '-NoExit', '-Command',
    "`$Host.UI.RawUI.WindowTitle = 'ResultGen Web'; npm.cmd run dev -- --port $webPort --strictPort")

Write-Host 'Waiting for the API to answer (the first start can take a minute)...'
$deadline = (Get-Date).AddMinutes(3)
$ready = $false
while ((Get-Date) -lt $deadline) {
    try {
        # -MaximumRedirection 0: a redirect means the API runs with the wrong settings, so it must not count.
        $r = Invoke-WebRequest "$apiUrl/api/health" -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 3
        if ($r.StatusCode -eq 200) { $ready = $true; break }
    } catch { }
    Start-Sleep -Seconds 2
}

if (-not $ready) {
    Write-Host "The API did not answer at $apiUrl/api/health." -ForegroundColor Red
    Write-Host "Check the 'ResultGen API' window for errors (for example PostgreSQL not running)."
    exit 1
}

Write-Host ''
Write-Host 'ResultGen AI is running.' -ForegroundColor Green
Write-Host "  Web app : $webUrl"
Write-Host "  API     : $apiUrl  (health: $apiUrl/api/health)"
Write-Host '  Demo accounts (password = your Seed:DemoPassword user-secret):'
Write-Host '    admin@greenfield.demo     school admin'
Write-Host '    teacher1@greenfield.demo  teacher (Mathematics, Basic Science in JSS 2A and 2B)'
Write-Host '    teacher2@greenfield.demo  teacher (English, Social Studies, Civic Education in JSS 2A)'
Write-Host '    parent1@greenfield.demo   parent of two children'
Write-Host '  To stop: close the two windows, or double-click stop-dev.cmd'
Write-Host '  Use one way at a time: stop these before pressing F5 in Visual Studio.'
Start-Process $webUrl
