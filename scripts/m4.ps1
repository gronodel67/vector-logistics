[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Map','Replay','Playback','SaveAudit','Visual','Clearance','Benchmark','Load','Soak','Package')][string]$Action='Validate',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [ValidateSet('Easy','Normal','Hard')][string]$Difficulty='Normal',
    [ValidateSet(1,2,4)][int]$Speed=1,
    [string]$TestFilter='',
    [uint32]$Seed=20261101,
    [string]$Recording='',
    [string]$CompatibilityDirectory='',
    [string]$Preset='',
    [ValidateRange(0,1800)][int]$DrainSeconds=0,
    [switch]$Fast,[switch]$Checkpoints,[switch]$ClockVariant,[switch]$Mixed,[switch]$Medium,[switch]$Quick,[switch]$FullNetwork,[switch]$Strike
)
& (Join-Path $PSScriptRoot 'm3.ps1') -Series M4 @PSBoundParameters
