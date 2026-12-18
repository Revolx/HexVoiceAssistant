$ErrorActionPreference = "Stop"
$Project = Join-Path $PSScriptRoot "DesktopApp\HexVoiceAssistant.Desktop.csproj"
$Publish = Join-Path $PSScriptRoot "DesktopApp\publish"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host ".NET 8 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/8.0" -ForegroundColor Red
    exit 1
}
dotnet publish $Project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $Publish
if ($LASTEXITCODE -ne 0) { throw "Desktop app build failed." }
Copy-Item (Join-Path $PSScriptRoot "DesktopApp\engine") $Publish -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot "DesktopApp\config") $Publish -Recurse -Force
# The desktop editor and engine both use this one published config file.
Copy-Item (Join-Path $PSScriptRoot "DesktopApp\config\applications.json") (Join-Path $Publish "engine\config\applications.json") -Force
Copy-Item (Join-Path $PSScriptRoot "DesktopApp\Apply-Update.ps1") $Publish -Force
Copy-Item (Join-Path $PSScriptRoot "DesktopApp\Install-PerUser.ps1") $Publish -Force
if (Test-Path (Join-Path $PSScriptRoot ".git")) {
    $commit = git -C $PSScriptRoot rev-parse HEAD
    if ($LASTEXITCODE -eq 0) {
        @{ commit = $commit.Trim(); version = "0.5.0" } | ConvertTo-Json | Set-Content (Join-Path $Publish "update-state.json") -Encoding UTF8
    }
}
Write-Host ""
Write-Host "Build complete: $Publish\HexVoiceAssistant.exe" -ForegroundColor Green
Write-Host "Run the EXE. No console window is shown." -ForegroundColor Green
