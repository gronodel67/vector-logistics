[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PlayerDirectory,
    [Parameter(Mandatory)][string]$WixDirectory,
    [Parameter(Mandatory)][string]$LicenseRtf,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$player = (Resolve-Path -LiteralPath $PlayerDirectory).Path
$wix = (Resolve-Path -LiteralPath $WixDirectory).Path
$license = (Resolve-Path -LiteralPath $LicenseRtf).Path
if (![IO.File]::ReadAllText($license).StartsWith('{\rtf')) { throw 'LicenseRtf must be an RTF document.' }
$manifest = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $player 'BuildManifest.json') | ConvertFrom-Json
if ($manifest.target -ne 'StandaloneWindows64' -or $manifest.buildId -notmatch '^[A-Za-z0-9._-]{1,90}$') {
    throw 'A Windows x64 Player with a valid build manifest is required.'
}
$root = Split-Path $PSScriptRoot -Parent
$art = Join-Path $root 'Assets/VectorLogistics/UI/AppIcon'
$output = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$destination = Join-Path $output "vector-logistics-$($manifest.buildId)-windows-x64.msi"
if (Test-Path -LiteralPath $destination) { throw "Installer already exists at $destination" }
$work = (New-Item -ItemType Directory -Path (Join-Path $output ('msi-work-' + [Guid]::NewGuid().ToString('N')))).FullName

function Invoke-WixTool([string]$Tool, [string[]]$Arguments) {
    & (Join-Path $wix "$Tool.exe") @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Tool failed with code $LASTEXITCODE" }
}

function Write-InstallerArtwork([string]$File, [bool]$Banner) {
    $height = if ($Banner) { 58 } else { 312 }
    $bitmap = [Drawing.Bitmap]::new(493, $height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $icon = [Drawing.Image]::FromFile((Join-Path $art 'vector-logistics-256.png'))
    $navy = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(20, 33, 43))
    $track = [Drawing.Pen]::new([Drawing.Color]::FromArgb(68, 107, 120), 2)
    $signal = [Drawing.Pen]::new([Drawing.Color]::FromArgb(66, 191, 193), 3)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.Clear([Drawing.Color]::FromArgb(249, 250, 249))
        if ($Banner) {
            $graphics.FillRectangle($navy, 357, 0, 136, 58)
            $graphics.DrawLine($track, 357, 54, 407, 4)
            $graphics.DrawLine($signal, 357, 57, 423, 0)
            $graphics.DrawImage($icon, [Drawing.Rectangle]::new(431, 6, 46, 46))
        } else {
            $graphics.FillRectangle($navy, 0, 0, 164, 312)
            for ($line = 0; $line -lt 8; $line++) {
                $offset = $line * 20
                $graphics.DrawLine($track, 0, 308 - $offset, 164, 194 - $offset)
            }
            $graphics.DrawLine($signal, 0, 282, 164, 168)
            $graphics.DrawImage($icon, [Drawing.Rectangle]::new(33, 53, 98, 98))
        }
        $bitmap.Save($File, [Drawing.Imaging.ImageFormat]::Bmp)
    } finally {
        $icon.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
        $navy.Dispose()
        $track.Dispose()
        $signal.Dispose()
    }
}

$data = (New-Item -ItemType Directory -Path (Join-Path $work 'data')).FullName
Get-ChildItem -LiteralPath $player | Where-Object Name -ne 'VectorLogistics.exe' | Copy-Item -Destination $data -Recurse
$banner = Join-Path $work 'banner.bmp'
$dialog = Join-Path $work 'dialog.bmp'
$harvest = Join-Path $work 'GameData.wxs'
Write-InstallerArtwork $banner $true
Write-InstallerArtwork $dialog $false
Invoke-WixTool 'heat' @('dir', $data, '-nologo', '-ag', '-scom', '-sreg', '-srd', '-cg', 'GameData', '-dr', 'INSTALLFOLDER', '-var', 'var.PlayerData', '-out', $harvest)

$definitions = @("-dProductVersion=$Version", "-dGameIcon=$(Join-Path $art 'vector-logistics.ico')", "-dPlayerRoot=$player", "-dPlayerData=$data", "-dBanner=$banner", "-dDialog=$dialog", "-dLicense=$license")
Invoke-WixTool 'candle' (@('-nologo', '-arch', 'x64', '-out', ($work + '\'), (Join-Path $PSScriptRoot 'windows-installer/VectorLogistics.wxs'), $harvest) + $definitions)
$installer = Join-Path $work 'VectorLogistics.msi'
Invoke-WixTool 'light' @('-nologo', '-ext', 'WixUIExtension', '-ext', 'WixUtilExtension', '-cultures:en-us', '-out', $installer, (Join-Path $work 'VectorLogistics.wixobj'), (Join-Path $work 'GameData.wixobj'))
Move-Item -LiteralPath $installer -Destination $destination
Get-FileHash -LiteralPath $destination -Algorithm SHA256
