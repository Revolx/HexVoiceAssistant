param(
    [Parameter(Mandatory = $true)][string]$StagingPath,
    [Parameter(Mandatory = $true)][string]$InstallPath,
    [Parameter(Mandatory = $true)][string]$DataPath,
    [Parameter(Mandatory = $true)][int]$ProcessId
)

$ErrorActionPreference = "Stop"
$InstallPath = [IO.Path]::GetFullPath($InstallPath)
$StagingPath = [IO.Path]::GetFullPath($StagingPath)
$filesRoot = Join-Path $StagingPath "files"
try {
    Wait-Process -Id $ProcessId -ErrorAction SilentlyContinue
    Get-ChildItem -LiteralPath $filesRoot -File -Recurse | ForEach-Object {
        $relative = $_.FullName.Substring($filesRoot.Length).TrimStart([IO.Path]::DirectorySeparatorChar)
        $destination = [IO.Path]::GetFullPath((Join-Path $InstallPath $relative))
        if (-not $destination.StartsWith($InstallPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Unsafe update path: $relative"
        }
        $parent = Split-Path -Parent $destination
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
    }
    New-Item -ItemType Directory -Path $DataPath -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $StagingPath "update-state.json") -Destination (Join-Path $DataPath "update-state.json") -Force
    Start-Process -FilePath (Join-Path $InstallPath "HexVoiceAssistant.exe")
} finally {
    Remove-Item -LiteralPath $StagingPath -Recurse -Force -ErrorAction SilentlyContinue
}
