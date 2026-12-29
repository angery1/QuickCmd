[CmdletBinding()]
param([int[]]$Benchmark=@(),[switch]$SkipBuild)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if(-not $SkipBuild){ & (Join-Path $PSScriptRoot 'Build.ps1') -Tests }
$build=Join-Path $PSScriptRoot 'artifacts'
$seed=Join-Path $build ('test-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($seed)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets\commands.example.json') -Destination (Join-Path $seed 'commands.json')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets\GlideX-USB.cmd') -Destination $seed
& (Join-Path $build 'CoreTests.exe') $seed $seed
if ($LASTEXITCODE -ne 0){throw 'Core tests failed'}
& (Join-Path $build 'ViewTests.exe') $seed $build
if ($LASTEXITCODE -ne 0){throw 'View tests failed'}
foreach($size in $Benchmark){
    if ($size -lt 1 -or $size -gt 10000){throw 'Choose a size from 1 to 10000'}
    & (Join-Path $build 'Bench.exe') $size $seed
    if ($LASTEXITCODE -ne 0){throw 'Benchmark failed'}
}
