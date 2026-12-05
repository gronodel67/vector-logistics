param([Parameter(Mandatory)][string]$WindowsReport,[Parameter(Mandatory)][string]$LinuxReport,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
& python (Join-Path $PSScriptRoot 'compare-m0-parity.py') $WindowsReport $LinuxReport --output $Output
exit $LASTEXITCODE
