[CmdletBinding()]
param([switch]$Interactive)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dest = Join-Path $root 'artifacts\tests'
$targets = @('Core')
if ($Interactive) { $targets += @('Check', 'Remote', 'Preview') }
foreach ($target in $targets) {
    & "$PSScriptRoot\Build.ps1" -Target $target
    Push-Location -LiteralPath $dest
    try {
        if ($Interactive) {
            # The isolated clipboard tests send these public source files as fixtures.
            Copy-Item -LiteralPath "$root\tests\Check.cs", "$root\tests\Remote.cs" -Destination $dest -Force
        }
        & ".\$target.exe"
        if ($LASTEXITCODE -ne 0) { throw "Test failed for $target" }
    } finally {
        Pop-Location
    }
}
