# Builds TopLeaf with the C# compiler that ships with Windows (.NET Framework 4.8).
# No SDK, NuGet packages, downloads or admin rights are needed.
#   .\build.ps1            tests + app + installer
#   .\build.ps1 -RunTests  ...and run the unit tests (fails the build on any failure)
#   .\build.ps1 -TestsOnly
param([switch]$TestsOnly, [switch]$RunTests)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc  = Join-Path $fw 'csc.exe'
$wpf  = Join-Path $fw 'WPF'
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$dist = Join-Path $root 'dist'
$obj  = Join-Path $root 'obj'
New-Item -ItemType Directory -Force $dist, $obj | Out-Null

$core = @(Get-ChildItem (Join-Path $root 'src\Core') -Filter *.cs | Sort-Object Name | ForEach-Object FullName)
$refs = @('System.dll', 'System.Core.dll', 'System.Runtime.Serialization.dll', 'System.Xml.dll')

function Invoke-Csc([string[]]$cscArgs) {
    & $csc @cscArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
}

# ---- unit tests
$testExe = Join-Path $obj 'TopLeaf.Tests.exe'
Invoke-Csc (@('/nologo', '/target:exe', '/optimize+', '/warn:4', "/out:$testExe") + ($refs | ForEach-Object { "/r:$_" }) + $core + (Join-Path $root 'tests\Tests.cs'))
Write-Host "Built $testExe"
if ($RunTests) {
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'unit tests failed' }
}
if ($TestsOnly) { return }

# ---- icon
$ico = Join-Path $obj 'TopLeaf.ico'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\make-icon.ps1') -Out $ico
if (-not (Test-Path $ico)) { throw 'icon generation failed' }

# ---- app (WinRT metadata from Windows itself, for the optional notification listener and connectivity level)
$winrt = @("/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll") +
         (Get-ChildItem $winmd -Filter *.winmd | Sort-Object Name | ForEach-Object { "/r:$($_.FullName)" })
$app = @(Get-ChildItem (Join-Path $root 'src\App') -Filter *.cs | Sort-Object Name | ForEach-Object FullName)
$exe = Join-Path $dist 'TopLeaf.exe'
Invoke-Csc (@('/nologo', '/target:winexe', '/optimize+', '/warn:4', '/platform:anycpu', "/out:$exe",
       "/win32manifest:$(Join-Path $root 'src\App\app.manifest')", "/win32icon:$ico",
       "/resource:$(Join-Path $root 'src\App\Styles.xaml'),TopLeaf.Styles.xaml",
       "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll", "/r:$wpf\WindowsBase.dll",
       '/r:System.Xaml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll') + ($refs | ForEach-Object { "/r:$_" }) + $winrt + $core + $app)
Copy-Item (Join-Path $root 'src\App\App.config') (Join-Path $dist 'TopLeaf.exe.config') -Force
Write-Host "Built $exe"

# ---- installer (payload = the app exe + config, embedded as resources)
$setupSrc = Join-Path $root 'installer\Setup.cs'
if (Test-Path $setupSrc) {
    $setup = Join-Path $dist 'TopLeaf-Setup.exe'
    Invoke-Csc (@('/nologo', '/target:winexe', '/optimize+', '/warn:4', '/platform:anycpu', "/out:$setup",
           "/win32manifest:$(Join-Path $root 'installer\setup.manifest')", "/win32icon:$ico",
           "/resource:$exe,payload.TopLeaf.exe", "/resource:$(Join-Path $dist 'TopLeaf.exe.config'),payload.TopLeaf.exe.config",
           "/resource:$(Join-Path $root 'LICENSE'),payload.LICENSE.txt",
           "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll", "/r:$wpf\WindowsBase.dll",
           '/r:System.Xaml.dll', '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll') + $setupSrc)
    Write-Host "Built $setup"
}
