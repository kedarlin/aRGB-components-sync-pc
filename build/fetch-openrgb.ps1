# Downloads the pinned OpenRGB portable build into vendor/openrgb, which the app bundles.
# OpenRGB publishes no checksums; this hash was confirmed against an independent pin
# (UnsyncLabs/Chroma-Desk) of the same file from the GitHub mirror.
$ErrorActionPreference = 'Stop'

$Url    = 'https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip'
$Sha256 = '63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A'

$dest = Join-Path $PSScriptRoot '..\vendor\openrgb'
if (Test-Path (Join-Path $dest 'OpenRGB.exe')) {
    Write-Host "OpenRGB already present in $dest"
    exit 0
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("openrgb-" + [guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    $zip = Join-Path $work 'openrgb.zip'
    Write-Host "Downloading $Url"
    Invoke-WebRequest -UseBasicParsing $Url -OutFile $zip

    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($actual -ne $Sha256) {
        throw "OpenRGB download hash mismatch: expected $Sha256, got $actual"
    }

    Expand-Archive $zip -DestinationPath $work
    $inner = Join-Path $work 'OpenRGB Windows 64-bit'
    New-Item -ItemType Directory -Force $dest | Out-Null
    Copy-Item (Join-Path $inner '*') $dest -Recurse -Force
    Write-Host "OpenRGB 1.1 extracted to $dest"
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
