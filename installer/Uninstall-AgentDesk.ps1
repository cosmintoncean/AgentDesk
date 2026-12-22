$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\AgentDesk'
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Agent Desk'
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Agent Desk.lnk'

Get-Process AgentDesk -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $startMenuDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $desktopShortcut -Force -ErrorAction SilentlyContinue
Write-Host 'Agent Desk has been removed.'
