# Builds MouseBattery.exe with the C# compiler that ships with Windows. Nothing to install.
#   .\build.ps1            build
#   .\build.ps1 -Test      build and run the tests
#   .\build.ps1 -Preview   also redraw assets\icons.png and assets\app.ico
param([switch]$Test, [switch]$Preview)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$root = $PSScriptRoot
$common = '/nologo', '/optimize+', '/warnaserror+', '/codepage:65001', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
$lib = Get-ChildItem "$root\src\*.cs" | Where-Object Name -ne 'Program.cs' | ForEach-Object FullName

function Invoke-Csc { & $csc @common @args; if ($LASTEXITCODE) { throw 'Build failed' } }

New-Item -ItemType Directory -Force "$root\dist", "$root\obj" | Out-Null
if ($Preview) {
    Invoke-Csc "/out:$root\obj\Preview.exe" $lib "$root\tests\Preview.cs"
    & "$root\obj\Preview.exe" "$root\assets"
    if ($LASTEXITCODE) { throw 'Preview failed' }
}
Invoke-Csc /target:winexe "/out:$root\dist\MouseBattery.exe" "/win32manifest:$root\src\app.manifest" "/win32icon:$root\assets\app.ico" $lib "$root\src\Program.cs"
if ($Test) {
    Invoke-Csc "/out:$root\obj\Tests.exe" $lib "$root\tests\Tests.cs"
    & "$root\obj\Tests.exe"
    if ($LASTEXITCODE) { throw 'Tests failed' }
    Invoke-Csc "/out:$root\obj\MenuTests.exe" $lib "$root\tests\MenuTests.cs"
    & "$root\obj\MenuTests.exe" "$root\obj"
    if ($LASTEXITCODE) { throw 'Menu tests failed' }
}
Write-Host "Built $root\dist\MouseBattery.exe"
