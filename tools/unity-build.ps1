# unity-build.ps1 [-Method Qmb.Board.All] : bakes the notice board (ASSET-001) in the mod's Unity project in batch mode, WITH a graphics
# device (never -nographics: renders and texture bakes come back empty with no error). COPIED from GuildyMcWarface's tools/unity-build.ps1.
#
# ALWAYS through the machine's gate:
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G quest-unity powershell -NoProfile -ExecutionPolicy Bypass -File <this file>
#
# Qmb.Board.All = import, materials, the prefab QuestMod_NoticeBoard, the LZ4 bundle and the probe of the built file.
# Each step writes Unity\Reports\<step>.txt ending in a VERDICT line; the bundle goes to Unity\AssetBundles\ and, when every step passed,
# is copied to art\notice-board\bundle\questmod_noticeboard: the file QuestMod.csproj EMBEDS in QuestMod.dll (the owner, 2026-12-14:
# "bake it in the dll"). It is committed there, so a checkout builds the same DLL without Unity.
# Unity needs its licence: Unity Hub must be RUNNING and signed in, or the editor exits 198 ("No valid Unity Editor license").
# Exit 0 every step passed, 1 a step failed, 2 could not run.
param([string]$Method = 'Qmb.Board.All')
$ErrorActionPreference = 'Stop'
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$Proj = "$Mod\Unity"
$Art = "$Mod\art\notice-board"
$Editor = 'C:\Program Files\Unity\Hub\Editor\6000.0.85f2\Editor\Unity.exe'
if (-not (Test-Path $Editor)) { Write-Output "unity-build: $Editor is missing (the game's Unity version, see libs-Tools\CURRENT-GAME-VERSION.md)"; exit 2 }
if (@(Get-Process 'Unity Hub' -ErrorAction SilentlyContinue).Count -eq 0) { Write-Output 'unity-build: Unity Hub is not running; the editor will have no licence. Start the Hub (signed in) and run this again.'; exit 2 }

# the art, as exported and approved: FBX and maps are copied in, never edited here
New-Item -ItemType Directory -Force "$Proj\Assets\NoticeBoard\Models", "$Proj\Assets\NoticeBoard\Textures", "$Proj\Reports", "$Proj\Logs" | Out-Null
Copy-Item "$Art\export\notice_board.fbx", "$Art\export\notice_board_collider.fbx" "$Proj\Assets\NoticeBoard\Models\" -Force
Get-ChildItem "$Art\textures\board_t23\board_*_?.png" | Copy-Item -Destination "$Proj\Assets\NoticeBoard\Textures\" -Force
Get-ChildItem "$Proj\Reports\*.txt" -ErrorAction SilentlyContinue | Remove-Item -Force

$log = "$Proj\Logs\" + ($Method -replace '[^\w]', '_') + '.log'
$p = Start-Process -FilePath $Editor -PassThru -Wait -ArgumentList @('-batchmode', '-projectPath', "`"$Proj`"", '-executeMethod', $Method, '-logFile', "`"$log`"")
$code = $p.ExitCode
Write-Output "unity-build: $Method exited $code (log $log)"
if ($code -eq 198) { Write-Output 'unity-build: exit 198 = no licence. Is Unity Hub signed in?' }
Get-ChildItem "$Proj\Reports\*.txt" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | ForEach-Object { '{0,-10} {1}' -f $_.BaseName, ((Get-Content $_.FullName | Select-String '^VERDICT' | Select-Object -Last 1).Line) }
if (-not (Get-ChildItem "$Proj\Reports\*.txt" -ErrorAction SilentlyContinue)) {
  Write-Output 'unity-build: no report was written; compile errors, if any:'
  Select-String -Path $log -Pattern 'error CS\d+' -ErrorAction SilentlyContinue | Select-Object -First 20 | ForEach-Object { $_.Line }
}
if ($code -eq 0 -and $Method -eq 'Qmb.Board.All') {
  New-Item -ItemType Directory -Force "$Art\bundle" | Out-Null
  Copy-Item "$Proj\AssetBundles\questmod_noticeboard" "$Art\bundle\" -Force
  $f = Get-Item "$Art\bundle\questmod_noticeboard"
  Write-Output "unity-build: bundle copied to art\notice-board\bundle ($($f.Length) bytes, sha256 $((Get-FileHash $f.FullName).Hash.ToLower())); rebuild QuestMod.dll to embed it"
}
exit $(if ($code -eq 0) { 0 } elseif ($code -eq 1) { 1 } else { 2 })
