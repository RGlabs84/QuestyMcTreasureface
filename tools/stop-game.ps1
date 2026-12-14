# COPIED 2026-12-13 from PeonsPeasants\tools\peons-autotest\stop-game.ps1 (unchanged below this line), on the lead's word, after the
# same fault was found in this mod's rigs: "Stop-Process; sleep 3" and then returning while the game was still alive.
# stop-game.ps1: dot-sourced by tools\server-smoke.ps1, run-autotest.ps1 and run-mp.ps1 (written 2026-12-13 after a smoke's server was still
# alive when its gate job had ended, and another worker's client test was refused for it).
#
# THE RULE: a rig never returns while a game it started is alive. Once the gate's job ends, any Valheim still running is one the gate did not
# start, and by the gate's own rule nothing new starts for ANY session until it is gone. A killed Unity process can take seconds to leave the
# process list, so "Stop-Process; sleep 3" is not enough: wait for the exit, then look for anything left.
#
# Stop-RigGame <process or $null> <this rig's game folder>
#   kills that process if it is still running and waits for it to exit (60 s), then, for another 60 s at most, kills and waits out every
#   valheim.exe / valheim_server.exe whose program file lies INSIDE the folder given (this rig's own private copy: never the Steam install,
#   never another rig's). Answers how many were still alive at the end: 0 is the only good answer, and the caller reports it as a check.
function Stop-RigGame($proc, [string]$root) {
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try {
        if ($proc -and -not $proc.HasExited) {
            try { Stop-Process -Id $proc.Id -Force -ErrorAction Stop } catch { }
            try { [void]$proc.WaitForExit(60000) } catch { }
        }
        $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
        $t0 = Get-Date
        do {
            $left = @(Get-CimInstance Win32_Process -Filter "Name='valheim_server.exe' OR Name='valheim.exe'" -ErrorAction SilentlyContinue |
                      Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase) })
            foreach ($l in $left) { try { Stop-Process -Id $l.ProcessId -Force -ErrorAction Stop } catch { } }
            if ($left.Count -gt 0) { Start-Sleep -Seconds 1 }
        } while ($left.Count -gt 0 -and ((Get-Date) - $t0).TotalSeconds -lt 60)
        return $left.Count
    }
    finally { $ErrorActionPreference = $old }
}
