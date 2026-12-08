Set-Location $PSScriptRoot
Write-Host "Web arayuzu baslatiliyor: http://localhost:5108"
dotnet run --project src\LinkedInJobBot.Web --launch-profile http
