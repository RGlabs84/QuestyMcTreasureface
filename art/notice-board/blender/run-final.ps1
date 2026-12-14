# The notice board's textures, then the final-look renders, through the job gate (one small lane, 4G).
#   powershell -NoProfile -ExecutionPolicy Bypass -File run-final.ps1 [-What textures|shape|look|quicklook|all] [-Out <folder>]
param([string]$What = "all", [string]$Out = "final-v1")
$board = Split-Path -Parent $PSScriptRoot
$kit = Join-Path (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $board))) "GuildyMcWarface\art\blender"
$root = "C:\Program Files\Blender Foundation\Blender 5.3"
$gate = "$env:USERPROFILE\valheim-testbed\heavy.ps1"
$pick = "NB_STAT|NB_TEX|NB_DONE|NB_LOOK|Error|Traceback|File ""|line \d+|assert|Exception"
if ($What -eq "textures") {
    powershell -NoProfile -ExecutionPolicy Bypass -File $gate 4G board-textures "$root\5.3\python\bin\python.exe" -I -B "$PSScriptRoot\nb_textures.py" "$board\textures" $kit 2>&1 |
        Select-String -Pattern $pick
} else {
    powershell -NoProfile -ExecutionPolicy Bypass -File $gate 4G board-final "$root\blender.exe" -b --factory-startup --python-exit-code 1 `
        -P "$PSScriptRoot\nb_final.py" -- "$board\preview\$Out" $kit $What 2>&1 | Select-String -Pattern $pick
}
exit $LASTEXITCODE
