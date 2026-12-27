# This is a real installation test. Run it only on a clean, disposable Windows account.
[CmdletBinding()]
param([switch]$DisposableEnvironment)
$ErrorActionPreference = 'Stop'
if (!$DisposableEnvironment) {
    throw 'This test installs and removes software. Use -DisposableEnvironment on a disposable Windows VM.'
}

$root = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $root 'artifacts\installer\tests'
$bin = Join-Path $root 'artifacts\Release\轻贴.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($bin).Version.ToString(3)
$msi = Join-Path $root "artifacts\packages\LightPaste-$version-win-x64.msi"
$old = Join-Path $stage 'LightPaste-0.0.1-win-x64.msi'
$app = Join-Path $env:LOCALAPPDATA 'Programs\LightPaste'
$profileDir = Join-Path $env:LOCALAPPDATA 'LightPaste'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) '轻贴 LightPaste.lnk'
$marker = 'HKCU:\Software\LightPaste\Installer'
$uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'

foreach ($path in @($app, $profileDir, $shortcut, $marker)) {
    if (Test-Path -LiteralPath $path) { throw 'An existing LightPaste installation or profile was found.' }
}

function Invoke-Package([string]$Label, [string]$Operation, [string]$Package, [int]$Expect = 0) {
    $log = Join-Path $stage "$Label.log"
    $options = '{0} "{1}" /qn /norestart /L*v "{2}"' -f $Operation, $Package, $log
    $process = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne $Expect) {
        Select-String -LiteralPath $log -Pattern 'Error [0-9]{4}|Return value 3|MainEngineThread is returning' |
            Select-Object -Last 8 -ExpandProperty Line | Write-Host
        throw "$Label failed with exit code $($process.ExitCode), expected $Expect."
    }
    Write-Host "PASS $Label"
}

function Assert-Installation([string]$Expected) {
    $installed = @(Get-ChildItem -LiteralPath $uninstall | Get-ItemProperty |
        Where-Object { $_.DisplayName -eq '轻贴 LightPaste' })
    if ($installed.Count -ne 1 -or $installed[0].DisplayVersion -ne $Expected -or
        (Get-ItemPropertyValue -LiteralPath $marker -Name Version) -ne $Expected) {
        throw "Expected exactly one registered copy of $Expected"
    }
    if (!(Test-Path -LiteralPath $shortcut)) { throw 'Missing Start menu shortcut' }
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    if ($link.TargetPath -ne "$app\轻贴.exe") { throw 'Unexpected shortcut target' }
    foreach ($source in @($bin, "$root\LICENSE", "$root\docs\使用说明.txt")) {
        $path = Join-Path $app (Split-Path -Leaf $source)
        if ((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
            throw 'Installed payload differs from build input'
        }
    }
    Write-Host "PASS $Expected registration, shortcut and payload"
}

if (!(Test-Path -LiteralPath $msi)) { throw 'Run scripts\Pack.ps1 -WithInstaller first.' }
& "$root\installer\Build.ps1" -TestBaseline
# Simulate a portable user's existing data. Do not open the app or write a real identity.
New-Item -ItemType Directory -Path $profileDir | Out-Null
$sentinel = Join-Path $profileDir 'paired.txt'
Set-Content -LiteralPath $sentinel -Value 'test-profile' -Encoding ASCII
try {
    Invoke-Package 'install' '/i' $old
    Assert-Installation '0.0.1'
    Invoke-Package 'upgrade' '/i' $msi
    Assert-Installation $version
    Invoke-Package 'block-downgrade' '/i' $old 1603
    if (!(Select-String -LiteralPath "$stage\block-downgrade.log" -Pattern 'WIX_DOWNGRADE_DETECTED' -Quiet)) {
        throw 'The failed install did not detect a newer product.'
    }
    Assert-Installation $version
    Invoke-Package 'repair' '/fa' $msi
    Assert-Installation $version
    Invoke-Package 'uninstall' '/x' $msi
    if ((Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $shortcut) -or
        (Test-Path -LiteralPath $marker) -or
        (Get-ChildItem -LiteralPath $uninstall | Get-ItemProperty | Where-Object { $_.DisplayName -eq '轻贴 LightPaste' })) {
        throw 'Installer-owned data remained after uninstall'
    }
    if ((Get-Content -LiteralPath $sentinel -Raw).Trim() -ne 'test-profile') { throw 'Profile was modified' }
    Write-Host 'PASS clean uninstall and preserved profile'
} finally {
    if (Test-Path -LiteralPath $sentinel) { Remove-Item -LiteralPath $sentinel }
    if ((Test-Path -LiteralPath $profileDir) -and !(Get-ChildItem -LiteralPath $profileDir -Force)) {
        [IO.Directory]::Delete($profileDir, $false)
    }
}
