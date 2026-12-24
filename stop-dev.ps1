# Stops the ResultGen API (port 5033) and web app (ports 5173 to 5178), however they were started
# (start-dev.ps1, dotnet run, or Visual Studio). Anything else on those ports is left alone.
#
# Run from anywhere:  powershell -ExecutionPolicy Bypass -File .\stop-dev.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
. (Join-Path $root 'scripts-dev-common.ps1')

$others = Stop-ResultGenServers (@(5033) + $ResultGenWebPorts) $root
Start-Sleep -Seconds 1
foreach ($o in $others) {
    Write-Host "Port $($o.Port) is used by $($o.Name) (process $($o.Id)), which is not ResultGen. Left it running." -ForegroundColor Yellow
}
Write-Host 'ResultGen servers stopped. You can now build or run from Visual Studio.' -ForegroundColor Green
