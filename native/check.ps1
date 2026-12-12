#Requires -Version 5.1
[CmdletBinding()]
param(
    [switch] $Measure,
    [switch] $SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
$exe = Join-Path $root 'release\native\XiaoErduo.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Run native\build.ps1 first.' }

function Get-MedianMiB([long[]] $Bytes) {
    [array]::Sort($Bytes)
    $middle = [int][math]::Floor($Bytes.Count / 2)
    $median = ($Bytes[$middle] + $Bytes[$Bytes.Count - 1 - $middle]) / 2
    return [math]::Round($median / 1MB, 1)
}

# The executable only accepts new directories in test mode.
$stamp = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH-mm-ss-fffZ')
$base = Join-Path $root "output\work-audit\native-$stamp"
$checks = if ($Measure) { 'measure' } else { 'self-test', 'smoke' }
foreach ($check in $checks) {
    $folder = Join-Path $base $check
    Write-Host "Running $check in $folder"
    $process = Start-Process -FilePath $exe -WindowStyle Hidden -WorkingDirectory $root `
        -ArgumentList @("--$check", ('"{0}"' -f $folder)) -PassThru
    try {
        if (-not $process.WaitForExit(150000)) {
            $process.Kill()
            throw "Timeout running $check."
        }
        $log = Join-Path $folder 'run.log'
        $lines = Get-Content -LiteralPath $log -Encoding UTF8
        $lines | Write-Host
        if ($process.ExitCode -ne 0 -or $lines[-1] -notmatch '\bPASS$') {
            throw "$check failed with exit code $($process.ExitCode). See $log"
        }
    } finally {
        $process.Dispose()
    }
    if ($Measure) {
        $rows = Get-Content -LiteralPath (Join-Path $folder 'samples.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        $rows | Group-Object phase | ForEach-Object {
            [pscustomobject]@{
                Phase = $_.Name
                Samples = $_.Count
                PrivateMiB = Get-MedianMiB $_.Group.privateBytes
                WorkingSetMiB = Get-MedianMiB $_.Group.workingSet
            }
        }
    }
}
