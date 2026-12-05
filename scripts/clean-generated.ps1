[CmdletBinding()]
param([switch]$Apply,[switch]$ObsoleteEditor,[switch]$ReproCaches)
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
$outRoot=[IO.Path]::GetFullPath((Join-Path $projectRoot 'out'))
if(Get-Process Unity,VectorLogistics -ErrorAction SilentlyContinue){throw 'Close the project Editor and Player before cleanup.'}
$tracked=@(& git -C $projectRoot ls-files -- out)
if($LASTEXITCODE){throw 'Cannot inspect tracked output files.'}
$processes=@(Get-CimInstance Win32_Process|Where-Object {$_.ExecutablePath})
$candidates=@()
foreach($milestone in @('M0','M1','M2')){
 foreach($platform in @('windows','linux')){
  $parent=[IO.Path]::GetFullPath((Join-Path $outRoot ($milestone+'/'+$platform)))
  if(!(Test-Path -LiteralPath $parent)){continue}
  foreach($directory in Get-ChildItem -LiteralPath $parent -Directory){
   if($directory.Name -match '^(?:(?:previous(?:-player)?|staging)-[0-9]{8}T[0-9]+Z?|symbols-[0-9]{8}T[0-9]+Z?-.*_BurstDebugInformation_DoNotShip)$'){
    $candidates+=@{path=$directory.FullName;parent=$parent;kind='RetiredPlayer'}
   }
  }
 }
}
if($ObsoleteEditor){$candidates+=@{path=(Join-Path $outRoot 'toolchain/6000.6.7f1');parent=(Join-Path $outRoot 'toolchain');kind='ObsoleteEditor'}}
if($ReproCaches){
 foreach($relative in @('M1/project/Library','qualification2022/Library')){
  $path=Join-Path $outRoot $relative;$candidates+=@{path=$path;parent=(Split-Path $path);kind='ReproCache'}
 }
}
$reportRoot=Join-Path $outRoot ('cleanup/'+(Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ'))
[IO.Directory]::CreateDirectory($reportRoot)|Out-Null
$volume=Get-PSDrive -Name ([IO.Path]::GetPathRoot($projectRoot).Substring(0,1))
$freeBefore=$volume.Free
$records=@()
foreach($candidate in $candidates){
 if(!(Test-Path -LiteralPath $candidate.path -PathType Container)){continue}
 $resolved=(Resolve-Path -LiteralPath $candidate.path).ProviderPath.TrimEnd('\')
 $parent=[IO.Path]::GetFullPath($candidate.parent).TrimEnd('\')
 if(!$resolved.StartsWith($outRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or
    !([IO.Path]::GetDirectoryName($resolved)).Equals($parent,[StringComparison]::OrdinalIgnoreCase)){
  throw "Cleanup target escaped its explicit parent: $resolved"
 }
 $relative=$resolved.Substring($projectRoot.Length+1).Replace('\','/')
 $reason=$null
 if((Get-Item -LiteralPath $resolved -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){$reason='Target is a reparse point'}
 if(!$reason -and @(Get-ChildItem -LiteralPath $resolved -Directory -Recurse -Force -Attributes ReparsePoint).Count){$reason='Contains directory reparse points'}
 if(!$reason -and @($tracked|Where-Object {$_ -eq $relative -or $_.StartsWith($relative+'/',[StringComparison]::OrdinalIgnoreCase)}).Count){$reason='Contains tracked files'}
 if(!$reason -and @($processes|Where-Object {$_.ExecutablePath.StartsWith($resolved+'\',[StringComparison]::OrdinalIgnoreCase)}).Count){$reason='Executable is in use'}
 $files=@(Get-ChildItem -LiteralPath $resolved -File -Recurse -Force)
 $bytes=($files|Measure-Object Length -Sum).Sum
 $record=@{path=$relative;kind=$candidate.kind;bytes=[long]$bytes;files=$files.Count;removed=$false;skipped=$reason;metadata=@()}
 if($Apply -and !$reason){
  if($candidate.kind -eq 'RetiredPlayer'){
   # Keep original build identities and authored assemblies; remove only the
   # replaceable Player copy. Raw evidence and named archives stay untouched.
   $metadataRoot=Join-Path $reportRoot ('retired-build-metadata/'+$relative.Substring(4))
   $metadataFiles=@(Get-ChildItem -LiteralPath $resolved -File -Filter '*.json')
   foreach($managed in Get-ChildItem -LiteralPath $resolved -Directory -Filter '*_Data'){
    $managedRoot=Join-Path $managed.FullName 'Managed'
    if(Test-Path -LiteralPath $managedRoot){$metadataFiles+=@(Get-ChildItem -LiteralPath $managedRoot -File|Where-Object {$_.Name -like 'VectorLogistics*.dll' -or $_.Name -eq 'Assembly-CSharp.dll'})}
   }
   foreach($file in $metadataFiles){
    $suffix=$file.FullName.Substring($resolved.Length+1);$destination=Join-Path $metadataRoot $suffix
    [IO.Directory]::CreateDirectory((Split-Path $destination))|Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $destination
    $sourceHash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant() -ne $sourceHash){throw 'Metadata copy checksum mismatch'}
    $record.metadata+=@{path=$destination.Substring($projectRoot.Length+1).Replace('\','/');sha256=$sourceHash}
   }
  }
  # The resolved absolute path and parent were checked above. Stay in native
  # PowerShell end to end; never pass enumerated paths to another shell.
  Remove-Item -LiteralPath $resolved -Recurse -Force
  if(Test-Path -LiteralPath $resolved){throw "Cleanup target still exists: $resolved"}
  $record.removed=$true
 }
 $records+=$record
 @{applied=[bool]$Apply;freeBeforeBytes=$freeBefore;records=$records}|ConvertTo-Json -Depth 9|Set-Content -Encoding UTF8 -LiteralPath (Join-Path $reportRoot 'cleanup.json')
}
$freeAfter=(Get-PSDrive -Name $volume.Name).Free
$plannedBytes=[long](($records|ForEach-Object {[long]$_.bytes}|Measure-Object -Sum).Sum)
$result=@{applied=[bool]$Apply;createdAtUtc=(Get-Date).ToUniversalTime().ToString('o');freeBeforeBytes=$freeBefore;freeAfterBytes=$freeAfter;netFreedBytes=($freeAfter-$freeBefore);removedTargets=@($records|Where-Object {$_.removed}).Count;plannedBytes=$plannedBytes;records=$records;scope='Only retired build copies, optional obsolete Unity6000.6.7f1 and explicit repro caches. Current players, Unity2022.3, source, saves, evidence and archives are preserved.'}
$result|ConvertTo-Json -Depth 9|Set-Content -Encoding UTF8 -LiteralPath (Join-Path $reportRoot 'cleanup.json')
[pscustomobject]@{applied=[bool]$Apply;targets=$records.Count;removed=$result.removedTargets;plannedGiB=[Math]::Round($result.plannedBytes/1GB,2);netFreedGiB=[Math]::Round($result.netFreedBytes/1GB,2);freeGiB=[Math]::Round($freeAfter/1GB,2);report=(Join-Path $reportRoot 'cleanup.json')}|ConvertTo-Json -Compress
