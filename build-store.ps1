[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $OutputDirectory,
    [string] $MakeAppx,
    [string] $MakePri,
    [Parameter(Mandatory)][string] $FFmpegDirectory,
    [Parameter(Mandatory)][string] $ApprovedFFmpegChecksums,
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$FFmpegDirectory = (Resolve-Path -LiteralPath $FFmpegDirectory).Path
$approved = @{}
foreach ($line in Get-Content -LiteralPath $ApprovedFFmpegChecksums) {
    if ($line -match '^\s*$') { continue }
    if ($line -notmatch '^([a-fA-F0-9]{64})\s+\*?([a-zA-Z0-9_.-]+)$') {
        throw 'Expected a SHA-256 checksum and a bare filename on each line.'
    }
    if ($approved.ContainsKey($Matches[2])) { throw "Duplicate approved filename: $($Matches[2])." }
    $approved[$Matches[2]] = $Matches[1]
}

function Confirm-ApprovedFFmpeg([string] $Directory) {
    $files = @(Get-ChildItem -LiteralPath $Directory -File | Where-Object {
        $_.Name -in 'ffmpeg.exe', 'ffprobe.exe' -or $_.Extension -eq '.dll'
    })
    if ('ffmpeg.exe' -notin $files.Name -or 'ffprobe.exe' -notin $files.Name -or $files.Count -ne $approved.Count) {
        throw 'The FFmpeg binaries must exactly match the approved checksum inventory.'
    }
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ine $approved[$file.Name]) {
            throw "Unapproved FFmpeg binary or checksum mismatch: $($file.Name)."
        }
    }
}
Confirm-ApprovedFFmpeg $FFmpegDirectory
$buildDirectory = Join-Path $output ('build-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $buildDirectory 'payload'
$project = Join-Path $PSScriptRoot 'src\MP4A.Desktop\MP4A.Desktop.csproj'
$web = Join-Path $PSScriptRoot 'src\MP4A.Web'
$localSdk = Join-Path $PSScriptRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localSdk) { $localSdk } else { 'dotnet' }
$env:DOTNET_CLI_HOME = $PSScriptRoot
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget\packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

function Invoke-BuildTool([string] $Executable, [string[]] $Arguments) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Executable failed with exit code $LASTEXITCODE." }
}

Push-Location $web
try {
    if (!$NoRestore -or !(Test-Path -LiteralPath 'node_modules\.bin\vite.cmd')) {
        Invoke-BuildTool npm.cmd @('ci')
    }
    Invoke-BuildTool npm.cmd @('run', 'build')
}
finally { Pop-Location }

$buildArguments = @('build', $project, '-t:Rebuild', '-c', 'Release', '-o', ($payload + '\'), '-r', 'win-x64',
    '--self-contained', 'true', '-p:DebugType=embedded', '-p:RequireFFmpeg=true', "-p:FFmpegDirectory=$FFmpegDirectory")
if ($NoRestore) { $buildArguments += '--no-restore' }
Invoke-BuildTool $dotnet $buildArguments

if (!$MakeAppx) {
    $MakeAppx = (Get-Command makeappx.exe -ErrorAction SilentlyContinue).Source
    if (!$MakeAppx) {
        $tools = Join-Path $env:NUGET_PACKAGES 'microsoft.windows.sdk.buildtools'
        $MakeAppx = Get-ChildItem -Path "$tools\*\bin\*\x64\makeappx.exe" -File |
            Sort-Object { [version]$_.Directory.Parent.Name }, { [version]$_.Directory.Parent.Parent.Parent.Name } -Descending |
            Select-Object -First 1 -ExpandProperty FullName
    }
}
if (!$MakeAppx) { throw 'Locate the Windows SDK x64 MakeAppx.exe and pass its path with -MakeAppx.' }
if (!$MakePri) { $MakePri = Join-Path (Split-Path -Parent $MakeAppx) 'makepri.exe' }
if (!(Test-Path -LiteralPath $MakePri -PathType Leaf)) {
    throw 'Locate the Windows SDK x64 MakePri.exe and pass its path with -MakePri.'
}

foreach ($file in 'MP4A.exe', 'MP4A.pri', 'App.xbf', 'UI\MainWindow.xbf', 'coreclr.dll',
    'phonon.dll', 'WebView2Loader.dll', 'Glassroom\index.html', 'Tools\FFmpeg\ffmpeg.exe', 'Tools\FFmpeg\ffprobe.exe') {
    if (!(Test-Path -LiteralPath (Join-Path $payload $file) -PathType Leaf)) {
        throw "Store payload is missing $file."
    }
}
Confirm-ApprovedFFmpeg (Join-Path $payload 'Tools\FFmpeg')
Copy-Item -LiteralPath $ApprovedFFmpegChecksums -Destination (Join-Path $payload 'Tools\FFmpeg\Approved-binaries.sha256')
& (Join-Path $PSScriptRoot 'packaging\Test-FFmpeg.ps1') -Directory (Join-Path $payload 'Tools\FFmpeg') -WriteBuildInfo
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE'), (Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.md') -Destination $payload
& (Join-Path $PSScriptRoot 'packaging\Copy-Notices.ps1') -Payload $payload -UiDirectory $web -Project $project

Add-Type -AssemblyName System.Drawing
$source = [Drawing.Image]::FromFile((Join-Path $web 'public\Logo V2.png'))
try {
    $logos = @{
        (Join-Path $payload 'Assets\StoreLogo.png') = 50
        (Join-Path $payload 'Assets\Square44x44Logo.png') = 44
        (Join-Path $payload 'Assets\Square150x150Logo.png') = 150
        (Join-Path $buildDirectory 'MP4A-Store-Tile-300.png') = 300
    }
    foreach ($logo in $logos.GetEnumerator()) {
        $size = $logo.Value
        $scale = $size / [Math]::Max($source.Width, $source.Height)
        $width = [int]($source.Width * $scale)
        $height = [int]($source.Height * $scale)
        $bitmap = [Drawing.Bitmap]::new($size, $size)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.DrawImage($source, [int](($size - $width) / 2), [int](($size - $height) / 2), $width, $height)
            $bitmap.Save($logo.Key, [Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $graphics.Dispose()
            $bitmap.Dispose()
        }
    }
}
finally { $source.Dispose() }

$manifest = Join-Path $PSScriptRoot 'packaging\AppxManifest.xml'
Copy-Item -LiteralPath $manifest -Destination $payload
$identity = ([xml](Get-Content -LiteralPath $manifest -Raw)).Package.Identity.Name
$priConfig = Join-Path $buildDirectory 'priconfig.xml'
Invoke-BuildTool $MakePri @('createconfig', '/cf', $priConfig, '/dq', 'en-US', '/o')
# Keep all resources in this package instead of generating separate resource packages.
$config = [xml](Get-Content -LiteralPath $priConfig -Raw)
$config.resources.RemoveChild($config.resources.packaging) | Out-Null
$config.Save($priConfig)
$resources = Join-Path $payload 'resources.pri'
# MP4A.pri already merges the app and WinUI resources. Import it once to avoid
# duplicate entries from scanning the individual framework PRI files as well.
$priInput = Join-Path $buildDirectory 'pri-input'
New-Item -ItemType Directory -Path $priInput -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $payload 'MP4A.pri') -Destination $priInput
Invoke-BuildTool $MakePri @('new', '/pr', $priInput, '/cf', $priConfig,
    '/mn', (Join-Path $payload 'AppxManifest.xml'), '/in', $identity, '/of', $resources, '/o')
$priDump = Join-Path $buildDirectory 'resources.xml'
Invoke-BuildTool $MakePri @('dump', '/if', $resources, '/of', $priDump, '/o')
$resourceIndex = [xml](Get-Content -LiteralPath $priDump -Raw)
foreach ($resource in 'Files/App.xbf', 'Files/UI/MainWindow.xbf') {
    $uri = "ms-resource://$identity/$resource"
    if (!$resourceIndex.SelectSingleNode("//NamedResource[@uri='$uri']")) {
        throw "Store resource index is missing $uri."
    }
}
$version = ([xml](Get-Content -LiteralPath $manifest -Raw)).Package.Identity.Version
$packageName = "MP4A_${version}_x64.msix"
$stagedPackage = Join-Path $buildDirectory $packageName
Invoke-BuildTool $MakeAppx @('pack', '/d', $payload, '/p', $stagedPackage)
$package = Join-Path $output $packageName
Move-Item -LiteralPath $stagedPackage -Destination $package -Force
Move-Item -LiteralPath (Join-Path $buildDirectory 'MP4A-Store-Tile-300.png') -Destination $output -Force
$hash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $packageName" | Set-Content -LiteralPath "$package.sha256" -Encoding ascii
Write-Output $package
