$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$probeRoot=Join-Path $projectRoot 'out/qualification2022'
[IO.Directory]::CreateDirectory((Join-Path $probeRoot 'Assets')) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $probeRoot 'Packages')) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $probeRoot 'ProjectSettings')) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $probeRoot 'licenses')) | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'Assets/VectorLogistics') -Destination (Join-Path $probeRoot 'Assets') -Recurse -Force
[IO.Directory]::CreateDirectory((Join-Path $probeRoot 'Assets/music')) | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'Assets/music/mus_work_01.ogg') -Destination (Join-Path $probeRoot 'Assets/music/mus_work_01.ogg') -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'Assets/music/mus_work_01.ogg.meta') -Destination (Join-Path $probeRoot 'Assets/music/mus_work_01.ogg.meta') -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'ProjectSettings/ProjectSettings.asset') -Destination (Join-Path $probeRoot 'ProjectSettings/ProjectSettings.asset') -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'licenses/Inter-OFL.txt') -Destination (Join-Path $probeRoot 'licenses/Inter-OFL.txt') -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'licenses/M0_NOTICES.md') -Destination (Join-Path $probeRoot 'licenses/M0_NOTICES.md') -Force
@'
{
  "dependencies": {
    "com.unity.inputsystem": "1.11.2",
    "com.unity.render-pipelines.universal": "14.0.12",
    "com.unity.ugui": "1.0.0",
    "com.unity.textmeshpro": "3.0.9",
    "com.unity.nuget.newtonsoft-json": "3.2.2",
    "com.unity.test-framework": "1.1.33",
    "com.unity.modules.audio": "1.0.0",
    "com.unity.modules.physics": "1.0.0",
    "com.unity.modules.ui": "1.0.0",
    "com.unity.modules.imageconversion": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0",
    "com.unity.modules.imgui": "1.0.0",
    "com.unity.modules.screencapture": "1.0.0",
    "com.unity.modules.animation": "1.0.0"
  }
}
'@ | Set-Content -Encoding utf8 -LiteralPath (Join-Path $probeRoot 'Packages/manifest.json')
@'
m_EditorVersion: 2022.3.62f3
m_EditorVersionWithRevision: 2022.3.62f3 (96770f904ca7)
'@ | Set-Content -Encoding utf8 -LiteralPath (Join-Path $probeRoot 'ProjectSettings/ProjectVersion.txt')
Write-Output $probeRoot
