param(
    [Parameter(Mandatory = $true)][string]$SourcePath,
    [Parameter(Mandatory = $true)][string]$InstallPath,
    [Parameter(Mandatory = $true)][int]$ProcessId
)
$ErrorActionPreference = "Stop"
Wait-Process -Id $ProcessId -ErrorAction SilentlyContinue
$SourcePath = [IO.Path]::GetFullPath($SourcePath)
$InstallPath = [IO.Path]::GetFullPath($InstallPath)
New-Item -ItemType Directory -Path $InstallPath -Force | Out-Null
Copy-Item -Path (Join-Path $SourcePath "*") -Destination $InstallPath -Recurse -Force
$exe = Join-Path $InstallPath "HexVoiceAssistant.exe"
if (-not (Test-Path $exe)) { throw "Desktop application files were not found in $SourcePath" }
$desktop = [Environment]::GetFolderPath("Desktop")
$shortcutPath = Join-Path $desktop "Hex Voice Assistant.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $InstallPath
$shortcut.Description = "Hex Voice Assistant"
$shortcut.Save()
Start-Process -FilePath $exe
