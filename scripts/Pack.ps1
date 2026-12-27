# ZIP stays available offline. The optional MSI uses pinned WiX tools.
[CmdletBinding()]
param([switch]$WithInstaller)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& "$PSScriptRoot\Build.ps1"
$binary = Join-Path $root 'artifacts\Release\轻贴.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($binary).Version.ToString(3)
$dest = Join-Path $root 'artifacts\packages'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$stem = "LightPaste-$version-win-x64"
$files = @($binary, "$root\LICENSE", "$root\docs\使用说明.txt")
Compress-Archive -LiteralPath $files -DestinationPath "$dest\$stem.zip" -Force

$extensions = @('zip')
if ($WithInstaller) {
    & "$root\installer\Build.ps1"
    $extensions += 'msi'
}
foreach ($extension in $extensions) {
    $name = "$stem.$extension"
    $path = Join-Path $dest $name
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath "$path.sha256" -Encoding ASCII
    Write-Host "Created $path and SHA-256 checksum"
}
