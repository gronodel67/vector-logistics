[CmdletBinding()]
param([ValidateSet('Windows','Linux')][string]$Target='Windows')
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $projectRoot
$playerRoot=Join-Path $projectRoot ('out/M2/'+$Target.ToLowerInvariant()+'/player')
$player=Join-Path $playerRoot $(if($Target -eq 'Windows'){'VectorLogistics.exe'}else{'VectorLogistics.x86_64'})
if(!(Test-Path -LiteralPath $player)){throw 'Build the M2 Player first'}
$directory=Join-Path $projectRoot ('out/M2/evidence/'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ')+'-compatibility-'+$Target.ToLowerInvariant())
[IO.Directory]::CreateDirectory($directory)|Out-Null
foreach($name in @('BuildManifest.json','SourceInputs.json')){Copy-Item -LiteralPath (Join-Path $playerRoot $name) -Destination (Join-Path $directory $name)}
$cases=@(
    @{name='m0-win';mode='--m0-replay=win';prefix='m0';result='result.json'},
    @{name='m0-deadline';mode='--m0-replay=deadline';prefix='m0';result='result.json'},
    @{name='m0-insolvency';mode='--m0-replay=insolvency';prefix='m0';result='result.json'},
    @{name='m1-demo';mode='--m1-demo';prefix='m1';result='result.json'},
    @{name='m1-load';mode='--m1-load';prefix='m1';result='result.json'},
    @{name='m1-save';mode='--m1-io';prefix='m1';result='io.json'}
)
$results=@()
foreach($case in $cases){
    $caseDirectory=Join-Path $directory $case.name;[IO.Directory]::CreateDirectory($caseDirectory)|Out-Null
    $arguments=@($(if($Target -eq 'Windows'){'-force-d3d11'}else{'-force-glcore'}),'-screen-fullscreen','0',$case.mode,('--'+$case.prefix+'-fast'),('--'+$case.prefix+'-output='+$caseDirectory),'-logFile',(Join-Path $caseDirectory 'player.log'))
    $executable=$player
    if($Target -eq 'Linux' -and $env:OS -eq 'Windows_NT'){
        $linuxPlayer=(& wsl --exec wslpath -a -u ($player.Replace('\','/'))).Trim()
        $linuxOutput=(& wsl --exec wslpath -a -u ($caseDirectory.Replace('\','/'))).Trim()
        $arguments=@('--exec','env','SDL_VIDEODRIVER=x11',$linuxPlayer)+@($arguments|ForEach-Object{$_.Replace($caseDirectory,$linuxOutput).Replace('\','/')})
        $executable=(Get-Command wsl).Source
    }
    $quoted=@($arguments|ForEach-Object{if($_.Contains('"')){throw 'Quotes are not allowed in arguments'};if($_ -match '\s'){'"'+$_+'"'}else{$_}})
    $process=Start-Process -FilePath $executable -ArgumentList $quoted -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru;$process.WaitForExit()
    $resultPath=Join-Path $caseDirectory $case.result
    if(!(Test-Path -LiteralPath $resultPath)){throw ('Missing result: '+$case.name)}
    $data=Get-Content -Raw -LiteralPath $resultPath|ConvertFrom-Json
    $passed=$process.ExitCode -eq 0
    switch($case.name){
        'm0-win'{$passed=$passed -and $data.outcome -eq 'Won' -and $data.tick -eq 7750 -and $data.hash -eq 'bbe79aa75daaf973a2eb308501e315da76c05f2129856a88b21540675ec443e7' -and $data.saveResumed -and $data.calendarRoundtrip}
        'm0-deadline'{$passed=$passed -and $data.outcome -eq 'LostDeadline' -and $data.tick -eq 9000}
        'm0-insolvency'{$passed=$passed -and $data.outcome -eq 'LostInsolvency' -and $data.tick -eq 4799}
        'm1-save'{$passed=$passed -and $data.passed -and $data.cycles.Count -eq 20}
        'm1-load'{$passed=$passed -and $data.passed -and $data.ticks -eq 18000 -and $data.agents.Count -eq 70 -and $data.finalHash -eq '2e6ebfb8c88b86a7b363f3879f853508035954cd9efd829b356e9a4b17aec8c5'}
        default{$passed=$passed -and $data.passed}
    }
    $results+=@{name=$case.name;passed=[bool]$passed;result=$resultPath;sha256=(Get-FileHash -LiteralPath $resultPath -Algorithm SHA256).Hash.ToLowerInvariant()}
    [IO.File]::WriteAllText((Join-Path $directory 'compatibility.json'),(@{passed=($results.Count -eq $cases.Count -and !($results|Where-Object{!$_.passed}));target=$Target;scope='Graphical M2 Player running unchanged M0/M1 rules; Linux on Windows uses WSL';cases=$results}|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
    if(!$passed){throw ('Compatibility failed: '+$case.name+'; '+$directory)}
}
Write-Output ('Completed. Evidence '+$directory)
