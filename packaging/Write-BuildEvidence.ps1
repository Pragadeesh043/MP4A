[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Payload,
    [Parameter(Mandatory)][string] $ReportDirectory,
    [string] $Installer,
    [switch] $RequireTrustedInstaller,
    [string] $Dotnet,
    [switch] $CheckAdvisories
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$payloadPath = (Resolve-Path -LiteralPath $Payload).Path
$reportPath = [IO.Path]::GetFullPath($ReportDirectory)
if ($reportPath -eq $payloadPath -or $reportPath.StartsWith($payloadPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Store release evidence outside the installer payload.'
}
$out = (New-Item -ItemType Directory -Force -Path $reportPath).FullName
if (!$Dotnet) {
    $Dotnet = Join-Path $root '.dotnet/dotnet.exe'
    if (!(Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
}
if ($RequireTrustedInstaller -and !$Installer) { throw 'Provide the exact installer to verify its signature.' }
$ffmpeg = Join-Path $payloadPath 'Tools/FFmpeg'
& (Join-Path $PSScriptRoot 'Test-FFmpeg.ps1') -Directory $ffmpeg
function Get-ArtifactRecord([string] $Path, [string] $Name) {
    $item = Get-Item -LiteralPath $Path
    $record = [ordered]@{ name = $Name; bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $Path).Hash }
    if ($item.Extension -in '.exe', '.dll', '.sys', '.msix') {
        $signature = Get-AuthenticodeSignature -LiteralPath $Path
        $record.version = $item.VersionInfo.FileVersion
        $record.signature = [ordered]@{
            status = $signature.Status.ToString()
            publisher = $signature.SignerCertificate.Subject
            thumbprint = $signature.SignerCertificate.Thumbprint
            timestamped = $null -ne $signature.TimeStamperCertificate
        }
    }
    $record
}
$files = @(Get-ChildItem -LiteralPath $payloadPath -File -Recurse | Sort-Object FullName | ForEach-Object {
    Get-ArtifactRecord $_.FullName ([IO.Path]::GetRelativePath($payloadPath, $_.FullName).Replace('\', '/'))
})
$installerRecord = if ($Installer) {
    $resolvedInstaller = (Resolve-Path -LiteralPath $Installer).Path
    Get-ArtifactRecord $resolvedInstaller ([IO.Path]::GetFileName($resolvedInstaller))
}
$lockPath = Join-Path $root 'src/MP4A.Web/package-lock.json'
$assetsPath = Join-Path $root 'src/MP4A.Desktop/obj/project.assets.json'
$lock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json -AsHashtable
$assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json -AsHashtable
$inventory = [ordered]@{
    npm = @($lock.packages.GetEnumerator() | Where-Object Key | ForEach-Object {
        @{ path = $_.Key; version = $_.Value.version; integrity = $_.Value.integrity; development = [bool]$_.Value.dev }
    })
    nuget = @($assets.libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object {
        @{ package = $_.Key; sha512 = $_.Value.sha512 }
    })
    executablePayload = @($files | Where-Object { $_.signature })
}
$inventory | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'dependency-inventory.json') -Encoding utf8
$report = [ordered]@{
    sourceCommit = (& git -C $root rev-parse HEAD)
    sourceDirty = [bool](& git -C $root status --porcelain)
    sdk = (& $Dotnet --version)
    node = (& node --version)
    npm = (& npm.cmd --version)
    uiLock = (Get-FileHash -LiteralPath $lockPath).Hash
    dotnetAssets = (Get-FileHash -LiteralPath $assetsPath).Hash
    payload = $files
    installer = $installerRecord
    ffmpeg = (& (Join-Path $ffmpeg 'ffmpeg.exe') -version)
    decoders = (& (Join-Path $ffmpeg 'ffmpeg.exe') -hide_banner -decoders)
    advisoryChecks = 'Not run'
}
if ($CheckAdvisories) {
    $project = Join-Path $root 'src/MP4A.Desktop/MP4A.Desktop.csproj'
    & $Dotnet package list --project $project --no-restore --include-transitive --vulnerable --format json |
        Set-Content -LiteralPath (Join-Path $out 'nuget.json') -Encoding utf8
    $nugetExit = $LASTEXITCODE
    & npm.cmd --prefix (Join-Path $root 'src/MP4A.Web') audit --json |
        Set-Content -LiteralPath (Join-Path $out 'npm.json') -Encoding utf8
    $npmExit = $LASTEXITCODE
    $nugetReport = Get-Content -LiteralPath (Join-Path $out 'nuget.json') -Raw | ConvertFrom-Json
    $nugetFindings = @(
        foreach ($framework in $nugetReport.projects.frameworks) {
            foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
                if ($package.vulnerabilities) { $package.id }
            }
        }
    )
    $report.advisoryChecks = @{ nugetExit = $nugetExit; npmExit = $npmExit; vulnerableNugetPackages = $nugetFindings }
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'build.json') -Encoding utf8
if ($CheckAdvisories -and ($nugetExit -or $npmExit -or $nugetFindings.Count -or $nugetReport.problems)) {
    throw 'Review the advisory reports for vulnerabilities or a failed advisory lookup.'
}
if ($RequireTrustedInstaller -and ($installerRecord.signature.status -ne 'Valid' -or !$installerRecord.signature.timestamped)) {
    throw 'The installer must have a valid and timestamped Authenticode signature.'
}
