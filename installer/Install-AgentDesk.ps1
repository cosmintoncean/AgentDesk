$ErrorActionPreference = 'Stop'

$sourceExe = Join-Path $PSScriptRoot 'AgentDesk.exe'
if (-not (Test-Path -LiteralPath $sourceExe)) { throw 'AgentDesk.exe was not found beside this installer.' }

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\AgentDesk'
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Agent Desk'
$desktopDir = [Environment]::GetFolderPath('Desktop')
$shell = New-Object -ComObject WScript.Shell

# The program file cannot be replaced while it runs.
Get-Process AgentDesk -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

New-Item -ItemType Directory -Force -Path $installDir, $startMenuDir | Out-Null
Copy-Item -LiteralPath $sourceExe -Destination (Join-Path $installDir 'AgentDesk.exe') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Uninstall-AgentDesk.ps1') -Destination (Join-Path $installDir 'Uninstall-AgentDesk.ps1') -Force

function New-Shortcut([string]$Path, [string]$Target, [string]$Arguments = '') {
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $Target
    $shortcut.Arguments = $Arguments
    $shortcut.WorkingDirectory = Split-Path -Parent $Target
    $shortcut.IconLocation = "$Target,0"
    $shortcut.Save()
}

$installedExe = Join-Path $installDir 'AgentDesk.exe'
New-Shortcut (Join-Path $startMenuDir 'Agent Desk.lnk') $installedExe
New-Shortcut (Join-Path $desktopDir 'Agent Desk.lnk') $installedExe
New-Shortcut (Join-Path $startMenuDir 'Uninstall Agent Desk.lnk') 'powershell.exe' "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $installDir 'Uninstall-AgentDesk.ps1')`""

Start-Process -FilePath $installedExe -WorkingDirectory $installDir
Write-Host 'Agent Desk installed. Start menu and desktop shortcuts are ready.'
