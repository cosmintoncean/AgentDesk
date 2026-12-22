# Builds the ZIP installer. Without -Version the version in OnScreenAgents.csproj is used.
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$publishDir = Join-Path $projectRoot 'dist\payload'
$packageDir = Join-Path $projectRoot 'dist\package'
$installerZip = Join-Path $projectRoot 'dist\AgentDesk-Installer.zip'

Remove-Item -LiteralPath (Join-Path $projectRoot 'dist') -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $publishDir, $packageDir | Out-Null

$versionArgs = if ($Version) { @("-p:Version=$Version") } else { @() }

dotnet publish (Join-Path $projectRoot 'OnScreenAgents.csproj') `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  --output $publishDir `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  @versionArgs

if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

Copy-Item -LiteralPath (Join-Path $publishDir 'AgentDesk.exe') -Destination (Join-Path $packageDir 'AgentDesk.exe')
Copy-Item -LiteralPath (Join-Path $projectRoot 'installer\Install-AgentDesk.cmd') -Destination $packageDir
Copy-Item -LiteralPath (Join-Path $projectRoot 'installer\Install-AgentDesk.ps1') -Destination $packageDir
Copy-Item -LiteralPath (Join-Path $projectRoot 'installer\Uninstall-AgentDesk.cmd') -Destination $packageDir
Copy-Item -LiteralPath (Join-Path $projectRoot 'installer\Uninstall-AgentDesk.ps1') -Destination $packageDir
Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $packageDir

Compress-Archive -Path (Join-Path $packageDir '*') -DestinationPath $installerZip -CompressionLevel Optimal
Write-Host "Created $installerZip"
