[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Payload,
    [Parameter(Mandatory)][string] $ReportDirectory,
    [switch] $CheckAdvisories
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$payloadPath = (Resolve-Path -LiteralPath $Payload).Path
$out = (New-Item -ItemType Directory -Force -Path $ReportDirectory).FullName
$dotnet = Join-Path $root '.dotnet/dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$ffmpeg = Join-Path $payloadPath 'Tools/FFmpeg'
& (Join-Path $PSScriptRoot 'Test-FFmpeg.ps1') -Directory $ffmpeg
$files = foreach ($relative in 'MP4A.exe','MP4A.dll','phonon.dll','Cavern.dll','Cavern.Format.dll',
        'Tools/FFmpeg/ffmpeg.exe','Tools/FFmpeg/ffprobe.exe','Tools/SACD/sacd_extract.exe') {
    $path = Join-Path $payloadPath $relative
    if (Test-Path -LiteralPath $path) {
        [ordered]@{ name = $relative; sha256 = (Get-FileHash -LiteralPath $path).Hash
            version = [Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion }
    }
}
$report = [ordered]@{
    sdk = (& $dotnet --version)
    node = (& node --version)
    npm = (& npm.cmd --version)
    uiLock = (Get-FileHash (Join-Path $root 'src/MP4A.Web/package-lock.json')).Hash
    binaries = $files
    ffmpeg = (& (Join-Path $ffmpeg 'ffmpeg.exe') -version)
    decoders = (& (Join-Path $ffmpeg 'ffmpeg.exe') -hide_banner -decoders)
    advisoryChecks = 'Not run'
}
if ($CheckAdvisories) {
    $project = Join-Path $root 'src/MP4A.Desktop/MP4A.Desktop.csproj'
    & $dotnet package list --project $project --no-restore --include-transitive --vulnerable --format json |
        Set-Content -LiteralPath (Join-Path $out 'nuget.json') -Encoding utf8
    $nugetExit = $LASTEXITCODE
    & npm.cmd --prefix (Join-Path $root 'src/MP4A.Web') audit --json |
        Set-Content -LiteralPath (Join-Path $out 'npm.json') -Encoding utf8
    $report.advisoryChecks = @{ nugetExit = $nugetExit; npmExit = $LASTEXITCODE }
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'build.json') -Encoding utf8
if ($CheckAdvisories -and ($nugetExit -or $report.advisoryChecks.npmExit)) {
    throw 'Review the advisory reports for vulnerabilities or a failed advisory lookup.'
}
