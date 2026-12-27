# Render the WiX wizard background and license from the same inputs as the app.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts\installer'
New-Item -ItemType Directory -Path $out -Force | Out-Null

function New-InstallerImage([string]$Name, [int]$Height, [int]$Size) {
    $image = [Drawing.Bitmap]::new(493, $Height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $canvas = [Drawing.Graphics]::FromImage($image)
    # App.ico stores PNG frames. Drawing.Icon can misread them on Windows PowerShell.
    $bytes = [IO.File]::ReadAllBytes("$root\src\LightPaste\Assets\App.ico")
    $count = [BitConverter]::ToUInt16($bytes, 4)
    $i = 0
    while ($i -lt $count -and $bytes[6 + 16 * $i] -ne $Size) { $i++ }
    if ($i -ge $count) { throw "Missing $Size px icon" }
    $length = [BitConverter]::ToInt32($bytes, 14 + 16 * $i)
    $offset = [BitConverter]::ToInt32($bytes, 18 + 16 * $i)
    $stream = [IO.MemoryStream]::new($bytes, $offset, $length, $false)
    $icon = [Drawing.Image]::FromStream($stream)
    try {
        $canvas.Clear([Drawing.Color]::White)
        $canvas.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        if ($Name -eq 'Dialog') {
            # Keep the right side clear for native installer labels and controls.
            $area = [Drawing.Rectangle]::new(0, 0, 157, $Height)
            $brush = [Drawing.Drawing2D.LinearGradientBrush]::new($area,
                [Drawing.Color]::FromArgb(241, 244, 255), [Drawing.Color]::FromArgb(212, 218, 255), 70.0)
            $line = [Drawing.Pen]::new([Drawing.Color]::FromArgb(165, 255, 255, 255), 1.5)
            try {
                $canvas.FillRectangle($brush, $area)
                $canvas.SetClip($area)
                foreach ($radius in @(56, 83, 116, 156)) {
                    $canvas.DrawEllipse($line, 78 - $radius, 134 - $radius, 2 * $radius, 2 * $radius)
                }
                $canvas.FillEllipse([Drawing.Brushes]::MediumSlateBlue, 16, 68, 12, 12)
                $canvas.FillEllipse([Drawing.Brushes]::LightSeaGreen, 115, 201, 10, 10)
                $canvas.DrawImageUnscaled($icon, 46, 102)
            } finally {
                $line.Dispose()
                $brush.Dispose()
            }
        } else {
            $canvas.DrawImageUnscaled($icon, 444, 13)
        }
        $image.Save("$out\$Name.bmp", [Drawing.Imaging.ImageFormat]::Bmp)
    } finally {
        $icon.Dispose()
        $stream.Dispose()
        $canvas.Dispose()
        $image.Dispose()
    }
}

New-InstallerImage 'Dialog' 312 64
New-InstallerImage 'Banner' 58 32

function ConvertTo-RtfText([string]$Text) {
    $escaped = $Text.Replace('\', '\\').Replace('{', '\{').Replace('}', '\}')
    $escaped = $escaped -replace '\r?\n', '\par '
    return [regex]::Replace($escaped, '[^\x00-\x7f]', {
        param($match)
        $code = [int][char]$match.Value
        if ($code -gt 32767) { $code -= 65536 }
        return "\u$($code)?"
    })
}

$intro = ConvertTo-RtfText "轻贴 $Version  ·  Windows x64"
$details = ConvertTo-RtfText "仅为当前用户安装，在桌面和开始菜单添加快捷方式。请先退出轻贴，在下一步选择有写入权限的安装目录。"
$license = ConvertTo-RtfText (Get-Content -Raw -Encoding UTF8 -LiteralPath "$root\LICENSE")
$rtf = "{\rtf1\ansi\deff0\uc1{\fonttbl{\f0\fnil Microsoft YaHei UI;}{\f1\fswiss Segoe UI;}}" +
       "\f0\fs20\b $intro\b0\par\fs18 $details\par\par\f1\fs18 $license}"
Set-Content -LiteralPath "$out\License.rtf" -Value $rtf -Encoding ASCII
