# The NuGet cache and all installer inputs are build outputs, never shipped to users.
[CmdletBinding()]
param([switch]$TestBaseline)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$binary = Join-Path $root 'artifacts\Release\轻贴.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($binary).Version
$stage = Join-Path $root 'artifacts\installer'
$cache = Join-Path $stage 'nuget'
$tools = Join-Path $stage ([Guid]::NewGuid().ToString('N'))
$dotnet = (Get-Command dotnet.exe -CommandType Application).Source
$wixVersion = '5.0.2'
New-Item -ItemType Directory -Force -Path $cache, $tools | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Expand-WixPackage([string]$Id, [string]$ExpectedHash) {
    $name = "$Id.$wixVersion.nupkg"
    $package = Join-Path $cache $name
    if (!(Test-Path -LiteralPath $package)) {
        $uri = "https://api.nuget.org/v3-flatcontainer/$Id/$wixVersion/$name"
        Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $package -TimeoutSec 120
    }
    if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $ExpectedHash) {
        throw "Unexpected SHA-256 for $name. Check the file in $cache before retrying."
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($package, (Join-Path $tools $Id))
}

if ($TestBaseline) {
    # A lower MSI product version with the same payload to exercise MajorUpgrade.
    # This fixture must never enter the release package directory.
    $version = [version]'0.0.1.0'
    $dest = Join-Path $stage 'tests'
} else {
    $dest = Join-Path $root 'artifacts\packages'
}
if ($version.Major -gt 255 -or $version.Minor -gt 255 -or $version.Revision -ne 0) {
    throw "MSI requires a three-part version (major/minor <= 255 and revision 0): $version"
}
# Use a single ProductCode per three-part version, independent of rebuild location.
$suffix = '{0:X2}{1:X2}{2:X4}' -f $version.Major, $version.Minor, $version.Build
$release = $version.ToString(3)
$name = "LightPaste-$release-win-x64.msi"
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$msi = Join-Path $dest $name

Push-Location -LiteralPath $root
try {
    Expand-WixPackage 'wix' 'F30EF0C74E2A986126539C5780BE93AC24E8136EAF723B1937B26272703AE173'
    Expand-WixPackage 'wixtoolset.ui.wixext' '5EF2C707614B9F70B6BBADD2D4ABCB4124EFEE215E9B16BFBC80113079A604C7'
    $cli = Join-Path $tools 'wix\tools\net6.0\any\wix.dll'
    $ui = Join-Path $tools 'wixtoolset.ui.wixext\wixext5\WixToolset.UI.wixext.dll'
    & "$PSScriptRoot\Assets.ps1" -Version $release
    $argsBuild = @('build', '-arch', 'x64', '-culture', 'zh-CN', '-ext', $ui,
        '-d', "AppVersion=$release", '-d', "ProductSuffix=$suffix", '-pdbtype', 'none',
        '-out', $msi, 'installer\LightPaste.wxs')
    & $dotnet --roll-forward LatestMajor $cli @argsBuild
    if ($LASTEXITCODE -ne 0) { throw "WiX build failed for $name" }
    # ICE91 flags files in user-specific folders. This package explicitly disallows ALLUSERS.
    & $dotnet --roll-forward LatestMajor $cli msi validate -sice ICE91 $msi
    if ($LASTEXITCODE -ne 0) { throw "Windows Installer validation failed for $name" }
    Write-Host "Validated $msi"
} finally {
    Pop-Location
    # Only remove the newly created, random extraction directory under artifacts.
    $resolved = (Resolve-Path -LiteralPath $tools).Path
    if ((Split-Path -Parent $resolved) -eq $stage -and (Split-Path -Leaf $resolved) -match '^[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
