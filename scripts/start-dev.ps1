$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$backendProject = Join-Path $root 'Backend\BDFleVi\BDFleVi\BDFleVi.csproj'
$frontendRoot = Join-Path $root 'Frontend'

Write-Host 'Starting BDFleVi development environment...' -ForegroundColor Cyan
Write-Host 'MongoDB must already be running on mongodb://127.0.0.1:27017.' -ForegroundColor Yellow

$backendJob = Start-Job -Name 'BDFleVi Backend' -ScriptBlock {
    param($project)
    dotnet run --project $project
} -ArgumentList $backendProject

$frontendJob = Start-Job -Name 'BDFleVi Frontend' -ScriptBlock {
    param($path)
    Set-Location $path
    npm.cmd run dev -- --host 127.0.0.1
} -ArgumentList $frontendRoot

Write-Host 'Backend:  http://localhost:5255' -ForegroundColor Green
Write-Host 'Frontend: http://127.0.0.1:5173' -ForegroundColor Green
Write-Host 'Press Ctrl+C to stop both jobs.' -ForegroundColor Cyan

try {
    while ($true) {
        Receive-Job -Job $backendJob, $frontendJob
        Start-Sleep -Seconds 1
    }
}
finally {
    Stop-Job -Job $backendJob, $frontendJob -ErrorAction SilentlyContinue
    Remove-Job -Job $backendJob, $frontendJob -Force -ErrorAction SilentlyContinue
}
