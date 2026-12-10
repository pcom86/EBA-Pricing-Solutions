# Starts the GAP pricing stack for local development: FastAPI backend + Blazor frontend.
# Usage:  .\run_pricing_stack.ps1            (starts both)
#         .\run_pricing_stack.ps1 -Stop      (stops both)
param(
    [switch]$Stop,
    [int]$ApiPort = 8000
)

$repoRoot = $PSScriptRoot
$python = Join-Path $repoRoot ".venv\Scripts\python.exe"
$backendDir = Join-Path $repoRoot "BackendEngine"
$webDir = Join-Path $repoRoot "Frontend\BlazorTenderTool\blazor\TenderTool.Web"

function Test-ApiReady {
    try {
        $response = Invoke-RestMethod -Uri "http://127.0.0.1:$ApiPort/health/live" -TimeoutSec 2
        return $response.status -eq "ok"
    } catch {
        return $false
    }
}

if ($Stop) {
    foreach ($port in @($ApiPort, 5160)) {
        Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue |
            Select-Object -ExpandProperty OwningProcess -Unique |
            ForEach-Object {
                $proc = Get-Process -Id $_ -ErrorAction SilentlyContinue
                if ($proc) {
                    Write-Host "Stopping $($proc.ProcessName) listening on :$port (PID $_)..."
                    Stop-Process -Id $_ -Force
                }
            }
    }
    exit
}

if (-not (Test-Path $python)) {
    Write-Error "Virtual environment not found at $python. Create it first (python -m venv .venv) and install requirements-dev.txt + requirements-api.txt."
    exit 1
}

if (Test-ApiReady) {
    Write-Host "Pricing API already running on port $ApiPort." -ForegroundColor Yellow
} else {
    Write-Host "Starting pricing API on http://127.0.0.1:$ApiPort ..." -ForegroundColor Cyan
    Start-Process -FilePath "powershell" -WorkingDirectory $backendDir -ArgumentList @(
        "-NoExit",
        "-Command",
        "`$Host.UI.RawUI.WindowTitle = 'GAP pricing API'; & '$python' -m uvicorn pricing_api:create_app --factory --port $ApiPort"
    )

    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        Start-Sleep -Seconds 1
        if (Test-ApiReady) { $ready = $true; break }
    }
    if (-not $ready) {
        Write-Error "Pricing API did not become ready within 30s. Check the 'GAP pricing API' window for errors."
        exit 1
    }
    Write-Host "Pricing API is live. Docs: http://127.0.0.1:$ApiPort/docs" -ForegroundColor Green
}

Write-Host "Starting Blazor tender tool on http://127.0.0.1:5160 ..." -ForegroundColor Cyan
Start-Process -FilePath "powershell" -WorkingDirectory $webDir -ArgumentList @(
    "-NoExit",
    "-Command",
    "`$Host.UI.RawUI.WindowTitle = 'GAP pricing Blazor'; dotnet run"
)

Write-Host ""
Write-Host "Both servers are starting in separate windows:" -ForegroundColor Green
Write-Host "  API    http://127.0.0.1:$ApiPort  (docs at /docs)"
Write-Host "  Blazor http://127.0.0.1:5160     (open /quotes, click 'Run pricing')"
Write-Host ""
Write-Host "To stop: .\run_pricing_stack.ps1 -Stop   (or close the two windows)"
