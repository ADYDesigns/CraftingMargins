# Builds the ".NET version" of the Windows download, for computers where Windows (Smart App
# Control) blocks the single unsigned .exe. It sometimes opens when the .exe doesn't, but not
# always: Smart App Control judges each of our unsigned files too, and blocked version 0.9.9.
#
# The zip holds one folder, laid out so there's little to see:
#   Crafting Margins\
#     How to start Crafting Margins.txt
#     Program\                              the program's files
# Extracted to C:\ it becomes C:\Crafting Margins, the folder the steps' shortcut points at.
# There's no shortcut in the zip: Smart App Control blocks any shortcut that comes from the
# internet ("Dangerous file extension from the web"), so people make it once themselves.
#
# Run from the repository folder:   pwsh packaging/windows/make-dotnet-zip.ps1
# Makes publish\Crafting_Margins_<version>_Windows_DotNet.zip
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$work = Join-Path $root "publish\dotnet-version"
$top = Join-Path $work "Crafting Margins"
$program = Join-Path $top "Program"
$zip = Join-Path $root "publish\Crafting_Margins_${version}_Windows_DotNet.zip"

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
# Not self-contained (uses the installed .NET), not one file, and no .exe of its own.
dotnet publish "$root\src\CraftingMargins.App" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=false -p:UseAppHost=false -o $program
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
if (-not (Test-Path "$program\Crafting Margins.dll")) { throw "Crafting Margins.dll is missing from the build" }

Copy-Item "$root\src\CraftingMargins.App\Assets\CraftingMargins.ico" "$program\Crafting Margins.ico"
Copy-Item "$PSScriptRoot\How to start Crafting Margins.txt" $top

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $top -DestinationPath $zip
Remove-Item $work -Recurse -Force
Write-Host "Made $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
