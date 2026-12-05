[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PlayerDirectory,
    [Parameter(Mandatory)][string]$BuildToolsDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$SignerSha256,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$player = (Resolve-Path -LiteralPath $PlayerDirectory).Path
$tools = (Resolve-Path -LiteralPath $BuildToolsDirectory).Path
$manifest = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $player 'BuildManifest.json') | ConvertFrom-Json
if ($manifest.target -ne 'Android' -or $manifest.backend -ne 'IL2CPP' -or $manifest.buildId -notmatch '^[A-Za-z0-9._-]{1,90}$') {
    throw 'An Android IL2CPP Player with a valid build manifest is required.'
}
$apk = Join-Path $player 'VectorLogistics.apk'
$metadata = & (Join-Path $tools 'aapt.exe') dump badging $apk
$nativeCode = $metadata | Where-Object { $_ -like 'native-code:*' }
if ($LASTEXITCODE -ne 0 -or $nativeCode -notmatch "'arm64-v8a'" -or $nativeCode -notmatch "'x86_64'") {
    throw 'The Android package must include ARM64 and x86-64 native code.'
}
$signature = & (Join-Path $tools 'apksigner.bat') verify --verbose --print-certs $apk
if ($LASTEXITCODE -ne 0 -or $signature -notcontains "Signer #1 certificate SHA-256 digest: $SignerSha256") {
    throw 'The APK signature does not match the staging signing certificate.'
}
$signature

$output = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$destination = Join-Path $output "vector-logistics-$($manifest.buildId)-android.apk"
if (Test-Path -LiteralPath $destination) { throw "Signed APK already exists at $destination" }
$temporary = Join-Path $output ('vl-sign-' + [Guid]::NewGuid().ToString('N') + '.apk')
try {
    Copy-Item -LiteralPath $apk -Destination $temporary
    if ((Get-FileHash $apk).Hash -ne (Get-FileHash $temporary).Hash) { throw 'APK copy differs from the verified Player.' }
    Move-Item -LiteralPath $temporary -Destination $destination
    Get-FileHash -LiteralPath $destination -Algorithm SHA256
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
}
