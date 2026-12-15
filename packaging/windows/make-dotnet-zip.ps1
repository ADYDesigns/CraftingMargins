# Builds the ".NET version" of the Windows download: the program as files that Microsoft's
# .NET starts, zipped with the steps to install .NET and make a shortcut.  For computers where
# Windows (Smart App Control) blocks the single unsigned .exe: .NET is signed by Microsoft, so
# Windows lets it run the program.
#
# Run from the repository folder:   pwsh packaging/windows/make-dotnet-zip.ps1
# Makes publish\Crafting_Margins_<version>_Windows_DotNet.zip
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$work = Join-Path $root "publish\dotnet-version"
$zip = Join-Path $root "publish\Crafting_Margins_${version}_Windows_DotNet.zip"

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
# Not self-contained (uses the installed .NET), not one file, and no .exe of its own.
dotnet publish "$root\src\CraftingMargins.App" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=false -p:UseAppHost=false -o $work
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

Copy-Item "$root\src\CraftingMargins.App\Assets\CraftingMargins.ico" "$work\Crafting Margins.ico"
Copy-Item "$PSScriptRoot\How to start Crafting Margins.txt" $work
if (-not (Test-Path "$work\Crafting Margins.dll")) { throw "Crafting Margins.dll is missing from the build" }

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$work\*" -DestinationPath $zip
Remove-Item $work -Recurse -Force
Write-Host "Made $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
