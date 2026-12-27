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
$default = Join-Path $env:LOCALAPPDATA 'Programs\LightPaste'
$custom = Join-Path $stage 'Custom Folder\轻贴'
$profileDir = Join-Path $env:LOCALAPPDATA 'LightPaste'
$shortcuts = @(
    Join-Path ([Environment]::GetFolderPath('Programs')) '轻贴 LightPaste.lnk'
    Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '轻贴.lnk'
)
$marker = 'HKCU:\Software\LightPaste\Installer'
# Query Windows Installer directly. A per-user MSI can be registered without an
# entry in the current user's conventional Uninstall registry key.
$engine = New-Object -ComObject WindowsInstaller.Installer
$upgradeCode = '{EE5C4F6D-08FE-41CC-BAF7-B27257321046}'
if ($engine.RelatedProducts($upgradeCode).Count() -ne 0) { throw 'LightPaste is already registered.' }

foreach ($path in @($default, $custom, $profileDir, $marker) + $shortcuts) {
    if (Test-Path -LiteralPath $path) { throw 'An existing LightPaste installation or profile was found.' }
}

function Invoke-Package([string]$Label, [string]$Operation, [string]$Package, [int]$Expect = 0, [string]$Folder) {
    $log = Join-Path $stage "$Label.log"
    $options = '{0} "{1}" /qn /norestart /L*v "{2}"' -f $Operation, $Package, $log
    if ($Folder) { $options += ' INSTALLFOLDER="{0}"' -f $Folder }
    $process = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne $Expect) {
        Select-String -LiteralPath $log -Pattern 'Error [0-9]{4}|Return value 3|MainEngineThread is returning' |
            Select-Object -Last 8 -ExpandProperty Line | Write-Host
        throw "$Label failed with exit code $($process.ExitCode), expected $Expect."
    }
    Write-Host "PASS $Label"
}

function Assert-Installation([string]$Expected, [string]$App) {
    $installed = @($engine.RelatedProducts($upgradeCode))
    if ($installed.Count -ne 1 -or $engine.ProductState($installed[0]) -ne 5 -or
        $engine.ProductInfo($installed[0], 'VersionString') -ne $Expected -or
        $engine.ProductInfo($installed[0], 'AssignmentType') -ne '0' -or
        (Get-ItemPropertyValue -LiteralPath $marker -Name Version) -ne $Expected) {
        throw "Expected exactly one registered copy of $Expected"
    }
    if ((Get-ItemPropertyValue -LiteralPath $marker -Name InstallFolder).TrimEnd('\') -ne $App) {
        throw 'The installer did not save the selected location.'
    }
    # Resolve both links through Explorer's Unicode shell interface.
    $shell = New-Object -ComObject Shell.Application
    $exe = Join-Path $App '轻贴.exe'
    foreach ($shortcut in $shortcuts) {
        $name = Split-Path -Leaf $shortcut
        if (!(Test-Path -LiteralPath $shortcut)) { throw "Missing shortcut: $name" }
        $folder = $shell.NameSpace((Split-Path -Parent $shortcut))
        $target = $folder.ParseName($name).GetLink().Path
        if (!$target -or !(Test-Path -LiteralPath $target -PathType Leaf) -or
            (Get-Item -LiteralPath $target).FullName -ne (Get-Item -LiteralPath $exe).FullName) {
            throw "Incorrect target for $name"
        }
    }
    foreach ($source in @($bin, "$root\LICENSE", "$root\docs\使用说明.txt")) {
        $path = Join-Path $App (Split-Path -Leaf $source)
        if ((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
            throw 'Installed payload differs from build input'
        }
    }
    Write-Host "PASS $Expected registration, path, desktop and Start menu links, payload"
}

function Assert-Uninstalled {
    foreach ($path in @($default, $custom, $marker) + $shortcuts) {
        if (Test-Path -LiteralPath $path) { throw "Left behind: $(Split-Path -Leaf $path)" }
    }
    if ($engine.RelatedProducts($upgradeCode).Count() -ne 0) { throw 'Product still registered' }
    if ((Get-Content -LiteralPath $sentinel -Raw).Trim() -ne 'test-profile') { throw 'Profile was modified' }
    Write-Host 'PASS clean uninstall and preserved profile'
}

if (!(Test-Path -LiteralPath $msi)) { throw 'Run scripts\Pack.ps1 -WithInstaller first.' }
& "$root\installer\Build.ps1" -TestBaseline
# Simulate a portable user's existing data. Do not open the app or write a real identity.
New-Item -ItemType Directory -Path $profileDir | Out-Null
$sentinel = Join-Path $profileDir 'paired.txt'
Set-Content -LiteralPath $sentinel -Value 'test-profile' -Encoding ASCII
try {
    Invoke-Package 'install-default' '/i' $msi
    Assert-Installation $version $default
    Invoke-Package 'uninstall-default' '/x' $msi
    Assert-Uninstalled

    Invoke-Package 'install-before-move' '/i' $old
    Invoke-Package 'upgrade-change-path' '/i' $msi -Folder $custom
    Assert-Installation $version $custom
    if (Test-Path -LiteralPath $default) { throw 'Previous installation was not removed.' }
    Invoke-Package 'uninstall-after-move' '/x' $msi
    Assert-Uninstalled

    Invoke-Package 'install-custom' '/i' $old -Folder $custom
    Assert-Installation '0.0.1' $custom
    Invoke-Package 'upgrade-keep-path' '/i' $msi
    Assert-Installation $version $custom
    Invoke-Package 'block-downgrade' '/i' $old 1603
    if (!(Select-String -LiteralPath "$stage\block-downgrade.log" -Pattern 'WIX_DOWNGRADE_DETECTED' -Quiet)) {
        throw 'The failed install did not detect a newer product.'
    }
    Assert-Installation $version $custom
    Invoke-Package 'repair' '/fa' $msi
    Assert-Installation $version $custom
    Invoke-Package 'uninstall' '/x' $msi
    Assert-Uninstalled
} finally {
    if (Test-Path -LiteralPath $sentinel) { Remove-Item -LiteralPath $sentinel }
    if ((Test-Path -LiteralPath $profileDir) -and !(Get-ChildItem -LiteralPath $profileDir -Force)) {
        [IO.Directory]::Delete($profileDir, $false)
    }
}
