# Build with the C# compiler bundled with Windows. The project is the source of truth.
[CmdletBinding()]
param([ValidateSet('App', 'Core', 'Check', 'Remote', 'Preview')][string]$Target = 'App')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\LightPaste'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires Windows x64 and .NET Framework 4.8.' }

Push-Location -LiteralPath $project
try {
    [xml]$xml = Get-Content -Raw -Encoding UTF8 -LiteralPath 'LightPaste.csproj'
    $properties = $xml.Project.PropertyGroup
    $items = $xml.Project
    $options = @('/nologo', '/utf8output', '/noconfig', '/warnaserror+', '/langversion:5',
                 '/platform:x64', '/optimize+', "/lib:$framework", "/lib:$framework\WPF")
    foreach ($ref in $items.SelectNodes('//*[local-name()="Reference"]')) {
        $options += "/reference:$($ref.Include).dll"
    }
    foreach ($file in $items.SelectNodes('//*[local-name()="EmbeddedResource"]')) {
        $options += "/resource:$($file.Include),$($file.LogicalName)"
    }
    $sources = @($items.SelectNodes('//*[local-name()="Compile"]').Include)
    if ($Target -eq 'App') {
        $dest = Join-Path $root 'artifacts\Release'
        $name = "$($properties.AssemblyName).exe"
        $options += @('/target:winexe', "/main:$($properties.StartupObject)",
            "/win32icon:$($properties.ApplicationIcon)", "/win32manifest:$($properties.ApplicationManifest)")
    } else {
        $dest = Join-Path $root 'artifacts\tests'
        $name = "$Target.exe"
        $options += @('/target:exe', "/main:LightPaste.$Target", "..\..\tests\$Target.cs")
    }
    if ($Target -in @('Check', 'Remote')) {
        $sources += '..\..\tests\IsolatedDesktop.cs'
    }
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    $binary = Join-Path $dest $name
    & $compiler "/out:$binary" @options @sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $Target" }
    Write-Host "Built $binary"
} finally {
    Pop-Location
}
