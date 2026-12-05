[CmdletBinding()]
param(
    [ValidateSet('Validate','Build','Test','Replay','Crisis','Load','Benchmark','Soak','Visual','InputAudit','Clearance','ClearanceLoad','Parity','SaveAudit','Package')][string]$Action='Test',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [switch]$LoadScenario,
    [switch]$ClockVariant,
    [switch]$CrisisScenario,
    [switch]$MotionOnly,
    [ValidateRange(60,1800)][int]$DrainSeconds=120,
    [string]$PlayerDirectory="",
    [string]$TestFilter="",
    [switch]$Quick,
    [switch]$NavigationProfile,
    [switch]$Medium,
    [switch]$Fast
)
$ErrorActionPreference='Stop'
if($NavigationProfile -and $Action -ne 'Benchmark'){throw 'NavigationProfile requires Benchmark'}
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $projectRoot
if($Action -eq 'Test'){ & "$PSScriptRoot/m0.ps1" -Action Test -Suite $Suite -TestFilter $TestFilter; exit $LASTEXITCODE }
if($Action -eq 'Package'){ & python "$PSScriptRoot/package-m2.py"; exit $LASTEXITCODE }
$directory=Join-Path $projectRoot ('out/M2/evidence/'+(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ')+'-'+$Action.ToLowerInvariant()+'-'+$Target.ToLowerInvariant())
[IO.Directory]::CreateDirectory($directory)|Out-Null
function Invoke-Run([string]$Executable,[string[]]$Arguments){
    $quoted=@($Arguments|ForEach-Object{if($_.Contains('"')){throw 'Quotes are not allowed in arguments'};if($_ -match '\s'){'"'+$_+'"'}else{$_}})
    $process=Start-Process -FilePath $Executable -ArgumentList $quoted -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0){throw "Exit $($process.ExitCode). Evidence $directory"}
}
function Complete-StagedPlayer {
    $platformRoot=[IO.Path]::GetFullPath((Join-Path $projectRoot ('out/M2/'+$Target.ToLowerInvariant())))
    $playerRoot=[IO.Path]::GetFullPath((Join-Path $platformRoot 'player'))
    $editorLog=Get-Content -Raw -LiteralPath (Join-Path $directory 'editor.log')
    if(!($editorLog -split "`n" | Where-Object { $_.Contains('IOException: Access to the path') -and $_.Contains("'"+$playerRoot+"'") })){return $false}
    $stage=Get-ChildItem -LiteralPath $platformRoot -Directory -Filter 'staging-*' | Sort-Object Name | Select-Object -Last 1
    if(!$stage){return $false}
    $manifestFile=Join-Path $stage.FullName 'BuildManifest.json';$inputsFile=Join-Path $stage.FullName 'SourceInputs.json'
    if(!(Test-Path -LiteralPath $manifestFile) -or !(Test-Path -LiteralPath $inputsFile)){return $false}
    $candidate=Get-Content -Raw -LiteralPath $manifestFile | ConvertFrom-Json
    $buildSource=Get-Content -Raw -LiteralPath (Join-Path $projectRoot 'Assets/VectorLogistics/Editor/TownBuildCli.cs')
    $expected=[regex]::Match($buildSource,'const string BuildId\s*=\s*"([^"]+)"').Groups[1].Value
    if(!$expected -or $candidate.buildId -ne $expected -or $candidate.unity -ne '2022.3.62f3' -or $candidate.sourceInputsSha256 -ne (Get-FileHash -LiteralPath $inputsFile -Algorithm SHA256).Hash.ToLowerInvariant()){return $false}
    $executable=if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'}
    if(!(Test-Path -LiteralPath (Join-Path $stage.FullName $executable))){return $false}
    foreach($running in Get-Process -Name VectorLogistics -ErrorAction SilentlyContinue){try{if($running.MainModule.FileName.StartsWith($playerRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Player is still running'}}catch [System.ComponentModel.Win32Exception]{throw 'Cannot verify Player process'}}
    if($Target -eq 'Linux' -and $env:OS -eq 'Windows_NT'){
        $linuxPath=(& wsl --exec wslpath -a -u ((Join-Path $playerRoot $executable).Replace('\','/'))).Trim()
        $runningLinux=@(& wsl --exec pgrep -af -- $linuxPath)
        if($runningLinux.Count -gt 0){throw 'Linux Player is still running'}
    }
    $previous=[IO.Path]::GetFullPath((Join-Path $platformRoot ('previous-'+(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ'))))
    foreach($path in @($playerRoot,$stage.FullName,$previous)){if(!$path.StartsWith($platformRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Player promotion escaped its workspace'}}
    # Mono can retain a directory handle until the editor exits. Native
    # PowerShell completes only this verified, successfully built staging.
    if(Test-Path -LiteralPath $playerRoot){Move-Item -LiteralPath $playerRoot -Destination $previous}
    Move-Item -LiteralPath $stage.FullName -Destination $playerRoot
    @{passed=$true;buildId=$candidate.buildId;method='Native promotion after editor exit; original rename failure retained'} | ConvertTo-Json | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $directory 'promotion.json')
    return $true
}
if($Action -in @('Build','Validate')){
    if(!$env:UNITY_EDITOR -or !(Test-Path -LiteralPath $env:UNITY_EDITOR)){throw 'Set UNITY_EDITOR to Unity 2022.3.62f3'}
    [IO.Directory]::CreateDirectory((Join-Path $projectRoot 'out/M0'))|Out-Null
    $lock=[IO.File]::Open((Join-Path $projectRoot 'out/M0/.m0-cli.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    try{
        $unityLock=Join-Path $projectRoot 'Temp/UnityLockfile'
        if(Test-Path -LiteralPath $unityLock){try{$probe=[IO.File]::Open($unityLock,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$probe.Dispose()}catch{throw 'An editor is using this project'}}
        if($Action -eq 'Build'){
            $currentPlayer=[IO.Path]::GetFullPath((Join-Path $projectRoot ('out/M2/'+$Target.ToLowerInvariant()+'/player')))
            if($Target -eq 'Windows'){
                foreach($running in Get-Process -Name VectorLogistics -ErrorAction SilentlyContinue){
                    if($running.MainModule.FileName.StartsWith($currentPlayer+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'The target Player is running; use its isolated copy or wait for completion'}
                }
            }elseif($env:OS -eq 'Windows_NT'){
                $linuxExecutable=(& wsl --exec wslpath -a -u ((Join-Path $currentPlayer 'VectorLogistics.x86_64').Replace('\','/'))).Trim()
                if(@(& wsl --exec pgrep -af -- $linuxExecutable).Count -gt 0){throw 'The target Linux Player is running; use its isolated copy or wait for completion'}
            }
        }
        try{Invoke-Run $env:UNITY_EDITOR @('-batchmode','-quit','-projectPath',$projectRoot,'-buildTarget',$(if($Target -eq 'Windows'){'StandaloneWindows64'}else{'StandaloneLinux64'}),'-executeMethod',('VectorLogistics.Editor.TownBuildCli.'+$(if($Action -eq 'Validate'){'Validate'}else{$Target})),'-logFile',(Join-Path $directory 'editor.log'))}
        catch{if($Action -ne 'Build' -or !(Complete-StagedPlayer)){throw}}
        $manifest=Join-Path $projectRoot ('out/M2/'+$Target.ToLowerInvariant()+'/player/BuildManifest.json')
        if($Action -eq 'Build' -and (!(Test-Path -LiteralPath $manifest) -or (Get-Item -LiteralPath $manifest).Length -eq 0)){throw 'Missing manifest'}
        if($Action -eq 'Build'){foreach($name in @('BuildManifest.json','SourceInputs.json')){Copy-Item -LiteralPath (Join-Path (Split-Path $manifest) $name) -Destination (Join-Path $directory $name)}}
    }finally{$lock.Dispose()}
}else{
    $player=Join-Path $projectRoot ('out/M2/'+$Target.ToLowerInvariant()+'/player/'+$(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'}))
    if($PlayerDirectory){$player=Join-Path ([IO.Path]::GetFullPath($PlayerDirectory)) $(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'})}
    if(!(Test-Path -LiteralPath $player)){throw 'Build the Player first'}
    if($Action -eq 'Soak'){
        $runtime=Join-Path $directory 'runtime';[IO.Directory]::CreateDirectory($runtime)|Out-Null
        Copy-Item -LiteralPath (Split-Path $player) -Destination $runtime -Recurse
        $player=Join-Path $runtime ('player/'+$(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'}))
    }
    foreach($name in @('BuildManifest.json','SourceInputs.json')){Copy-Item -LiteralPath (Join-Path (Split-Path $player) $name) -Destination (Join-Path $directory $name)}
    $mode=switch($Action){Replay{'--m2-demo'}Crisis{'--m2-crisis'}Benchmark{'--m2-benchmark'}Soak{'--m2-soak'}Load{'--m2-load'}Visual{'--m2-visual'}InputAudit{'--m2-input'}Clearance{'--m2-clearance'}ClearanceLoad{'--m2-clearance'}Parity{'--m2-parity'}SaveAudit{'--m2-io'}}
    $arguments=@($(if($Target -eq 'Windows'){'-force-d3d11'}else{'-force-glcore'}),'-screen-fullscreen','0',$mode,('--m2-output='+$directory),'-logFile',(Join-Path $directory 'player.log'))
    if($Fast){$arguments+='--m2-fast'}
    if($Quick){$arguments+='--m2-quick'}
    if($NavigationProfile){$arguments+='--m2-navigation-profile'}
    if($Medium){$arguments+='--m2-medium'}
    if($ClockVariant){$arguments+='--m2-clock-variant'}
    if($CrisisScenario){$arguments+='--m2-crisis'}
    if($PSBoundParameters.ContainsKey("DrainSeconds")){if($Action -notin @("Clearance","ClearanceLoad")){throw "DrainSeconds requires Clearance or ClearanceLoad"};$arguments+=("--m2-drain-seconds="+$DrainSeconds)}
    if($MotionOnly){if($Action -notin @('Clearance','ClearanceLoad')){throw 'MotionOnly requires Clearance or ClearanceLoad'};$arguments+='--m2-motion-only'}
    if($Action -eq 'ClearanceLoad' -or $LoadScenario){$arguments+='--m2-load'}
    if($Target -eq 'Linux' -and $env:OS -eq 'Windows_NT'){
        $linuxPlayer=(& wsl --exec wslpath -a -u ($player.Replace('\','/'))).Trim()
        $linuxOutput=(& wsl --exec wslpath -a -u ($directory.Replace('\','/'))).Trim()
        Invoke-Run (Get-Command wsl).Source (@('--exec','env','SDL_VIDEODRIVER=x11',$linuxPlayer)+@($arguments|ForEach-Object{$_.Replace($directory,$linuxOutput).Replace('\','/')}))
    }else{Invoke-Run $player $arguments}
    $result=Join-Path $directory $(if($Action -eq 'Visual'){'visual.json'}elseif($Action -eq 'InputAudit'){'input.json'}elseif($Action -in @('Clearance','ClearanceLoad')){if($MotionOnly){'motion.json'}else{'clearance.json'}}elseif($Action -eq 'Parity'){'parity.json'}elseif($Action -eq 'SaveAudit'){'io.json'}elseif($Action -eq 'Benchmark'){'performance.json'}elseif($Action -eq 'Soak'){'soak.json'}else{'result.json'})
    if(!(Test-Path -LiteralPath $result)){throw 'Player produced no report'}
    $report=Get-Content -Raw -LiteralPath $result|ConvertFrom-Json
    if(!$report.passed){throw "Audit failed. Evidence $directory"}
    if($Action -eq 'Parity' -and ($report.completed -ne 10 -or $report.runs.Count -ne 10)){throw 'Parity audit has incomplete seed coverage'}
    if($Action -eq 'Load' -and ($report.ticks -ne 18310 -or $report.agents.Count -ne 70 -or $report.initialWorkers -ne 300 -or $report.initialResidents -ne 1000)){throw 'Load audit has an incomplete horizon or agent count'}
}
Write-Output "Completed. Evidence $directory"
