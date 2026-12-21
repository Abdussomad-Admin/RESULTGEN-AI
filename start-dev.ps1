# Starts ResultGen AI for local development:
#   1. the API   (http://localhost:5033) in its own PowerShell window
#   2. the web app (http://localhost:5173) in its own PowerShell window
# then waits for the API to answer and opens the app in your browser.
#
# Run from anywhere:  powershell -ExecutionPolicy Bypass -File .\start-dev.ps1
# Close the two windows (or press Ctrl+C in them) to stop the servers.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$apiUrl = 'http://localhost:5033'
$webUrl = 'http://localhost:5173'

function Test-Port([int]$port) {
    [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
}

if (Test-Port 5033) {
    Write-Host 'The API is already running on port 5033, so I will use it.' -ForegroundColor Yellow
    Write-Host '(If you changed backend code, close that API window and run this script again.)'
} else {
    Write-Host 'Starting the API...'
    Start-Process powershell -WorkingDirectory $root -ArgumentList @(
        '-NoExit', '-Command',
        "`$Host.UI.RawUI.WindowTitle = 'ResultGen API'; dotnet run --project src/ResultGen.Api --launch-profile http")
}

if (Test-Port 5173) {
    Write-Host 'The web app is already running on port 5173, so I will use it.' -ForegroundColor Yellow
} else {
    if (-not (Test-Path (Join-Path $root 'web\node_modules'))) {
        Write-Host 'Installing web packages (first run only)...'
        Push-Location (Join-Path $root 'web'); npm install; Pop-Location
    }
    Write-Host 'Starting the web app...'
    Start-Process powershell -WorkingDirectory (Join-Path $root 'web') -ArgumentList @(
        '-NoExit', '-Command',
        "`$Host.UI.RawUI.WindowTitle = 'ResultGen Web'; npm run dev")
}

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
    Write-Host "Check the 'ResultGen API' window for errors. If an older API was already running"
    Write-Host '(for example started from Visual Studio), close it and run this script again.'
    exit 1
}

Write-Host "Ready. Opening $webUrl" -ForegroundColor Green
Start-Process $webUrl
