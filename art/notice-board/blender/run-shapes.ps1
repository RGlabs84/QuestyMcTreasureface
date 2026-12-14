# Build, preview and measure the notice board's shape takes through the job gate (one small lane, 4G).
#   powershell -NoProfile -ExecutionPolicy Bypass -File run-shapes.ps1 [-Out <folder under art\notice-board\preview>] [-Quick]
param([string]$Out = "shapes-v1", [switch]$Quick)
$board = Split-Path -Parent $PSScriptRoot
$kit = Join-Path (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $board))) "GuildyMcWarface\art\blender"
$blender = "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe"
$extra = @(); if ($Quick) { $extra = @("quick") }
powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 4G board-shapes $blender `
    -b --factory-startup --python-exit-code 1 -P "$PSScriptRoot\nb_render.py" -- "$board\preview\$Out" $kit @extra 2>&1 |
    Select-String -Pattern "NB_STAT|NB_DONE|Error|Traceback|File ""|line \d+|assert|Exception|heavy"
exit $LASTEXITCODE
