[CmdletBinding()]
param(
    [switch] $Device,
    [switch] $Activation,
    [switch] $Mismatch,
    [switch] $MeasureResampler,
    [switch] $MeasureDspDevices,
    [string] $AppDirectory = 'artifacts/Audit-Dev'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = (Resolve-Path (Join-Path $root $AppDirectory)).Path
$tools = Join-Path $app 'Tools/FFmpeg'
$dotnet = Join-Path $root '.dotnet/dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$oldPath = $env:PATH
$oldHome = $env:DOTNET_CLI_HOME
$oldPackages = $env:NUGET_PACKAGES
$oldRegressionRoot = $env:MP4A_REGRESSION_ROOT
try {
    $env:PATH = "$app;$oldPath"
    $env:DOTNET_CLI_HOME = $root
    $env:NUGET_PACKAGES = Join-Path $root '.nuget/packages'
    $env:MP4A_REGRESSION_ROOT = Join-Path $root '.verify'
    New-Item -ItemType Directory -Path $env:MP4A_REGRESSION_ROOT -Force | Out-Null
    $options = @($tools)
    if ($Device) { $options += '--device' }
    if ($Mismatch) { $options += '--mismatch' }
    if ($MeasureResampler) { $options += '--measure-resampler' }
    if ($MeasureDspDevices) { $options += '--measure-dsp-devices' }
    & $dotnet run --project (Join-Path $PSScriptRoot 'MP4A.Regression') "-p:AppDir=$app" -- @options
    if ($LASTEXITCODE) { throw 'Audio regression checks failed.' }
    if (!$Activation) { return }

    $profile = Join-Path $root ('.verify/activation-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $profile | Out-Null
    $fixture = Join-Path $profile 'silence.wav'
    & (Join-Path $tools 'ffmpeg.exe') -v error -nostdin -f lavfi -i 'anullsrc=r=48000:cl=stereo' -t 15 -c:a pcm_s16le $fixture
    if ($LASTEXITCODE) { throw 'Could not generate the silent WAV.' }
    $info = [Diagnostics.ProcessStartInfo]::new((Join-Path $app 'MP4A.exe'))
    $info.UseShellExecute = $false
    $info.Environment['MP4A_DATA_DIRECTORY'] = $profile
    $info.Environment['MP4A_VERIFY_ACTIVATION'] = '1'
    $info.ArgumentList.Add($fixture)
    $process = [Diagnostics.Process]::Start($info)
    try {
        $log = Join-Path $profile 'Logs/Soundroom.log'
        $deadline = [datetime]::UtcNow.AddSeconds(45)
        while ([datetime]::UtcNow -lt $deadline) {
            if ($process.HasExited) { throw 'MP4A exited during WAV activation.' }
            if ((Test-Path $log) -and (Select-String -LiteralPath $log -SimpleMatch 'Playback advanced past one second.' -Quiet)) {
                Write-Output 'PASS desktop WAV activation and playback progression'
                return
            }
            Start-Sleep -Milliseconds 250
        }
        throw 'Desktop WAV activation timed out.'
    }
    finally {
        if (!$process.HasExited) {
            $process.Refresh()
            [void]$process.CloseMainWindow()
            if (!$process.WaitForExit(8000)) { Write-Warning 'The isolated test window is still open.' }
        }
        $process.Dispose()
    }
}
finally {
    $env:PATH = $oldPath
    $env:DOTNET_CLI_HOME = $oldHome
    $env:NUGET_PACKAGES = $oldPackages
    $env:MP4A_REGRESSION_ROOT = $oldRegressionRoot
}
