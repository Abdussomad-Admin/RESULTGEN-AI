# Shared helpers for start-dev.ps1 and stop-dev.ps1 (dot-sourced; not meant to be run directly).

# Finds the processes listening on a port, with their name and command line.
function Get-PortOwner([int]$port) {
    $ids = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty OwningProcess -Unique
    foreach ($id in $ids) {
        $p = Get-CimInstance Win32_Process -Filter "ProcessId=$id" -ErrorAction SilentlyContinue
        if ($p) { [pscustomobject]@{ Id = $id; Name = $p.Name; CommandLine = [string]$p.CommandLine } }
    }
}

# True only for ResultGen's own servers: the API exe/dll, or Vite started from this repo's web folder.
function Test-ResultGenProcess($owner, [string]$root) {
    if ($owner.Name -ieq 'ResultGen.Api.exe') { return $true }
    $cmd = $owner.CommandLine
    if ($cmd -match 'ResultGen\.Api') { return $true }
    if ($owner.Name -ieq 'node.exe' -and $cmd -match 'vite' -and $cmd -like "*$root*") { return $true }
    return $false
}

# Stops ResultGen servers on the given ports (and their child processes). Never touches anything else;
# returns the owners it left alone so the caller can explain.
function Stop-ResultGenServers([int[]]$ports, [string]$root) {
    $others = @()
    foreach ($port in $ports) {
        foreach ($owner in @(Get-PortOwner $port)) {
            if (Test-ResultGenProcess $owner $root) {
                Write-Host "Stopping $($owner.Name) (process $($owner.Id)) on port $port..."
                & taskkill /PID $owner.Id /T /F | Out-Null
            } else {
                $others += [pscustomobject]@{ Port = $port; Name = $owner.Name; Id = $owner.Id }
            }
        }
    }
    return $others
}

# The web app normally uses 5173. If another program has it (for example another project's Vite), use the next free one.
$ResultGenWebPorts = 5173..5178

function Get-FreeWebPort([int[]]$ports) {
    foreach ($port in $ports) { if (@(Get-PortOwner $port).Count -eq 0) { return $port } }
    return $null
}
