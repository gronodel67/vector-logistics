[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Map','Replay','Playback','RivalAudit','RivalPlayback','SaveAudit','Visual','Clearance','Benchmark','Load','Soak','Package')]
    [string]$Action='Validate',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [ValidateSet('Easy','Normal','Hard')][string]$Difficulty='Normal',
    [ValidateSet(1,2,4)][int]$Speed=1,
    [uint32]$Seed=20261101,
    [string]$TestFilter='', [string]$Recording='', [string]$PlayerInput='', [string]$CompatibilityDirectory='', [string]$Preset='',
    [ValidateRange(0,1800)][int]$DrainSeconds=0,
    [switch]$Fast,[switch]$Checkpoints,[switch]$ClockVariant,[switch]$Mixed,[switch]$Medium,[switch]$Quick,
    [switch]$FullNetwork,[switch]$Strike,[switch]$Verify,[switch]$Solo,[switch]$Release,[switch]$Parity
)
& (Join-Path $PSScriptRoot 'm3.ps1') -Series M6 @PSBoundParameters
