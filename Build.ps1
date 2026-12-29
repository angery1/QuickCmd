# Windows PowerShell 5.1 or PowerShell 7. No downloads, global settings or package restore.
[CmdletBinding()]
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows with .NET Framework 4.8 x64 is required.' }
$build = Join-Path $PSScriptRoot 'artifacts'
$release = Join-Path $build 'QuickCmd'
[void][System.IO.Directory]::CreateDirectory($release)
$flags=@('/nologo','/utf8output','/codepage:65001','/optimize+','/platform:anycpu','/warnaserror+')
$refs=@('System','System.Core','System.Xaml','System.Xml','System.Runtime.Serialization','System.Windows.Forms','System.Drawing','WPF\WindowsBase','WPF\PresentationFramework','WPF\PresentationCore') | ForEach-Object {"/r:$fw\$_.dll"}
function Invoke-QuickCmdCompiler([string[]]$Arguments) {
    & $csc @flags @Arguments
    if ($LASTEXITCODE -ne 0) {throw "Compiler exited with $LASTEXITCODE"}
}
Push-Location -LiteralPath $PSScriptRoot
try {
    Invoke-QuickCmdCompiler @('/target:exe','/out:artifacts\Icon.exe','/r:System.Drawing.dll','src\Icon.cs')
    & .\artifacts\Icon.exe .\artifacts\QuickCmd.ico
    if ($LASTEXITCODE -ne 0) {throw 'Icon generation failed.'}
    $shared=@($refs)+@('/win32manifest:src\app.manifest','/win32icon:artifacts\QuickCmd.ico','/resource:src\Theme.xaml,Theme.xaml','/resource:artifacts\QuickCmd.ico,QuickCmd.ico','src\Core.cs','src\RunLine.cs','src\WindowLayout.cs','src\Ui.cs','src\Menu.cs','src\Editor.cs')
    Invoke-QuickCmdCompiler (@('/target:winexe','/out:artifacts\QuickCmd\QuickCmd.exe')+$shared)
    # A build must never replace a user's existing command list.
    $target=Join-Path $release 'commands.json'
    if (-not (Test-Path -LiteralPath $target)) {
        Copy-Item -LiteralPath '.\assets\commands.example.json' -Destination $target
    }
    Copy-Item -LiteralPath '.\assets\GlideX-USB.cmd' -Destination $release
    Copy-Item -LiteralPath '.\assets\Guide.txt' -Destination $release
    if ($Tests) {
        Invoke-QuickCmdCompiler (@('/target:exe','/main:Tests','/out:artifacts\CoreTests.exe','tests\CoreTests.cs')+$shared)
        Invoke-QuickCmdCompiler (@('/target:exe','/main:Bench','/define:DISPLAY','/out:artifacts\Bench.exe','tests\Bench.cs')+$shared)
        Invoke-QuickCmdCompiler (@('/target:exe','/main:ViewTests','/out:artifacts\ViewTests.exe','tests\ViewTests.cs')+$shared)
    }
} finally { Pop-Location }
Write-Output "Built $release\QuickCmd.exe"
