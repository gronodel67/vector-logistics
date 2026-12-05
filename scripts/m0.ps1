[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Replay','Benchmark','Package')][string]$Action='Validate',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [string]$TestFilter='',
    [ValidateSet('win','deadline','insolvency','parity','endurance')][string]$Scenario='win',
    [ValidateSet('Low','Medium')][string]$Profile='Low',
    [ValidateSet('nominal','synthetic','interaction','security')][string]$Workload='nominal',
    [ValidateSet(1,2,4)][int]$Speed=1,
    [switch]$Fast,[switch]$Quick
)
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$outputRoot=Join-Path $projectRoot 'out/M0'
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
$runId=(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ')+'-'+$Action.ToLowerInvariant()
$reportRoot=Join-Path $outputRoot ('evidence/'+$runId)
[IO.Directory]::CreateDirectory($reportRoot) | Out-Null
function Invoke-CheckedProcess([string]$Executable,[string[]]$Arguments,[bool]$Visible=$false) {
    $escaped=@($Arguments | ForEach-Object { if($_.Contains('"')) { throw 'Quotes are not permitted in CLI argument values.' }; if($_ -match '\s') {'"'+$_+'"'} else {$_} })
    $process=Start-Process -FilePath $Executable -ArgumentList $escaped -WorkingDirectory $projectRoot -WindowStyle $(if($Visible){'Normal'}else{'Hidden'}) -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0){throw "Process failed with exit $($process.ExitCode). Evidence: $reportRoot"}
}
try {
    if($Action -eq 'Package') {
        Invoke-CheckedProcess (Get-Command python).Source @((Join-Path $PSScriptRoot 'package-m0.py'))
        Copy-Item -LiteralPath (Join-Path $outputRoot 'checksums.sha256') -Destination (Join-Path $reportRoot 'archive-checksums.txt')
        Write-Output "Artifacts packaged. Evidence: $reportRoot"
        exit 0
    }
    if($Action -in @('Replay','Benchmark')) {
        $platform=$Target.ToLowerInvariant()
        $player=Join-Path $outputRoot ($platform+'/player/'+$(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'}))
        if(!(Test-Path -LiteralPath $player)){throw "Build $Target first."}
        $playerArgs=@($(if($Target -eq 'Windows'){'-force-d3d11'}else{'-force-glcore'}),'-screen-fullscreen','0',"--m0-output=$reportRoot",'-logFile',(Join-Path $reportRoot 'player.log'))
        if($Action -eq 'Replay'){$playerArgs+="--m0-replay=$Scenario"}else{$playerArgs+=@("--m0-benchmark=$Workload","--m0-profile=$Profile","--m0-speed=$Speed")}
        if($Fast){$playerArgs+='--m0-fast'};if($Quick){$playerArgs+='--m0-quick'}
        if($env:OS -eq 'Windows_NT' -and $Target -eq 'Linux'){
            $linuxPlayer=(& wsl.exe --exec wslpath -a -u ($player.Replace('\','/'))).Trim()
            $linuxReport=(& wsl.exe --exec wslpath -a -u ($reportRoot.Replace('\','/'))).Trim()
            $linuxArgs=@('--exec','env','SDL_VIDEODRIVER=x11',$linuxPlayer)+@($playerArgs | ForEach-Object {$_.Replace($reportRoot,$linuxReport).Replace('\','/')})
            Invoke-CheckedProcess (Get-Command wsl.exe).Source $linuxArgs
        }else{Invoke-CheckedProcess $player $playerArgs}
        $expected=if($Action -eq 'Replay'){if($Scenario -eq 'parity'){'parity-comparison.json'}else{'result.json'}}else{if($Workload -eq 'synthetic'){'synthetic.json'}elseif($Workload -eq 'interaction'){'input-io-timing.json'}elseif($Workload -eq 'security'){'save-faults.json'}else{'performance.json'}}
        if(!(Test-Path -LiteralPath (Join-Path $reportRoot $expected))){throw 'Player exited without the expected evidence file.'}
        Write-Output "Completed. Evidence: $reportRoot"
        exit 0
    }
    if([string]::IsNullOrWhiteSpace($env:UNITY_EDITOR) -or !(Test-Path -LiteralPath $env:UNITY_EDITOR -PathType Leaf)){throw 'Set UNITY_EDITOR to the installed, pinned Unity editor executable.'}
    $editorLock=[IO.File]::Open((Join-Path $outputRoot '.m0-cli.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    try {
        $unityLock=Join-Path $projectRoot 'Temp/UnityLockfile'
        if(Test-Path -LiteralPath $unityLock){try{$check=[IO.File]::Open($unityLock,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$check.Dispose()}catch{throw 'An editor is already using this project. Close it before running M0 CLI.'}}
        $editorArgs=@('-batchmode','-projectPath',$projectRoot,'-logFile',(Join-Path $reportRoot 'editor.log'))
        if($Action -eq 'Test'){$xml=Join-Path $reportRoot ($Suite+'.xml');$editorArgs+=@('-runTests','-testPlatform',$Suite,'-assemblyNames',('VectorLogistics.'+$(if($Suite -eq 'EditMode'){'EditModeTests'}else{'PlayModeTests'})),'-testResults',$xml);if($TestFilter){$editorArgs+=@('-testFilter',$TestFilter)}}
        else {$method=if($Action -eq 'Validate'){'VectorLogistics.Editor.ContentBuilder.Validate'}else{'VectorLogistics.Editor.BuildCli.Build'+$Target};$editorArgs+=@('-quit','-buildTarget',$(if($Target -eq 'Windows'){'StandaloneWindows64'}else{'StandaloneLinux64'}),'-executeMethod',$method)}
        Invoke-CheckedProcess $env:UNITY_EDITOR $editorArgs
        if($Action -eq 'Test'){
            if(!(Test-Path -LiteralPath $xml)){throw 'Test process did not write XML.'}
            [xml]$results=Get-Content -Raw -LiteralPath $xml
            $root=$results.DocumentElement
            if([int]$root.total -le 0 -or [int]$root.failed -gt 0 -or $root.result -notin @('Passed','Success')){throw 'Tests failed or zero tests were executed.'}
        }
        if($Action -eq 'Build'){$manifest=Join-Path $outputRoot ($Target.ToLowerInvariant()+'/player/BuildManifest.json');if(!(Test-Path -LiteralPath $manifest) -or (Get-Item -LiteralPath $manifest).Length -eq 0){throw 'Build manifest is missing or empty.'}}
    } finally {$editorLock.Dispose()}
    Write-Output "Completed. Evidence: $reportRoot"
} catch { Write-Error $_; exit 1 }
