# Tests, builds and packages SignoffBIM. Needs Windows and the .NET 8 SDK, not Revit.
# -Release also checks that the project pages name the version being released.
param([string]$Version, [switch]$Release)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ($Release) {
    $now = ([xml](Get-Content Directory.Build.props -Raw)).SelectSingleNode('//Version').InnerText
    $old = 'README.md', 'CHANGELOG.md', 'docs/test-results.md', '.github/ISSUE_TEMPLATE/bug.yml' |
        Where-Object { -not (Select-String -Path $_ -SimpleMatch $now -Quiet) }
    if ($old) { throw "These pages do not name version ${now}: $($old -join ', ')" }
}
$v = if ($Version) { @("-p:Version=$Version") } else { @() }

function Invoke-Step([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Failed: dotnet $($Arguments -join ' ')" }
}
Invoke-Step @('run', '--project', 'tests', '-c', 'Release')
# The tests that run inside Revit cannot run here, but they must compile. Built first, so the release build replaces it.
Invoke-Step @('build', 'src/SignoffBIM.csproj', '-c', 'Release', '--nologo', '-v', 'q', '--no-incremental', '-p:DemoTool=true', '-o', 'src/bin/Test')
Invoke-Step (@('build', 'src/SignoffBIM.csproj', '-c', 'Release', '--nologo', '-v', 'q', '--no-incremental') + $v)
Invoke-Step (@('build', 'installer/Installer.wixproj', '-c', 'Release', '--nologo', '-v', 'q', '-o', 'dist') + $v)

# Read the finished installer: a rule file that is missing, or left over from an earlier build, must not reach users.
$msi = Get-ChildItem dist\*.msi | Sort-Object LastWriteTime | Select-Object -Last 1
$reader = New-Object -ComObject WindowsInstaller.Installer
$db = $reader.OpenDatabase($msi.FullName, 0)
$view = $db.OpenView('SELECT `FileName` FROM `File`')
$view.Execute()
$packed = while ($row = $view.Fetch()) { $row.StringData(1).Split('|')[-1] }
$view.Close()
foreach ($o in $view, $db, $reader) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($o) } # or the next build finds the file in use
$difference = Compare-Object @($packed | Where-Object { $_ -like '*.json' -and $_ -ne 'SignoffBIM.deps.json' }) @((Get-ChildItem src\rules\*.json).Name)
if ($difference) { throw "The rule files in the installer are not the ones in src\rules: $($difference.InputObject -join ', ')" }
if ($packed -notcontains 'help.html') { throw 'The help page is missing from the installer.' }
"{0}  {1:N0} KB, {2} files" -f $msi.Name, ($msi.Length / 1KB), $packed.Count
