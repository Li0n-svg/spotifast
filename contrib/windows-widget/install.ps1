# Builds the Spotifast widget and registers it with Windows, so it appears
# under "+" on the Widgets board. Run from this folder in PowerShell:
#
#   .\install.ps1            build and install (or reinstall)
#   .\install.ps1 -Remove    take it off again
#
# Needs the .NET 8 SDK and Developer Mode (Settings > System > For developers),
# because the package is registered from its folder rather than signed.

param([switch]$Remove)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$name = 'Spotifast.Widget'
if ($Remove) {
    Get-AppxPackage $name | Remove-AppxPackage
    Write-Host 'Spotifast widget removed.'
    return
}

$unlock = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -ErrorAction SilentlyContinue
if ($unlock.AllowDevelopmentWithoutDevLicense -ne 1) {
    throw 'Turn on Developer Mode first: Settings > System > For developers > Developer Mode.'
}

$platform = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'ARM64' } else { 'x64' }
# A pinned widget keeps its program running, which locks the build output.
Get-Process SpotifastWidget -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -like "$PSScriptRoot\*" } | Stop-Process -Force
dotnet build -c Release -p:Platform=$platform
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

$manifest = Get-ChildItem "bin\$platform\Release" -Recurse -Filter AppxManifest.xml |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $manifest) { throw 'The build made no AppxManifest.xml.' }

# The widget API comes from the Windows App SDK runtime, which many apps
# already installed. Registration fails on a copy older than the one the
# build names, so compare against that; winget brings the latest 1.8.
[xml]$xml = Get-Content $manifest.FullName
$needed = $xml.Package.Dependencies.PackageDependency |
    Where-Object Name -like 'Microsoft.WindowsAppRuntime.*' | Select-Object -First 1
if ($needed) {
    $runtime = Get-AppxPackage $needed.Name |
        Sort-Object { [version]$_.Version } -Descending | Select-Object -First 1
    if (-not $runtime -or [version]$runtime.Version -lt [version]$needed.MinVersion) {
        winget install --id $needed.Name --exact --accept-package-agreements --accept-source-agreements
    }
}

# Registering over the installed copy updates it in place, so widgets
# already pinned on the board stay there.
Add-AppxPackage -Register $manifest.FullName -ForceApplicationShutdown -ForceUpdateFromAnyVersion

# The board reads its list of widget providers when it starts.
Get-Process Widgets, WidgetBoard -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host 'Installed. Open the Widgets board (Win+W), choose +, and add Spotifast.'
