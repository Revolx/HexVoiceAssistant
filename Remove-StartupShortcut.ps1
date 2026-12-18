$startup = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startup "Hex Voice Assistant.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
    Write-Host "Startup shortcut removed."
} else {
    Write-Host "No startup shortcut found."
}
