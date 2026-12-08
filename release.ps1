# Builds the installer and update package; -Publish also creates the GitHub release.
param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
Set-Location $PSScriptRoot

foreach ($folder in "publish", "releases") {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
}
dotnet tool restore
dotnet publish DesktopWidgets -c Release -r win-x64 --self-contained false -p:Version=$Version -o publish
dotnet vpk pack --packId DesktopWidgets --packVersion $Version --packDir publish --mainExe DesktopWidgets.exe `
    --packTitle "Desktop Widgets" --packAuthors Karlos5000 --icon DesktopWidgets\app.ico `
    --framework net10.0-x64-desktop --runtime win-x64 --outputDir releases

if ($Publish) {
    gh release create "v$Version" (Get-ChildItem releases -File).FullName --title "Desktop Widgets $Version" `
        --notes "New install: DesktopWidgets-win-Setup.exe. Installed versions: tray menu, 'Check for updates'.`n`nNeu installieren: DesktopWidgets-win-Setup.exe. Installierte Versionen: Tray-Menü, 'Nach Updates suchen'."
}
