param(
    [string]$Url = "http://localhost:5112/login",
    [int]$MaxStylesheetCount = 5,
    [int]$MaxCompressedCssBytes = 102400
)

$ErrorActionPreference = "Stop"
$temp = Join-Path ([System.IO.Path]::GetTempPath()) "glastok-assets-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path $temp | Out-Null

try {
    $htmlPath = Join-Path $temp "page.html"
    & curl.exe --silent --show-error --fail --compressed `
        --header "Accept-Encoding: gzip" --output $htmlPath $Url
    if ($LASTEXITCODE -ne 0) { throw "İlk sayfa indirilemedi: $Url" }

    $html = Get-Content -Raw $htmlPath
    $matches = [regex]::Matches(
        $html,
        '<link\b(?=[^>]*\brel=["'']stylesheet["''])[^>]*\bhref=["'']([^"'']+)["'']',
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    $stylesheets = @($matches | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    $compressedBytes = 0

    foreach ($stylesheet in $stylesheets) {
        $assetUrl = [uri]::new([uri]$Url, $stylesheet).AbsoluteUri
        $outputPath = Join-Path $temp "$([guid]::NewGuid()).css"
        $size = & curl.exe --silent --show-error --fail --compressed `
            --header "Accept-Encoding: gzip" --output $outputPath `
            --write-out "%{size_download}" $assetUrl
        if ($LASTEXITCODE -ne 0) { throw "CSS indirilemedi: $assetUrl" }
        $compressedBytes += [int64]$size
    }

    [pscustomobject]@{
        Url = $Url
        StylesheetCount = $stylesheets.Count
        CompressedCssBytes = $compressedBytes
        Stylesheets = $stylesheets
    } | Format-List

    if ($stylesheets.Count -gt $MaxStylesheetCount) {
        throw "Stylesheet bütçesi aşıldı: $($stylesheets.Count) > $MaxStylesheetCount"
    }
    if ($compressedBytes -gt $MaxCompressedCssBytes) {
        throw "Sıkıştırılmış CSS bütçesi aşıldı: $compressedBytes > $MaxCompressedCssBytes"
    }
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
