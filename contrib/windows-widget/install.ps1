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
Get-AppxPackage $name | Remove-AppxPackage
if ($Remove) {
    Write-Host 'Spotifast widget removed.'
    return
}

$unlock = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -ErrorAction SilentlyContinue
if ($unlock.AllowDevelopmentWithoutDevLicense -ne 1) {
    throw 'Turn on Developer Mode first: Settings > System > For developers > Developer Mode.'
}

# The widget API comes from the Windows App SDK runtime, which many apps
# already installed; fetch it when this one is missing.
if (-not (Get-AppxPackage 'Microsoft.WindowsAppRuntime.1.8')) {
    winget install --id Microsoft.WindowsAppRuntime.1.8 --exact --accept-package-agreements --accept-source-agreements
}

$platform = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'ARM64' } else { 'x64' }
dotnet build -c Release -p:Platform=$platform
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

$manifest = Get-ChildItem "bin\$platform\Release" -Recurse -Filter AppxManifest.xml |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $manifest) { throw 'The build made no AppxManifest.xml.' }
Add-AppxPackage -Register $manifest.FullName -ForceApplicationShutdown

# The board reads its list of widget providers when it starts.
Get-Process Widgets, WidgetBoard -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host 'Installed. Open the Widgets board (Win+W), choose +, and add Spotifast.'
