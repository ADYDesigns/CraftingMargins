# Builds the package to upload to the Microsoft Store.  It isn't signed: Microsoft signs it once
# it passes review.  Needs the Windows SDK (makeappx and makepri), which GitHub's Windows
# computers have; .github/workflows/store-package.yml runs this there.
#
#   pwsh packaging/store/make-store-package.ps1
#
# Makes publish\Crafting_Margins_<version>_Store.msix, and leaves publish\store-layout behind.
#
# The Store doesn't take a version starting with 0, so for a 0.x version give a trial number:
#   pwsh packaging/store/make-store-package.ps1 -PackageVersion 1.0.0
param([string]$PackageVersion)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $PackageVersion) { $PackageVersion = $version }
if ($PackageVersion -notmatch '^[1-9]\d*\.\d+\.\d+$') { throw "The Store needs a version like 1.0.0, not starting with 0 (this is $PackageVersion)." }

function Find-SdkTool($name) {
    $found = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\$name" -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
    if (-not $found) { throw "$name wasn't found. Install the Windows SDK, or run the Store package workflow on GitHub." }
    $found.FullName
}
$makeappx = Find-SdkTool 'makeappx.exe'
$makepri = Find-SdkTool 'makepri.exe'

$layout = "$root\publish\store-layout"
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
# Separate files, not one packed .exe: the package is already one file, and this starts faster.
dotnet publish "$root\src\CraftingMargins.App" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none -o $layout
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
if (-not (Test-Path "$layout\Crafting Margins.exe")) { throw 'Crafting Margins.exe is missing from the build' }

Copy-Item "$PSScriptRoot\Images" $layout -Recurse
$manifest = [IO.File]::ReadAllText("$PSScriptRoot\AppxManifest.xml")
$id = Get-Content "$PSScriptRoot\identity.json" -Raw | ConvertFrom-Json
foreach ($key in 'Name', 'Publisher', 'PublisherDisplayName', 'DisplayName') {
    $manifest = $manifest.Replace("{$key}", [Security.SecurityElement]::Escape($id.$key))
}
[IO.File]::WriteAllText("$layout\AppxManifest.xml", $manifest.Replace('{Version}', "$PackageVersion.0"))   # the Store keeps the 4th number for itself

# The index that lets Windows find the icon sizes.
$config = "$root\publish\store-priconfig.xml"
& $makepri createconfig /cf $config /dq en-US /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri createconfig failed' }
$xml = [xml](Get-Content $config)
$xml.resources.packaging | Where-Object { $_ } | ForEach-Object { [void]$xml.resources.RemoveChild($_) }   # one package, not one per language
$xml.Save($config)
& $makepri new /pr $layout /cf $config /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri new failed' }
Remove-Item $config

$package = "$root\publish\Crafting_Margins_${PackageVersion}_Store.msix"
& $makeappx pack /d $layout /p $package /o | Select-Object -Last 3
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }
Write-Host "Made $package ($([math]::Round((Get-Item $package).Length / 1MB, 1)) MB)"
if ($id.Publisher -eq 'CN=Placeholder') { Write-Warning 'identity.json still has placeholders, so the Store would refuse this package.' }