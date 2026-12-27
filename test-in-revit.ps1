# Runs the tests inside Revit 2025, on temporary copies of Autodesk's sample models.
# Install SignoffBIM first. The test version replaces it until you run this again with -Restore.
# -Only runs some tests, such as 'views,skips'. -Folder uses the files of an earlier run, which 'held' needs.
param([string]$Only, [string]$Folder, [switch]$Restore)
$ErrorActionPreference = 'Stop'
$app = "$env:APPDATA\Autodesk\Revit\Addins\2025\SignoffBIM"
$test = "$PSScriptRoot\src\bin\Test"
$kept = "$PSScriptRoot\src\bin\Installed"
$revit = "$env:ProgramFiles\Autodesk\Revit 2025\Revit.exe"

if (Get-Process Revit -ErrorAction SilentlyContinue) { throw 'Close Revit first.' }
if (-not (Test-Path "$app\SignoffBIM.dll")) { throw 'Install SignoffBIM first.' }
# The kept copy is only right while the test version is still in place. A newer installer may have replaced it.
$testing = (Test-Path "$kept\test-version.txt") -and @(Get-Content "$kept\test-version.txt") -contains (Get-FileHash "$app\SignoffBIM.dll").Hash
if ($Restore) {
    if (-not $testing) { throw 'The test version is not installed, so there is nothing to put back.' }
    Remove-Item "$app\rules\*.json"
    Copy-Item "$kept\rules\*.json" "$app\rules"
    Copy-Item "$kept\SignoffBIM.dll" $app -Force
    if (Test-Path "$kept\help.html") { Copy-Item "$kept\help.html" $app -Force } else { Remove-Item "$app\help.html" -ErrorAction Ignore } # 0.3.0 had none
    Remove-Item $kept -Recurse
    'The installed version is back.'
    return
}
if (-not (Test-Path $revit)) { throw "Revit 2025 was not found at $revit" }

dotnet build "$PSScriptRoot\src\SignoffBIM.csproj" -c Release -p:DemoTool=true -o $test --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The test version did not build.' }
if (-not $testing) {
    if (Test-Path $kept) { Remove-Item $kept -Recurse }
    New-Item -ItemType Directory "$kept\rules" -Force | Out-Null
    Copy-Item "$app\SignoffBIM.dll" $kept
    if (Test-Path "$app\help.html") { Copy-Item "$app\help.html" $kept }
    Copy-Item "$app\rules\*.json" "$kept\rules"
}
# Added before copying, so that a copy that fails half way still leaves the way back.
(Get-FileHash "$test\SignoffBIM.dll").Hash | Add-Content "$kept\test-version.txt"
Copy-Item "$PSScriptRoot\src\rules\*.json" "$app\rules" -Force
Copy-Item "$PSScriptRoot\src\help.html" $app -Force
Copy-Item "$test\SignoffBIM.dll" $app -Force

if (-not $Folder) { $Folder = Join-Path $env:TEMP "SignoffBIMTest-$(Get-Date -Format yyyyMMdd-HHmmss)" }
New-Item -ItemType Directory $Folder -Force | Out-Null
$env:SIGNOFFBIM_TEST = $Folder
$env:SIGNOFFBIM_TEST_ONLY = $Only
Start-Process $revit
$last = if (-not $Only -or $Only -match 'window') { 'WINDOW DONE' } else { 'DONE' }
"Results: $Folder\results.txt"
"Finished when the last line is $last. Then close Revit without saving and run: ./test-in-revit.ps1 -Restore"
