[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Map','Replay','Playback','SaveAudit','Visual','Clearance','Benchmark','Load','Soak','Package','RivalAudit','RivalPlayback')][string]$Action='Validate',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [ValidateSet('Easy','Normal','Hard')][string]$Difficulty='Normal',
    [ValidateSet(1,2,4)][int]$Speed=1,
    [string]$TestFilter='',
    [uint32]$Seed=20261101,
    [string]$Recording='',
    [string]$PlayerInput='',
    [string]$CompatibilityDirectory='',
    [string]$Preset='',
    [ValidateSet('M3','M4','M5','M6')][string]$Series='M3',
    [ValidateRange(0,1800)][int]$DrainSeconds=0,
    [switch]$Fast,[switch]$Checkpoints,[switch]$ClockVariant,[switch]$Mixed,[switch]$Medium,[switch]$Quick,[switch]$FullNetwork,[switch]$Strike,
    [switch]$Verify,[switch]$Solo,[switch]$Release,[switch]$Parity
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $root
$platform=$Target.ToLowerInvariant()
$explicitPreset=$PSBoundParameters.ContainsKey('Preset')
if(!$Preset){$Preset=if($Series -eq 'M3'){'m3-normal-v1'}else{'m4-normal-v1'}}
$editorCli=switch($Series){'M6'{'VectorLogistics.Editor.ReleaseBuildCli.'};'M5'{'VectorLogistics.Editor.RivalBuildCli.'};'M4'{'VectorLogistics.Editor.EventBuildCli.'};default{'VectorLogistics.Editor.IndustryBuildCli.'}}
$rivalAction=$Action -in @('RivalAudit','RivalPlayback')
if($rivalAction -and $Series -notin @('M5','M6')){throw 'Rival actions require M5 or M6'}
if($Parity -and ($Series -ne 'M6' -or $Action -ne 'RivalAudit')){throw '-Parity applies to M6 RivalAudit'}
$evidence=Join-Path $root (('out/'+$Series+'/evidence/')+(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ')+'-'+$Action.ToLowerInvariant()+'-'+$platform)
[IO.Directory]::CreateDirectory($evidence)|Out-Null
function Run([string]$executable,[string[]]$arguments) {
    $quoted=@($arguments|ForEach-Object{
        if($_.Contains('"')){throw 'Quotes are not allowed in CLI argument values'}
        if($_ -match '\s'){'"'+$_+'"'}else{$_}
    })
    $process=Start-Process -FilePath $executable -ArgumentList $quoted -WorkingDirectory $root -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0){throw "Exit $($process.ExitCode). Evidence $evidence"}
}
function LinuxPath([string]$path) {
    $converted=(& wsl.exe --exec wslpath -a -u ($path.Replace([char]92,[char]47)))
    if($LASTEXITCODE -ne 0){throw "WSL path unavailable: $path"}
    $converted.Trim()
}
if($Release -and ($Series -ne 'M6' -or $Action -ne 'Build')){throw '-Release applies to M6 Build'}
$branch=if($Release){'release/'}else{''}
$playerRoot=Join-Path $root ('out/'+$Series+'/'+$branch+$platform+'/player')
$player=Join-Path $playerRoot $(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'})
if($Action -eq 'Package'){
    if($Series -eq 'M6'){Run (Get-Command python).Source @((Join-Path $PSScriptRoot 'package-m6.py'))}
    else{Run (Get-Command python).Source @((Join-Path $PSScriptRoot 'package-m2.py'),'--series',$Series)}
    Copy-Item -LiteralPath (Join-Path $root ('out/'+$Series+'/checksums.sha256')) -Destination $evidence
    if($Series -eq 'M6'){Copy-Item -LiteralPath (Join-Path $root 'out/M6/Packages.json') -Destination $evidence}
}elseif($Action -in @('Build','Test','Validate')){
    if(!$env:UNITY_EDITOR -or !(Test-Path -LiteralPath $env:UNITY_EDITOR)){throw 'Set UNITY_EDITOR to the pinned Unity 2022.3.62f3 editor'}
    [IO.Directory]::CreateDirectory((Join-Path $root 'out/M0'))|Out-Null
    $lock=[IO.File]::Open((Join-Path $root 'out/M0/.m0-cli.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    try{
        $unityLock=Join-Path $root 'Temp/UnityLockfile'
        if(Test-Path -LiteralPath $unityLock){try{$probe=[IO.File]::Open($unityLock,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$probe.Dispose()}catch{throw 'An editor is using this project'}}
        $arguments=@('-batchmode','-projectPath',$root,'-logFile',(Join-Path $evidence 'editor.log'))
        if($Action -eq 'Test'){
            $xml=Join-Path $evidence ($Suite+'.xml')
            $arguments+=@('-runTests','-testPlatform',$Suite,'-assemblyNames',('VectorLogistics.'+$Suite+'Tests'),'-testResults',$xml)
            if($Suite -eq 'EditMode'){$arguments+='-nographics'}
            if($TestFilter){$arguments+=@('-testFilter',$TestFilter)}
        }else{
            if($Action -eq 'Build' -and (Test-Path -LiteralPath $player)){
                if($Target -eq 'Windows'){
                    if(@(Get-Process VectorLogistics -ErrorAction SilentlyContinue|Where-Object {$_.Path -eq $player}).Count){throw 'The target Player is running'}
                }else{
                    $linuxPlayer=LinuxPath $player
                    if(@(& wsl.exe --exec pgrep -af -- $linuxPlayer).Count){throw 'The target Player is running in WSL'}
                }
            }
            $method=if($Action -eq 'Build'){$Target}else{'Validate'}
            $arguments+=@('-quit','-nographics','-buildTarget',$(if($Target -eq 'Windows'){'StandaloneWindows64'}else{'StandaloneLinux64'}),
                '-executeMethod',($editorCli+$method))
            if($Release){$arguments+='--m6-release'}
        }
        Run $env:UNITY_EDITOR $arguments
        if($Action -eq 'Test'){
            [xml]$results=Get-Content -Raw -LiteralPath $xml
            if([int]$results.DocumentElement.total -lt 1 -or [int]$results.DocumentElement.failed -ne 0){throw 'Tests failed or none ran'}
        }elseif($Action -eq 'Build'){
            foreach($name in @('BuildManifest.json','SourceInputs.json')){
                Copy-Item -LiteralPath (Join-Path $playerRoot $name) -Destination $evidence
            }
        }
    }finally{$lock.Dispose()}
}else{
    if(!(Test-Path -LiteralPath $player)){throw "Build $Target first"}
    foreach($name in @('BuildManifest.json','SourceInputs.json')){
        Copy-Item -LiteralPath (Join-Path $playerRoot $name) -Destination $evidence
    }
    $output=$evidence
    $log=Join-Path $evidence 'player.log'
    $nativeOutput=$null
    if($Target -eq 'Linux'){
        $player=LinuxPath $player
        $output=LinuxPath $output
        if($Action -eq 'RivalAudit' -and $Checkpoints){
            # Keep repeated atomic replacement on the Linux filesystem.
            $nativeOutput=(& wsl.exe --exec mktemp -d /tmp/vl-m5-audit-XXXXXXXX)
            if($LASTEXITCODE -ne 0 -or !$nativeOutput){throw 'Cannot create Linux checkpoint directory'}
            $nativeOutput=$nativeOutput.Trim()
            $output=$nativeOutput
        }
        $log=$output+'/player.log'
    }
    $arguments=@($(if($Target -eq 'Windows'){'-force-d3d11'}else{'-force-glcore'}),'-screen-fullscreen','0','-logFile',$log)
    if($rivalAction){
        $arguments+=@("--m5-output=$output",'-batchmode','-nographics')
    }else{
        $arguments+="--m3-output=$output"
        if($Series -ne 'M3'){$arguments+='--m4'}
    }
    switch($Action){
        Map {$arguments+='--m3-map';$report='map.json'}
        SaveAudit {$arguments+='--m3-io';$report='io.json'}
        Visual {
            $arguments+='--m3-visual';$report='visual.json'
            if($Series -in @('M5','M6')){$arguments+=@('--m5-visual',"--m5-output=$output")}
            if($Series -eq 'M6'){$arguments+='--m6-visual'}
        }
        Clearance {$arguments+='--m3-clearance';$report='clearance.json'}
        Benchmark {
            $arguments+='--m3-benchmark';$report='performance.json'
            if($Series -in @('M5','M6') -and !$Solo){$arguments+=@('--m5-paired',"--m5-output=$output")}
            if($Series -eq 'M6' -and !$Solo){$arguments+='--m6-active-strategy'}
        }
        Load {$arguments+='--m3-load';$report='load.json'}
        Soak {$arguments+='--m3-soak';$report='load.json'}
        Replay {$arguments+=@('--m3-demo',"--m3-difficulty=$Difficulty","--m3-seed=$Seed");$report='result.json'}
        Playback {
            if(!(Test-Path -LiteralPath $Recording)){throw 'Provide a recorded replay file'}
            $record=(Resolve-Path -LiteralPath $Recording).Path
            if($Target -eq 'Linux'){$record=LinuxPath $record}
            $arguments+=@("--m3-playback=$record","--m3-preset=$Preset");$report='result.json'
        }
        RivalAudit {
            $arguments+=@('--m5-audit',"--m5-difficulty=$Difficulty")
            $report='result.json'
            if($PSBoundParameters.ContainsKey('Seed')){$arguments+="--m5-seed=$Seed"}
            if($PlayerInput){
                $record=(Resolve-Path -LiteralPath $PlayerInput).Path
                if($Target -eq 'Linux'){$record=LinuxPath $record}
                $arguments+="--m5-player-input=$record"
            }
            if($Checkpoints){$arguments+='--m5-checkpoints'}
            if($Verify){$arguments+='--m5-verify'}
            if($Parity){$arguments+='--m6-parity'}
        }
        RivalPlayback {
            $record=(Resolve-Path -LiteralPath $Recording).Path
            if($Target -eq 'Linux'){$record=LinuxPath $record}
            $arguments+="--m5-playback=$record";$report='result.json'
        }
    }
    if($Series -in @('M5','M6') -and !$Solo -and $Action -in @('Load','Soak')){$arguments+=@('--m5-paired',"--m5-output=$output")}
    if(!$rivalAction -and ($Fast -or $Action -in @('Map','SaveAudit','Load'))){$arguments+=@('--m3-fast','-batchmode','-nographics')}
    if(!$rivalAction -and $CompatibilityDirectory){
        $fixtures=(Resolve-Path -LiteralPath $CompatibilityDirectory).Path
        if($Target -eq 'Linux'){$fixtures=LinuxPath $fixtures}
        $arguments+="--m3-compatibility=$fixtures"
    }
    if(!$rivalAction -and $Checkpoints){$arguments+='--m3-checkpoints'}
    if($ClockVariant){$arguments+='--m3-clock-variant'}
    if($Mixed){$arguments+='--m3-mixed'}
    if($Strike){$arguments+='--m4-strike'}
    if($Action -eq 'Replay' -and $explicitPreset){$arguments+="--m3-preset=$Preset"}
    if($Action -eq 'Clearance' -and $DrainSeconds -gt 0){
        if($DrainSeconds -lt 60){throw 'Clearance drain must be between 60 and 1800 seconds'}
        $arguments+="--m2-drain-seconds=$DrainSeconds"
    }
    if($Medium){$arguments+='--m3-medium'}
    if($Quick){$arguments+='--m3-quick'}
    if($FullNetwork -and $Action -in @('Benchmark','Clearance')){$arguments+='--m3-load'}
    if(!$rivalAction){$arguments+="--m3-speed=$Speed"}
    if($Target -eq 'Linux'){
        $wsl=(Get-Command wsl.exe).Source
        try{Run $wsl (@('--exec',$player)+$arguments)}
        finally{
            if($nativeOutput){
                $destination=LinuxPath $evidence
                "$nativeOutput" | Set-Content -LiteralPath (Join-Path $evidence 'linux-workdir.txt') -Encoding Ascii
                Run $wsl @('--exec','cp','-a',($nativeOutput+'/.'),$destination)
            }
        }
    }
    else{Run $player $arguments}
    $result=Get-Content -Raw -LiteralPath (Join-Path $evidence $report)|ConvertFrom-Json
    if($result.passed -ne $true){throw "Qualification failed. Evidence $evidence"}
}
Write-Output "Evidence $evidence"
