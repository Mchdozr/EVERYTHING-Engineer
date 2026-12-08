Set-Location $PSScriptRoot
Write-Host "Worker baslatiliyor (hemen tarar, sonra gunluk bekler)..."
dotnet run --project src\LinkedInJobBot.Worker
