# Playwright Chromium kurulumu (projeye ozel surum)
$script = Join-Path $PSScriptRoot "src\LinkedInJobBot.Web\bin\Debug\net8.0\playwright.ps1"
if (-not (Test-Path $script)) {
    Write-Host "Once build alin: dotnet build src\LinkedInJobBot.Web\LinkedInJobBot.Web.csproj"
    dotnet build (Join-Path $PSScriptRoot "src\LinkedInJobBot.Web\LinkedInJobBot.Web.csproj") -c Debug
}
powershell -ExecutionPolicy Bypass -File $script install chromium
Write-Host "Tamam. Simdi uygulamayi yeniden baslatin."
