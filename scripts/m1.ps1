[CmdletBinding()]
param(
    [ValidateSet('Build','Test','Replay','Load','Visual','Clearance','ClearanceLoad','Parity','SaveAudit','Package')][string]$Action='Test',
    [ValidateSet('Windows','Linux')][string]$Target='Windows',
    [ValidateSet('EditMode','PlayMode')][string]$Suite='EditMode',
    [switch]$Fast
)
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $projectRoot
if($Action -eq 'Test'){ & "$PSScriptRoot/m0.ps1" -Action Test -Suite $Suite; exit $LASTEXITCODE }
if($Action -eq 'Package'){ & python "$PSScriptRoot/package-m1.py"; exit $LASTEXITCODE }
$directory=Join-Path $projectRoot ('out/M1/evidence/'+(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ')+'-'+$Action.ToLowerInvariant()+'-'+$Target.ToLowerInvariant())
[IO.Directory]::CreateDirectory($directory)|Out-Null
function Invoke-Run([string]$Executable,[string[]]$Arguments){
    $quoted=@($Arguments|ForEach-Object{if($_.Contains('"')){throw 'Quotes are not allowed in arguments'};if($_ -match '\s'){'"'+$_+'"'}else{$_}})
    $process=Start-Process -FilePath $Executable -ArgumentList $quoted -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0){throw "Exit $($process.ExitCode). Evidence $directory"}
}
if($Action -eq 'Build'){
    if(!$env:UNITY_EDITOR -or !(Test-Path -LiteralPath $env:UNITY_EDITOR)){throw 'Set UNITY_EDITOR to Unity 2022.3.62f3'}
    [IO.Directory]::CreateDirectory((Join-Path $projectRoot 'out/M0'))|Out-Null
    $lock=[IO.File]::Open((Join-Path $projectRoot 'out/M0/.m0-cli.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    try{
        $unityLock=Join-Path $projectRoot 'Temp/UnityLockfile'
        if(Test-Path -LiteralPath $unityLock){try{$probe=[IO.File]::Open($unityLock,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$probe.Dispose()}catch{throw 'An editor is using this project'}}
        Invoke-Run $env:UNITY_EDITOR @('-batchmode','-quit','-projectPath',$projectRoot,'-buildTarget',$(if($Target -eq 'Windows'){'StandaloneWindows64'}else{'StandaloneLinux64'}),'-executeMethod',('VectorLogistics.Editor.FreightBuildCli.'+$Target),'-logFile',(Join-Path $directory 'editor.log'))
        $manifest=Join-Path $projectRoot ('out/M1/'+$Target.ToLowerInvariant()+'/player/BuildManifest.json')
        if(!(Test-Path -LiteralPath $manifest) -or (Get-Item -LiteralPath $manifest).Length -eq 0){throw 'Missing manifest'}
    }finally{$lock.Dispose()}
}else{
    $player=Join-Path $projectRoot ('out/M1/'+$Target.ToLowerInvariant()+'/player/'+$(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'}))
    if(!(Test-Path -LiteralPath $player)){throw 'Build the Player first'}
    $mode=switch($Action){Replay{'--m1-demo'}Load{'--m1-load'}Visual{'--m1-visual'}Clearance{'--m1-clearance'}ClearanceLoad{'--m1-clearance'}Parity{'--m1-parity'}SaveAudit{'--m1-io'}}
    $arguments=@($(if($Target -eq 'Windows'){'-force-d3d11'}else{'-force-glcore'}),'-screen-fullscreen','0',$mode,('--m1-output='+$directory),'-logFile',(Join-Path $directory 'player.log'))
    if($Fast){$arguments+='--m1-fast'}
    if($Action -eq 'ClearanceLoad'){$arguments+='--m1-load'}
    if($Target -eq 'Linux' -and $env:OS -eq 'Windows_NT'){
        $linuxPlayer=(& wsl --exec wslpath -a -u ($player.Replace('\','/'))).Trim()
        $linuxOutput=(& wsl --exec wslpath -a -u ($directory.Replace('\','/'))).Trim()
        Invoke-Run (Get-Command wsl).Source (@('--exec','env','SDL_VIDEODRIVER=x11',$linuxPlayer)+@($arguments|ForEach-Object{$_.Replace($directory,$linuxOutput).Replace('\','/')}))
    }else{Invoke-Run $player $arguments}
    $result=Join-Path $directory $(if($Action -eq 'Visual'){'visual.json'}elseif($Action -in @('Clearance','ClearanceLoad')){'clearance.json'}elseif($Action -eq 'Parity'){'parity.json'}elseif($Action -eq 'SaveAudit'){'io.json'}else{'result.json'})
    if(!(Test-Path -LiteralPath $result)){throw 'Player produced no report'}
    $report=Get-Content -Raw -LiteralPath $result|ConvertFrom-Json
    if(!$report.passed){throw "Audit failed. Evidence $directory"}
    if($Action -eq 'Parity' -and ($report.completed -ne 10 -or $report.runs.Count -ne 10)){throw 'Parity audit has incomplete seed coverage'}
    if($Action -eq 'Load' -and ($report.ticks -ne 18000 -or $report.agents.Count -ne 70)){throw 'Load audit has an incomplete horizon or agent count'}
}
Write-Output "Completed. Evidence $directory"
