# Creates a per-user Startup shortcut for the assistant.
$scriptPath = Join-Path $PSScriptRoot "Start-VoiceAssistant.ps1"
$startup = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startup "Hex Voice Assistant.lnk"
$wsh = New-Object -ComObject WScript.Shell
$link = $wsh.CreateShortcut($shortcutPath)
$link.TargetPath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$link.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Minimized -File `"$scriptPath`""
$link.WorkingDirectory = $PSScriptRoot
$link.Description = "Hex Voice Assistant"
$link.Save()
Write-Host "Startup shortcut created: $shortcutPath"
