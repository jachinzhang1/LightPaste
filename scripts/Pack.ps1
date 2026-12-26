# Create the portable package from an explicit allowlist. No test output or user state.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& "$PSScriptRoot\Build.ps1"
$binary = Join-Path $root 'artifacts\Release\轻贴.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($binary).Version.ToString(3)
$dest = Join-Path $root 'artifacts\packages'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$name = "LightPaste-$version-win-x64.zip"
$zip = Join-Path $dest $name
$files = @($binary, "$root\LICENSE", "$root\docs\使用说明.txt")
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $name" | Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
Write-Host "Created $zip"
