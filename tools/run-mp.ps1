# run-mp.ps1 [-Staged] [-Keep] [-Dry] : the quest mod's TWO-PLAYER test on WINDOWS (Order of Ops v1 step 9; Autotester Standard v2.2 section 5).
# COPIED from Fatty's tools\fatty-autotest\run-mp.ps1 (Njord's two-party runner before it; Peons & Peasants' for the UTF-8 writers, -Staged and
# -Dry). The driver's half is tools\quest-autotest\src\PhaseM.cs (phase M on the client, the "mpserver" role on the server).
#
# A throwaway dedicated server (port 2698, not public, its own save folder) running QuestMod with Quest Book = Files (the starter set) and the
# driver in its server role, and the real Valheim client (windowed 1920 x 1080) joining it three times, the server stopped WITH A SAVE and
# started again before the third:
#   session refuse  the ServerSync handshake REFUSES a client whose version is below the server's minimum (status ErrorVersion, never in the world)
#   session play    M1-M16: a matching client joins; the real book is served under its per-character key (the server's own owner check of the
#                   character ZDO); an admin binds three givers from the client through vanilla RemoteCommand; a second player (the server's
#                   stand-in) holds a hand-in token and an unacknowledged reward; the client's FORGED requests (a frame naming the other
#                   player's key after its own fields, the other player's token in a "taken", the other player's reward id in an acknowledgement,
#                   the other player's character id as its own) touch nothing of the other player; two quests played to the end with a real item
#                   taken from the real pack and real Coins paid; the world save holds the client's record; the admin list is emptied and the
#                   admin command is refused
#   session again   after the restart: the same character, the same key, its two finished quests and the three bound givers, read back from the file
# After the run this script reads the quest file the server left on disk, and the server's logs for ServerSync's own version lines and for
# the admin commands vanilla ran (the ids are never printed).
# The client's characters and worlds go to <run>\client-saves, the server's to <run>\saves; the registry (HKCU\Software\IronGate) is exported
# before and put back after, and the real game data (AppData\LocalLow\IronGate, Steam Cloud 892970) is hashed before and after. The client copy
# is shared with run-autotest.ps1 (autotest-questmod\client-game); both refuse while any Valheim runs.
#
# ALWAYS through the gate, from the mod folder (a server AND a client: one heavy job):
#     powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 12G quest-mp powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-mp.ps1
# Needs: Steam running, both Valheim installs, the mod built (or staged: -Staged tests HexiumDist\plugins\QuestMod.dll, what the chain staged) and
# the driver built AFTER it (tools\quest-autotest\QuestAutoTest.csproj -> bin\QuestAutoTest.dll). It takes over the screen for about 15 minutes:
# run it only on the owner's go. -Dry: the preflight only, nothing started.
# Results: %USERPROFILE%\valheim-testbed\autotest-questmod-mp\runs\<stamp>\ . Exit 0 PASS, 1 FAIL, 2 setup error, 3 not safe to start, 4 NOT ASSESSED.
# What it cannot show: two real clients at once (one Steam account: the server plays the second player), a second player's own input or screen,
# a client with no mod at all, an older DLL (the refused client is this build telling the server an older version), a giver's range (the server
# does not check where a client stands), a second human's judgement.
# Windows PowerShell 5.1 and "Stop": no native program here is run with 2>&1 at the PowerShell level (cmd's own ">nul 2>&1" is inside cmd).
param([switch]$Staged, [switch]$Keep, [switch]$Dry)
$ErrorActionPreference = "Stop"
# Every file this script writes is UTF-8 WITHOUT a byte-order mark (Windows PowerShell 5.1's Out-File, > and Set-Content -Encoding utf8 are not).
$Utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-Text([string]$path, $lines) { [IO.File]::WriteAllText($path, ((@($lines) -join "`n") + "`n"), $Utf8) }
function Add-Text([string]$path, $lines) { [IO.File]::AppendAllText($path, ((@($lines) -join "`n") + "`n"), $Utf8) }

$Here = $PSScriptRoot
$Mod = (Resolve-Path "$Here\..").Path
$Drv = "$Mod\tools\quest-autotest"
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$BepZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$SteamRoot = "C:\Program Files (x86)\Steam"
$SteamClient = "$SteamRoot\steamapps\common\Valheim"
$SteamServer = "$SteamRoot\steamapps\common\Valheim dedicated server"
$TB = "$env:USERPROFILE\valheim-testbed"
$Base = "$TB\autotest-questmod-mp"
$ClientGame = "$TB\autotest-questmod\client-game"
$ServerGame = "$Base\server-game"
$Pack = "$Base\pack"
$BuiltDll = "$Mod\bin\Release\net48\QuestMod.dll"
$ModDll = if ($Staged) { "$Mod\HexiumDist\plugins\QuestMod.dll" } else { $BuiltDll }
$ModPdb = [IO.Path]::ChangeExtension($ModDll, ".pdb")
$DriverDll = "$Drv\bin\QuestAutoTest.dll"
$Port = 2698; $Password = "qmp2698x"   # throwaway local test server only, not public
$WorldName = "QuestMP"
# the mod's name, id and version are read from the one file that holds them
$Info = Get-Content "$Mod\ModInfo.cs" -Raw -Encoding utf8
$Name = [regex]::Match($Info, 'const string Name = "([^"]+)"').Groups[1].Value
$Guid = [regex]::Match($Info, 'const string Guid = "([^"]+)"').Groups[1].Value
$Version = [regex]::Match($Info, 'const string Version = "([^"]+)"').Groups[1].Value
if (-not $Name -or -not $Guid -or -not $Version) { Write-Output "could not read the name, id and version from ModInfo.cs"; exit 2 }
$Ts = Get-Date -Format yyyyMMdd-HHmmss
$W = "$Base\runs\$Ts"
# a rig never returns while a game it started is alive (stop-game.ps1)
. "$Here\stop-game.ps1"
$leftAlive = 0

function Log($text) { $line = "[mp $(Get-Date -Format HH:mm:ss)] $text"; Write-Output $line; Add-Text "$W\rig.log" $line }

# ---- preflight (nothing changes before these pass) ------------------------------------------------------------------------------------------------
foreach ($f in @($ModDll, $ModPdb, $DriverDll, $BepZip, "$SteamServer\valheim_server.exe", "$SteamClient\valheim.exe")) { if (-not (Test-Path $f)) { Write-Output "missing $f"; exit 2 } }
# what the csproj compiles and embeds: every .cs, Translations\**\quests.json and the starter quests (paths tested relative to the mod folder: a worktree sits under .claude\)
$dllTime = (Get-Item $ModDll).LastWriteTime
# The source files the DLL is built from: the top folder's own files and every folder but the build output, the rigs, the art and docs, the
# review pages and .claude (other sessions' worktrees, and a junction into libs-Tools whose decompiles a recursive walk must never enter:
# 2026-12-13, a walk into it threw on a long path and stopped the rig before it started).
$srcFiles = @(Get-ChildItem $Mod -File | Where-Object { $_.Extension -in @('.cs', '.json', '.csproj') }) + @(Get-ChildItem $Mod -Directory | Where-Object { $_.Name -notmatch '^(bin|obj|tools|HexiumDist|art|docs|Unity|\.claude|\.git|review.*)$' } | ForEach-Object { Get-ChildItem $_.FullName -Include *.cs, *.json, *.csproj -Recurse -File -ErrorAction SilentlyContinue })
$newer = @($srcFiles | Where-Object { $_.LastWriteTime -gt $dllTime })
if ($newer.Count -gt 0) { Write-Output "the mod source is newer than $ModDll ($($newer[0].Name)): rebuild first"; exit 2 }
if ($Staged -and (Get-FileHash $ModDll).Hash -ne (Get-FileHash $BuiltDll).Hash) { Write-Output "the staged DLL is not the built one (HexiumDist\plugins against bin\Release\net48): stage first (tools\gate-run.ps1, step 4)"; exit 2 }
$newerDrv = @(Get-ChildItem "$Drv\src" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $DriverDll).LastWriteTime })
if ($newerDrv.Count -gt 0) { Write-Output "the driver source is newer than $DriverDll ($($newerDrv[0].Name)): rebuild first"; exit 2 }
if ((Get-Item $BuiltDll).LastWriteTime -gt (Get-Item $DriverDll).LastWriteTime) { Write-Output "the driver is older than the mod's DLL it was built against: rebuild the driver first"; exit 2 }
$steamUp = [bool](Get-Process steam -ErrorAction SilentlyContinue)
$foreign = @(Get-Process valheim, valheim_server -ErrorAction SilentlyContinue)
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$portBusy = ($used -contains $Port) -or ($used -contains ($Port + 1))
$freeMb = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)
$vdf = "$SteamRoot\config\loginusers.vdf"
$ids = @(); if (Test-Path $vdf) { $ids = @([regex]::Matches((Get-Content $vdf -Raw), '"(\d{17})"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique) }
Write-Output "$Name $Version ($(if ($Staged) { 'STAGED ' })$ModDll, sha256 $((Get-FileHash $ModDll).Hash.ToLower())), driver $((Get-FileHash $DriverDll).Hash.Substring(0,12).ToLower()), port $Port, $freeMb MB free, $($ids.Count) Steam account(s) for the admin list, window 1920 x 1080"
Write-Output "  plan: server up (Quest Book = Files) -> client session 'refuse' -> client session 'play' -> server stopped with a save -> server up again -> client session 'again' -> server stopped with a save; then the quest file and the server logs are read"
if ($Dry) {
    Write-Output "  Steam running: $steamUp$(if (-not $steamUp) { ' (a real run would refuse)' }); Valheim clients or servers running: $($foreign.Count)$(if ($foreign.Count) { ' (a real run would refuse)' }); UDP $Port/$($Port + 1) in use: $portBusy$(if ($portBusy) { ' (a real run would refuse)' }); admin accounts found: $($ids.Count)$(if (-not $ids.Count) { ' (the admin steps would be NOT ASSESSED)' })"
    Write-Output "-Dry: every needed file is there and no source is newer than its DLL; nothing started. A run would write $W"
    exit 0
}
if (-not $steamUp) { Write-Output "REFUSING: Steam is not running"; exit 3 }
if ($foreign.Count -gt 0) { Write-Output "REFUSING: a Valheim client or server is already running (pid $($foreign.Id -join ', ')): the owner may be playing, or another job is running"; exit 3 }
if ($portBusy) { Write-Output "REFUSING: UDP $Port or $($Port + 1) is in use"; exit 3 }
if ($freeMb -lt 9000) { Write-Output "REFUSING: only $freeMb MB of RAM free (a server and a client need about 6 GB, plus the desktop)"; exit 3 }

New-Item -ItemType Directory -Force $W, "$W\saves", "$W\client-saves", "$W\server-out", "$W\client-refuse", "$W\client-play", "$W\client-again" | Out-Null
Log "run $Ts"

# ---- private game copies, BepInEx, the mod --------------------------------------------------------------------------------------------------------
if (-not (Test-Path "$Pack\BepInExPack_Valheim")) { Expand-Archive $BepZip $Pack -Force }
$bp = "$Pack\BepInExPack_Valheim"
function Install-Profile($game) {
    Copy-Item "$bp\winhttp.dll", "$bp\doorstop_config.ini" $game -Force
    if (Test-Path "$game\BepInEx") { Remove-Item "$game\BepInEx" -Recurse -Force }
    New-Item -ItemType Directory -Force "$game\BepInEx\config", "$game\BepInEx\plugins\QuestMod", "$game\BepInEx\plugins\QuestAutoTest" | Out-Null
    Copy-Item "$bp\BepInEx\core" "$game\BepInEx\" -Recurse -Force
    Copy-Item "$bp\BepInEx\config\BepInEx.cfg" "$game\BepInEx\config\" -Force
    Copy-Item $ModDll, $ModPdb "$game\BepInEx\plugins\QuestMod\" -Force
    Copy-Item $DriverDll "$game\BepInEx\plugins\QuestAutoTest\" -Force
}
foreach ($pair in @(@($SteamClient, $ClientGame), @($SteamServer, $ServerGame))) {
    Log "mirroring $($pair[0]) into $($pair[1]) (first time: a few GB; afterwards only what changed)"
    robocopy $pair[0] $pair[1] /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Log "copying failed (robocopy $LASTEXITCODE)"; exit 2 }
    Install-Profile $pair[1]
}
# The server's own setting, in its own cfg: the real book (also the mod's default). The CLIENT's own cfg says Off: the driver then shows the
# server's value is the one in force on the client (hard rule 4; M1).
Write-Text "$ServerGame\BepInEx\config\$Guid.cfg" @("[1 - Server]", "", "Quest Book = Files")
Write-Text "$ClientGame\BepInEx\config\$Guid.cfg" @("[1 - Server]", "", "Quest Book = Off")
Get-ChildItem "$ClientGame\BepInEx\plugins", "$ServerGame\BepInEx\plugins" -Recurse -Filter *.dll | Get-FileHash | ForEach-Object { "$($_.Hash)  $($_.Path)" } | Set-Content "$W\dll.sha256"

# The throwaway server's admin list STARTS EMPTY (2026-12-13, the lead's note from Peons & Peasants' run): an admin is lock-exempt, and ServerSync
# then writes the server's values into that player's own cfg by design (libs-Tools\ServerSync.cs:582), so the settings checks must be made
# as an ORDINARY player first (M1b). The driver's server role then puts this connection on the list (M3, setup) for the admin steps, and
# takes it off again (M15). $ids is still read, only to say how many accounts are signed in; no id is written or printed.
Write-Text "$W\saves\adminlist.txt" @()
Log "admin list for the throwaway server: empty at the start ($($ids.Count) Steam account(s) signed in here)"

# ---- safety baseline: the real game data and the registry -----------------------------------------------------------------------------------------
$RealData = @("$env:USERPROFILE\AppData\LocalLow\IronGate") + @(Get-ChildItem "$SteamRoot\userdata" -Directory -ErrorAction SilentlyContinue | ForEach-Object { "$($_.FullName)\892970" } | Where-Object { Test-Path $_ })
function Hash-Real { $rows = foreach ($d in $RealData) { if (Test-Path $d) { Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName -ErrorAction SilentlyContinue).Hash)  $($_.FullName)" } } }; @($rows | Sort-Object) }
$realBefore = Hash-Real
$realBefore | Set-Content "$W\real-data-before.txt"
$RegKey = "HKCU\Software\IronGate"
$hadReg = $false
cmd /c "reg query `"$RegKey`" >nul 2>&1"
if ($LASTEXITCODE -eq 0) { cmd /c "reg export `"$RegKey`" `"$W\registry-before.reg`" /y >nul 2>&1"; $hadReg = $true }
Log "safety baseline: $($realBefore.Count) real game-data file(s) hashed; registry $RegKey $(if ($hadReg) { 'exported' } else { 'absent' })"

# ---- server and client ----------------------------------------------------------------------------------------------------------------------------
$script:server = $null
$script:client = $null
$MpVars = "SteamAppId", "QUEST_AUTOTEST_OUT", "QUEST_AUTOTEST_TIMEOUT", "QUEST_AUTOTEST_SAVEDIR", "QUEST_AUTOTEST_MODE", "QUEST_MP_TARGET", "QUEST_MP_PASSWORD", "QUEST_MP_SESSION", "QUEST_MP_STATE", "QUEST_EXPECT_VERSION"
function Clear-MpEnv { foreach ($v in $MpVars) { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue } }

function Start-Server($label) {
    Clear-MpEnv
    $env:SteamAppId = "892970"; $env:QUEST_AUTOTEST_OUT = "$W\server-out"; $env:QUEST_AUTOTEST_MODE = "mpserver"; $env:QUEST_AUTOTEST_TIMEOUT = "3000"
    # Each start logs to its own file (Unity truncates -logFile); once it is up, it is appended to server-console.log.
    $logFile = "$W\server-console-$(Get-Date -Format HHmmss).log"
    $script:server = Start-Process "$ServerGame\valheim_server.exe" -WorkingDirectory $ServerGame -PassThru -WindowStyle Hidden -ArgumentList @(
        "--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$ServerGame\BepInEx\core\BepInEx.Preloader.dll`"",
        "-nographics", "-batchmode", "-name", "QuestMP", "-port", "$Port", "-world", $WorldName, "-password", $Password,
        "-public", "0", "-savedir", "`"$W\saves`"", "-saveinterval", "1800", "-logFile", "`"$logFile`"")
    Clear-MpEnv
    $t0 = Get-Date
    while (-not $script:server.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 600) {
        Start-Sleep -Seconds 2
        if (Test-Path $logFile) {
            if (Select-String -Path $logFile -Pattern "Opened Steam server" -Quiet -ErrorAction SilentlyContinue) {
                Add-Text "$W\server-console.log" (Get-Content $logFile -ErrorAction SilentlyContinue)
                Start-Sleep -Seconds 5
                Log "server up ($label), pid $($script:server.Id), after $([int]((Get-Date) - $t0).TotalSeconds) s"
                return $true
            }
        }
    }
    Log "server ($label) did not open for joins; see $logFile"
    return $false
}

function Stop-Server {
    if (-not $script:server -or $script:server.HasExited) { return }
    Remove-Item "$W\server-out\stop-saved.txt" -ErrorAction SilentlyContinue
    Write-Text "$W\server-out\stop-request.txt" "stop"
    Log "asked the server to save and quit (stop-request.txt)"
    $t0 = Get-Date
    while (-not $script:server.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 90) { Start-Sleep -Seconds 1 }
    $saved = if (Test-Path "$W\server-out\stop-saved.txt") { (Get-Content "$W\server-out\stop-saved.txt" -Raw).Trim() } else { "no stop-saved.txt" }
    if (-not $script:server.HasExited) { Log "server did not quit in 90 s ($saved): killing it"; [void](Stop-RigGame $script:server $ServerGame) }
    else { Log "server quit: $saved" }
    $stamp = Get-Date -Format HHmmss
    Copy-Item "$ServerGame\BepInEx\LogOutput.log" "$W\server-out\LogOutput-$stamp.log" -ErrorAction SilentlyContinue
    # Each server session writes results.tsv afresh: keep this session's (2026-12-14: the restart's file replaced the first session's MS3 and
    # MS4, and the run was called NOT ASSESSED though both had passed). The verdict reads every kept file.
    if (Test-Path "$W\server-out\results.tsv") { Copy-Item "$W\server-out\results.tsv" "$W\server-out\results-$stamp.tsv" -Force }
}

function Run-Client($session) {
    $O = "$W\client-$session"
    Remove-Item "$O\done.txt" -ErrorAction SilentlyContinue
    Clear-MpEnv
    $env:SteamAppId = "892970"; $env:QUEST_AUTOTEST_OUT = $O; $env:QUEST_AUTOTEST_TIMEOUT = "900"; $env:QUEST_AUTOTEST_SAVEDIR = "$W\client-saves"
    $env:QUEST_MP_TARGET = "127.0.0.1:$Port"; $env:QUEST_MP_PASSWORD = $Password; $env:QUEST_MP_SESSION = $session; $env:QUEST_MP_STATE = $W; $env:QUEST_EXPECT_VERSION = $Version
    $script:client = Start-Process "$ClientGame\valheim.exe" -WorkingDirectory $ClientGame -PassThru -ArgumentList @(
        "--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$ClientGame\BepInEx\core\BepInEx.Preloader.dll`"",
        "-screen-fullscreen", "0", "-screen-width", "1920", "-screen-height", "1080", "-logFile", "`"$O\Player.log`"")
    Clear-MpEnv
    Log "client session '$session' (pid $($script:client.Id); a Valheim window opens)"
    $t0 = Get-Date; $doneAt = $null
    while (-not $script:client.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 1100) {
        if (-not $doneAt -and (Test-Path "$O\done.txt")) { $doneAt = Get-Date }
        if ($doneAt -and ((Get-Date) - $doneAt).TotalSeconds -gt 120) { break }
        Start-Sleep -Seconds 2
    }
    if (-not $script:client.HasExited) {
        Log "client '$session' still up: stopping it"
        $script:client.CloseMainWindow() | Out-Null
        if (-not $script:client.WaitForExit(20000)) { [void](Stop-RigGame $script:client $ClientGame) }
    }
    $script:client = $null
    for ($i = 0; $i -lt 6 -and @(Get-Process valheim -ErrorAction SilentlyContinue).Count -gt 0; $i++) { Start-Sleep -Seconds 5 }
    Copy-Item "$ClientGame\BepInEx\LogOutput.log" "$O\" -ErrorAction SilentlyContinue
    $first = if (Test-Path "$O\results.txt") { (Get-Content "$O\results.txt" -TotalCount 1) } else { "no results" }
    Log "    $first"
}

$ranToEnd = $false
try {
    if (-not (Start-Server "first start")) { throw "server did not start" }
    Run-Client "refuse"
    Run-Client "play"
    Stop-Server
    if (-not (Start-Server "after the restart")) { throw "server did not restart" }
    # The client was an admin for part of 'play' (lock-exempt: ServerSync may write the server's values into its file then). Its own cfg is put
    # back to Off, and 'again' joins as an ORDINARY player for the whole session: the file is read after it (MF1 below).
    Write-Text "$ClientGame\BepInEx\config\$Guid.cfg" @("[1 - Server]", "", "Quest Book = Off")
    Run-Client "again"
    Stop-Server
    $ranToEnd = $true
}
catch { Log "stopped early: $($_.Exception.Message)" }
finally {
    $ErrorActionPreference = "Continue"
    # a rig never returns while a game it started is alive (stop-game.ps1): the client first, then the server (asked to save, killed if it will not go)
    $leftAlive = Stop-RigGame $script:client $ClientGame
    if ($script:server -and -not $script:server.HasExited) { Stop-Server }
    $leftAlive += Stop-RigGame $script:server $ServerGame
    Clear-MpEnv
    if ($hadReg) {
        cmd /c "reg export `"$RegKey`" `"$W\registry-after-run.reg`" /y >nul 2>&1"
        cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"
        cmd /c "reg import `"$W\registry-before.reg`" >nul 2>&1"
        cmd /c "reg export `"$RegKey`" `"$W\registry-restored.reg`" /y >nul 2>&1"
        $regOk = -not (Compare-Object (Get-Content "$W\registry-before.reg") (Get-Content "$W\registry-restored.reg"))
    } else {
        cmd /c "reg query `"$RegKey`" >nul 2>&1"; if ($LASTEXITCODE -eq 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1" }
        $regOk = $true
    }
    $realAfter = Hash-Real
    $realAfter | Set-Content "$W\real-data-after.txt"
    $realDiff = @(Compare-Object $realBefore $realAfter | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
}

# ---- the verdict: FAIL > NOT ASSESSED > PASS, with the denominator ---------------------------------------------------------------------------------
$Res = "$W\results.txt"
$sessions = @("server-out", "client-refuse", "client-play", "client-again")
$rows = @()
$phaseSummary = @()
foreach ($s in $sessions) {
    # Assign inside the branch: an `if` assigned an @(...) unrolls a ONE-row file into that row's fields (Fatty, 2026-12-13: the server's file has few rows)
    $tsv = @()
    $files = if ($s -eq "server-out" -and @(Get-ChildItem "$W\server-out\results-*.tsv" -ErrorAction SilentlyContinue).Count) { @(Get-ChildItem "$W\server-out\results-*.tsv" | Sort-Object Name | ForEach-Object { $_.FullName }) } else { @("$W\$s\results.tsv") }
    foreach ($f in $files) { if (Test-Path $f) { $tsv += @(Get-Content $f -Encoding utf8 | Select-Object -Skip 1 | Where-Object { $_ }) } }
    foreach ($r in $tsv) { $c = $r -split "`t"; if ($c.Count -ge 3 -and $c[0] -match '^(PASS|FAIL|SKIP|WARN|INFO)$') { $rows += "[$s] $($c[0])  $($c[2]) :: $($c[3])" } }
    # The phase check: every phase the driver's own table planned wrote at least one result line; a session that never started has no phases.txt and FAILs by name.
    $planned = @()
    if (Test-Path "$W\$s\phases.txt") { $planned = @(Get-Content "$W\$s\phases.txt" -Encoding utf8 | Where-Object { $_ }) }
    if ($planned.Count -eq 0) { $rows += "[$s] FAIL  the driver wrote no phase table (phases.txt): this session never started"; $phaseSummary += "$s - no phases.txt"; continue }
    $silent = @($planned | Where-Object { $ph = $_; @($tsv | Where-Object { ($_ -split "`t")[1] -eq $ph }).Count -eq 0 })
    $counts = ($planned | ForEach-Object { $ph = $_; "$ph " + @($tsv | Where-Object { ($_ -split "`t")[1] -eq $ph }).Count }) -join ", "
    $rows += "[$s] $(if ($silent.Count -eq 0) { 'PASS' } else { 'FAIL' })  every phase of the driver's own table wrote at least one result line ($counts)$(if ($silent.Count) { ': no line from phase ' + ($silent -join ', ') })"
    $phaseSummary += "$s - $counts"
}
# ---- what only this script can read: the server's own files and logs (ids are never printed) ----
$logs = @(Get-ChildItem "$W\server-console-*.log", "$W\server-out\LogOutput-*.log" -ErrorAction SilentlyContinue)   # (not server-console.log: that one is the aggregate of the start-up lines)
function Find-InLogs([string]$text) { foreach ($l in $logs) { if (Select-String -Path $l.FullName -SimpleMatch $text -Quiet -ErrorAction SilentlyContinue) { return $true } }; return $false }
function Count-InLogs([string]$text) { $n = 0; foreach ($l in @(Get-ChildItem "$W\server-console-*.log" -ErrorAction SilentlyContinue)) { $n += @(Select-String -Path $l.FullName -SimpleMatch $text -ErrorAction SilentlyContinue).Count }; return $n }
$okVer = Find-InLogs "Received $Name version $Version and minimum version $Version from the client."
$oldVer = Find-InLogs "Received $Name version 0.0.0 and minimum version $Version from the client."
if ($okVer -and $oldVer) { $rows += "[rig] PASS  the server's own log shows ServerSync's version message from BOTH clients: this build ($Version) and the one that said 0.0.0" }
elseif (-not $ranToEnd -and -not ($okVer -or $oldVer)) { $rows += "[rig] SKIP  the server's log lines for ServerSync's version messages were not looked for: the run stopped early" }
else { $rows += "[rig] SKIP  NOT ASSESSED: the server's logs do not hold ServerSync's version message from both clients (this build: $okVer; the 0.0.0 one: $oldVer): the message is ServerSync's own Debug.Log" }
$cmds = Count-InLogs "executed command 'quest_bindzdo"
if ($cmds -ge 3) { $rows += "[rig] PASS  vanilla's own log on the server shows $cmds admin command(s) quest_bindzdo run for the client through RemoteCommand (the connection's id is not printed)" }
else { $rows += "[rig] SKIP  NOT ASSESSED: the server's log shows $cmds admin command(s) quest_bindzdo (3 are expected): vanilla's own ZLog line was not found" }
# MF1: an ORDINARY player's own cfg file after a whole session on a server whose Quest Book is Files: still the player's own value (Off).
# ServerSync keeps the server's values out of a non-admin's file (PreventSavingServerInfo; libs-Tools\ServerSync.cs:582 is the admin branch).
$cfgAfter = if (Test-Path "$ClientGame\BepInEx\config\$Guid.cfg") { (Get-Content "$ClientGame\BepInEx\config\$Guid.cfg" -Raw -Encoding utf8) } else { "" }
if (-not $ranToEnd) { $rows += "[rig] SKIP  MF1 an ordinary player's own cfg file after the session: not read, the run stopped early" }
elseif ($cfgAfter -match '(?m)^\s*Quest Book\s*=\s*Off\s*$') { $rows += "[rig] PASS  MF1 an ordinary player's own cfg file still says Quest Book = Off after a whole session on a server serving Files (the server's value was in force, not written into the file)" }
else { $line = ([regex]::Match($cfgAfter, '(?m)^\s*Quest Book\s*=.*$')).Value; $rows += "[rig] FAIL  MF1 an ordinary player's own cfg file after the session should still say Quest Book = Off; it says '$line'" }
# the quest file the server left on disk after its LAST stop
$qf = @(Get-ChildItem "$W\saves" -Recurse -Filter "*.questmod.json" -ErrorAction SilentlyContinue)
$state = @{}; if (Test-Path "$W\mp-state.txt") { foreach ($l in @(Get-Content "$W\mp-state.txt" -Encoding utf8)) { if ($l -match '^(\w+)=(.*)$') { $state[$Matches[1]] = $Matches[2] } } }
if ($qf.Count -eq 1 -and $state.ContainsKey("id")) {
    $okFile = $false; $why2 = ""
    try {
        $j = Get-Content $qf[0].FullName -Raw -Encoding utf8 | ConvertFrom-Json
        $givers = @($j.boundGivers.PSObject.Properties.Name)
        $chars = @($j.characters.PSObject.Properties)
        $mine = @($chars | Where-Object { $_.Name -like "*:$($state['id'])" -and $_.Name -notlike "*Steam_90000000000000002*" })
        $other = @($chars | Where-Object { $_.Name -like "*Steam_90000000000000002*" })
        $done = if ($mine.Count -eq 1) { @($mine[0].Value.done.PSObject.Properties.Name) } else { @() }
        $okFile = $givers.Count -eq 3 -and $mine.Count -eq 1 -and $done -contains "meadowstead_herald_news" -and $done -contains "meadowstead_tanner_hides" -and $other.Count -eq 1
        $why2 = "valid JSON; $($givers.Count) bound givers; the client's record found $($mine.Count)x under its character id, finished: $($done -join ', '); the second player's record found $($other.Count)x"
    } catch { $why2 = "not valid JSON: $($_.Exception.Message)" }
    $rows += "[rig] $(if ($okFile) { 'PASS' } else { 'FAIL' })  after the server's last stop the quest file on disk ($($qf[0].Name), $((Get-Item $qf[0].FullName).Length) bytes) holds the client's record with both finished quests, the second player's record and the three bound givers: $why2"
} elseif ($ranToEnd) { $rows += "[rig] FAIL  the quest file on disk after the server's last stop: $($qf.Count) file(s) named *.questmod.json under the save folder, and the client's character id $(if ($state.ContainsKey('id')) { 'is' } else { 'is NOT' }) known" }
else { $rows += "[rig] SKIP  the quest file on disk was not read: the run stopped early" }
$rows += "[rig] $(if ($leftAlive -eq 0) { 'PASS' } else { 'FAIL' })  no Valheim process from this rig's own game folders is left running when the rig ends ($leftAlive left)"
$rows += "[rig] $(if ($regOk) { 'PASS' } else { 'FAIL' })  the game's registry settings ($RegKey) are exactly as before"
$rows += "[rig] $(if ($realDiff.Count -eq 0) { 'PASS' } else { 'FAIL' })  the real game data ($($realBefore.Count) file(s)) is byte-identical before and after$(if ($realDiff.Count) { ': SAFETY VIOLATION ' + (($realDiff | Select-Object -First 3) -join ' | ') })"
Write-Text $Res $rows
$nPass = @($rows | Where-Object { $_ -match '\] PASS' }).Count
$nFail = @($rows | Where-Object { $_ -match '\] FAIL' }).Count
$nSkip = @($rows | Where-Object { $_ -match '\] SKIP' -and $_ -notmatch 'not selected' }).Count
$why = ""
function Has($file, $text) { (Test-Path $file) -and (Select-String -Path $file -SimpleMatch $text -Quiet) }
if (-not $ranToEnd) { $why = "the run stopped early (see rig.log)" }
elseif (-not (Has "$W\client-refuse\results.tsv" "M0 ")) { $why = "the refused client never reached its check (M0)" }
elseif (-not (Has "$W\client-play\results.tsv" "M16 state for the third session")) { $why = "the main client session never reached its last check (M16)" }
elseif (-not (Has "$W\client-again\results.tsv" "M22 ")) { $why = "the client after the restart never reached its last check (M22)" }
elseif (-not (@(Get-ChildItem "$W\server-out\results*.tsv" -ErrorAction SilentlyContinue | Where-Object { Has $_.FullName "MS3 " }).Count) -or -not (@(Get-ChildItem "$W\server-out\results*.tsv" -ErrorAction SilentlyContinue | Where-Object { Has $_.FullName "MS4 " }).Count)) { $why = "the server role never reached its own save and admin checks (MS3, MS4)" }
elseif (-not (Has "$W\server-out\stop-saved.txt" "saved")) { $why = "the server did not save on its last stop" }
elseif ($nSkip -gt 0) { $why = "$nSkip check(s) were not assessed" }
$nErr = 0
foreach ($f in @(Get-ChildItem "$W\client-*\LogOutput.log", "$W\server-out\LogOutput-*.log" -ErrorAction SilentlyContinue)) {
    $hits = @(Select-String -Path $f.FullName -Pattern '\[(Error|Fatal)|Exception' | Where-Object { $_.Line -notmatch 'RESULT' -and $_.Line -match "(?i)$([regex]::Escape($Name))|QuestMod|quests:" -and $_.Line -notmatch 'Quest AutoTest' })
    $nErr += $hits.Count
    $hits | Select-Object -First 5 | ForEach-Object { "    $($f.Directory.Name)\$($f.Name): $($_.Line)" }
}
Get-Content $Res -Encoding utf8
$phaseSummary | ForEach-Object { Write-Output "phases: $_" }
$v = if ($nFail -gt 0 -or $nErr -gt 0) { "FAIL" } elseif ($why) { "NOT ASSESSED" } else { "PASS" }
Write-Output ""
Write-Output "==== VERDICT: $v  ($nPass pass, $nFail fail, $nSkip not assessed of $($nPass + $nFail + $nSkip) checks; $nErr error lines naming the mod across the client and server logs)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output "     DLL sha256 $((Get-FileHash $ModDll).Hash.ToLower())$(if ($Staged) { ' (the STAGED DLL)' })"
Write-Output "     what this cannot show: two real clients at once, a second player's own input or screen, a client with no mod, an older DLL, a giver's range, a second human's judgement"
Write-Output "all output: $W"
Add-Text $Res "VERDICT: $v"
if (-not $Keep) { Remove-Item "$W\client-saves" -Recurse -Force -ErrorAction SilentlyContinue }
exit $(switch ($v) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
