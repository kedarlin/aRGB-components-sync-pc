# Builds the Windows installer and portable zip into artifacts/releases.
#   powershell -NoProfile -ExecutionPolicy Bypass -File build/publish.ps1 [-Version 1.0.1]
# The app is published self-contained, so users need nothing else installed.
param([string]$Version)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Push-Location $root
try {
    if (-not $Version) {
        $Version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
    }
    Write-Host "Building aRGB Sync $Version"

    & (Join-Path $PSScriptRoot 'fetch-openrgb.ps1')

    $publish = Join-Path $root 'artifacts\publish'
    Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue
    # Keep PublishDir relative to the app project so apostrophes in the checkout path don't break MSBuild item transforms.
    dotnet publish src/ArgbSync.App -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishDir=../../artifacts/publish/
    if ($LASTEXITCODE) { throw "dotnet publish failed" }

    dotnet tool restore
    if ($LASTEXITCODE) { throw "dotnet tool restore failed" }
    dotnet vpk pack `
        --runtime win-x64 `
        --packId aRGBSync `
        --packVersion $Version `
        --packDir $publish `
        --mainExe aRGBSync.exe `
        --packTitle 'aRGB Sync' `
        --packAuthors kedarlin `
        --icon src/ArgbSync.App/Assets/app.ico `
        --outputDir (Join-Path $root 'artifacts\releases')
    if ($LASTEXITCODE) { throw "vpk pack failed" }

    Write-Host "Done. The files are in artifacts\releases. Real releases are built and uploaded by the Release workflow when a release PR merges into main."
}
finally {
    Pop-Location
}
