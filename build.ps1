param(
    [ValidateSet("framework-dependent", "self-contained")]
    [string]$Mode = "framework-dependent"
)

$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "ClipTyper.csproj"
$outDir = Join-Path $PSScriptRoot "dist\$Mode"

Write-Host "Building ClipTyper ($Mode) -> $outDir" -ForegroundColor Cyan

if ($Mode -eq "self-contained") {
    dotnet publish $proj -c Release -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -o $outDir
} else {
    dotnet publish $proj -c Release -r win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        -o $outDir
}

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$exe = Join-Path $outDir "ClipTyper.exe"
if (Test-Path $exe) {
    $sizeMB = [math]::Round((Get-Item $exe).Length / 1MB, 2)
    Write-Host "Done! Output: $exe ($sizeMB MB)" -ForegroundColor Green
}
