# run-autotest.ps1 [-Only LETTERS | -OnlyPhases LETTERS] [-ShotsOnly 01,02,04] [-Timeout SEC] [-Keep] [-Dry] [-JointPeons ZIP [-JointPeonsSha256 HEX]] [-Shots] [-ExtraPlugin DLL -ExtraPluginSha256 HEX]
#
#   -Only / -OnlyPhases LETTERS   which phases run besides A and W ("QUPRJ" = the quest loop, the windows, the API, the real book, the joint test). With -Shots the letter S is added; with -JointPeons the letter J is.
#                                 A COMBINED SESSION (2026-12-14, the last screen run): -Only QUPRJ -Shots -ShotsOnly 01,02,04 -JointPeons <zip> -ExtraPlugin <VikingOS.dll> -ExtraPluginSha256 <hex> (and -ExtraPatcher ...) -Timeout 3600.
#                                 The driver runs the letters in its own table's order (J before S), whatever order they are written in.
#                                 B is the notice board (PhaseB.cs, 2026-12-14): -Only B -Shots -ShotsOnly 05 is the one session that shows it end to end, shot 05 on the board and the two
#                                 review frames (review-board-menu from B7, review-board-placed from phase S) in the run's images folder.
#   -ShotsOnly 01,02,04   with -Shots: only those shots are staged and taken (QUEST_AUTOTEST_SHOTSONLY); R97 then expects only those pictures. Empty: all nine.
#   -Shots   runs ONLY phase S (the store page's nine screenshots, screenshots\shots.json) on the release build: QUEST_AUTOTEST_SHOTS=1, the phases A and W and S, a 1800 s timeout unless
#            -Timeout is given. The pictures and shots-taken.json go to <run>\shots\ (the run folder), NEVER into the repository's screenshots\ (the rig checks that it did not touch it):
#            the owner picks on a review page first (python tools\shots-to-review.py <run>), the integrator copies the picked files and records.
#
# The quest mod's unattended in-game test on WINDOWS. COPIED from AwayFromHome's tools/afh-autotest/run-autotest.ps1 (DvergrAllies' before it).
# The real Valheim client, WINDOWED 1920 x 1080 (Autotester Standard v2.2), single-player world,
# BepInEx 5.4.2360 + QuestMod.dll (pure BepInEx) + the QuestAutoTest driver. Phases: A boot, W world, Q the quest loop, U the windows, P the API, L ten languages, R the real book (files, bound givers, real items, German and Japanese).
#
# IT IS ONE HEAVY JOB (a game client): one at a time on this machine, and only with the owner's go.
#
# What it never touches:
#   - the Steam install: the client is MIRRORED to %USERPROFILE%\valheim-testbed\autotest-questmod\client-game, and BepInEx (winhttp.dll) goes only there;
#   - any Gale profile, any real save: the driver sends every character and world to <run>\saves (Utils.SetSaveDataPath) and refuses to run otherwise;
#   - the game's settings in the registry (HKCU\Software\IronGate): exported before and put back after, then compared;
#   - checked independently: every file under AppData\LocalLow\IronGate and Steam's userdata\*\892970 is hashed before and after.
#
# -JointPeons ZIP: the JOINT TEST with Peons & Peasants (Order of Ops v1 step 7; use tools\run-joint.ps1, which calls this with the defaults). The zip is Peons'
#   FOLDED package: its sha256 must be -JointPeonsSha256 (default: the 0.1.2 refold of 2026-12-14, a272e660...) or nothing is run; its plugins\ folder is
#   unpacked into the test client's private copy beside QuestMod.dll (BepInEx\plugins\PeonsPeasants\), never Peons' source build. The switch runs ONLY phase J
#   (QUEST_AUTOTEST_ONLY=J; A and W always run) and sets QUEST_JOINT_PEONS (selects phase J), QUEST_JOINT_PEONS_VERSION (the zip's manifest) and
#   QUEST_JOINT_PEONS_DLL_SHA (the sha256 of the DLL inside). Without the switch nothing of this runs and phase J writes one "not selected" line.
# Exit: 0 PASS, 1 FAIL, 2 setup error (nothing run), 3 not safe to start, 4 NOT ASSESSED (did not finish, or checks skipped).
param([Alias("OnlyPhases")][string]$Only = "", [string]$ShotsOnly = "", [int]$Timeout = 1200, [switch]$Keep, [switch]$Dry, [string]$JointPeons = "", [string]$JointPeonsSha256 = "a272e660677ec1cc52891df9a2bbc179e4acc14abf4c7bc95bb4d9eeed2ed817", [switch]$Shots, [string]$ExtraPlugin = "", [string]$ExtraPluginSha256 = "", [string]$ExtraPatcher = "", [string]$ExtraPatcherSha256 = "")
$Zip = ""
$ErrorActionPreference = "Stop"
if ($ShotsOnly -and -not $Shots) { Write-Output "-ShotsOnly needs -Shots"; exit 2 }
$ShotsOnlyNums = @()
if ($ShotsOnly) {
    foreach ($tok in ($ShotsOnly -split "[,; ]+" | Where-Object { $_ })) {
        if ($tok -notmatch "^0?[1-9]$") { Write-Output "-ShotsOnly '$tok' is not a shot number 1 to 9 (use 01,02,04)"; exit 2 }
        $ShotsOnlyNums += [int]$tok
    }
    $ShotsOnlyNums = @($ShotsOnlyNums | Sort-Object -Unique)
    $ShotsOnly = ($ShotsOnlyNums | ForEach-Object { "{0:00}" -f $_ }) -join ","
}
if ($Shots) {
    if (-not $Only) { $Only = "S" } elseif ($Only -notmatch "S") { $Only = $Only + "S" }
    if (-not $PSBoundParameters.ContainsKey("Timeout")) { $Timeout = 1800 }
}

$Here = $PSScriptRoot
$Mod = (Resolve-Path "$Here\..\..").Path
$LT = (Resolve-Path @("$Mod\..\libs-Tools", "$Mod\..\..\..\..\libs-Tools") -ErrorAction SilentlyContinue | Select-Object -First 1).Path   # beside the repo, or four levels up from a git worktree (.claude\worktrees\<name>)
$BepZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$SteamClient = "C:\Program Files (x86)\Steam\steamapps\common\Valheim"
$Base = "$env:USERPROFILE\valheim-testbed\autotest-questmod"
$ClientGame = "$Base\client-game"
$Pack = "$Base\pack"
$ModDll = "$Mod\bin\Release\net48\QuestMod.dll"
$JointPack = "$Base\joint-peons-pack"


$DriverDll = "$Here\bin\QuestAutoTest.dll"
$Info = Get-Content "$Mod\ModInfo.cs" -Raw -Encoding utf8
$Name = [regex]::Match($Info, 'const string Name = "([^"]+)"').Groups[1].Value
$Version = [regex]::Match($Info, 'const string Version = "([^"]+)"').Groups[1].Value
if (-not $Name -or -not $Version) { Write-Output 'could not read the name and version from ModInfo.cs'; exit 2 }
$Ts = Get-Date -Format yyyyMMdd-HHmmss
$Run = "$Base\runs\$Ts"
$Results = "$Run\results-rig.txt"

function Log($text) { $line = "[rig $(Get-Date -Format HH:mm:ss)] $text"; Write-Output $line; Add-Content "$Run\rig.log" $line -Encoding utf8 }
function Check($id, $what, [bool]$ok, $why = "") {
    $line = if ($ok) { "PASS`trig`t$id $what`t" } else { "FAIL`trig`t$id $what`t$why" }
    Write-Output ($line -replace "`t", "  "); Add-Content $Results $line -Encoding utf8
}

# ---- preflight (nothing changes before these pass) ------------------------------------------------------------------------------------------------
$need = @($BepZip, "$SteamClient\valheim.exe", $DriverDll)
if ($Zip) { $need += $Zip } else { $need += $ModDll }
foreach ($f in $need) { if (-not (Test-Path $f)) { Write-Output "missing $f"; exit 2 } }
# The source files the DLL is built from: the top folder's own files and every folder but the build output, the rigs, the art and docs, the
# review pages and .claude (other sessions' worktrees, and a junction into libs-Tools whose decompiles a recursive walk must never enter:
# 2026-12-13, a walk into it threw on a long path and stopped the rig before it started).
$srcFiles = @(Get-ChildItem $Mod -File | Where-Object { $_.Extension -in @('.cs', '.json') }) + @(Get-ChildItem $Mod -Directory | Where-Object { $_.Name -notmatch '^(bin|obj|tools|HexiumDist|art|docs|Unity|\.claude|\.git|review.*)$' } | ForEach-Object { Get-ChildItem $_.FullName -Include *.cs, *.json -Recurse -File -ErrorAction SilentlyContinue })
$newer = @($srcFiles | Where-Object { $_.LastWriteTime -gt (Get-Item $ModDll).LastWriteTime })
if (-not $Zip -and $newer.Count -gt 0) { Write-Output "the mod source is newer than $ModDll ($($newer[0].Name)): rebuild first"; exit 2 }
$newerDrv = @(Get-ChildItem "$Here\src" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $DriverDll).LastWriteTime })
if ($newerDrv.Count -gt 0) { Write-Output "the driver source is newer than $DriverDll ($($newerDrv[0].Name)): rebuild first"; exit 2 }
if (-not (Get-Process steam -ErrorAction SilentlyContinue)) { Write-Output "REFUSING: Steam is not running (the game cannot start SteamAPI without it)"; exit 3 }
$foreign = @(Get-Process valheim, valheim_server -ErrorAction SilentlyContinue)
if ($foreign.Count -gt 0) { Write-Output "REFUSING: a Valheim client or server is already running (pid $($foreign.Id -join ', ')): the owner may be playing, or another job is running"; exit 3 }
$freeMb = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)
if ($freeMb -lt 6000) { Write-Output "REFUSING: only $freeMb MB of RAM free (the client needs about 3 GB, plus room for the desktop)"; exit 3 }
# ---- the joint test: the Peons zip, checked and unpacked (read-only on the zip; the unpacked copy is in the rig's own folder) -------------------------------
$JointVersion = ""; $JointDllSha = ""
if ($JointPeons) {
    if (-not (Test-Path $JointPeons)) { Write-Output "missing the Peons package $JointPeons"; exit 2 }
    $zipSha = (Get-FileHash $JointPeons -Algorithm SHA256).Hash.ToLower()
    if ($zipSha -ne $JointPeonsSha256.ToLower()) { Write-Output "REFUSING: the Peons package $JointPeons has sha256 $zipSha, not the expected $($JointPeonsSha256.ToLower()) (pass -JointPeonsSha256 only when the owner or the integrator says the package was refolded)"; exit 2 }
    if (Test-Path $JointPack) { Remove-Item $JointPack -Recurse -Force }
    Expand-Archive $JointPeons $JointPack -Force
    if (-not (Test-Path "$JointPack\plugins\PeonsPeasants.dll") -or -not (Test-Path "$JointPack\manifest.json")) { Write-Output "the Peons package holds no plugins\PeonsPeasants.dll and manifest.json"; exit 2 }
    $JointVersion = [regex]::Match((Get-Content "$JointPack\manifest.json" -Raw -Encoding utf8), '"version_number"\s*:\s*"([^"]+)"').Groups[1].Value
    $JointDllSha = (Get-FileHash "$JointPack\plugins\PeonsPeasants.dll" -Algorithm SHA256).Hash.ToLower()
    if (-not $JointVersion) { Write-Output "the Peons package's manifest.json has no version_number"; exit 2 }
    # the joint run plays phase J, and S with -Shots (the owner's "1 to 2 last full runs", 2026-12-14), and any other letters given with -Only (A and W always run); every other phase is one "not selected" line
    if ($Only -notmatch "J") { $Only = $Only + "J" }
    if ($Shots -and $Only -notmatch "S") { $Only = $Only + "S" }
}
$modShown = if ($Zip) { "package $Zip" } else { $ModDll }
Write-Output "$Name $Version ($modShown, sha256 $((Get-FileHash $ModDll).Hash.ToLower()), driver $((Get-FileHash $DriverDll).Hash.Substring(0,12)), phases $(if ($Only) { "A W $Only" } else { 'all' }), timeout ${Timeout}s, $freeMb MB free"
if ($JointPeons) { Write-Output "JOINT TEST with Peons & Peasants $JointVersion (package $JointPeons, sha256 $((Get-FileHash $JointPeons -Algorithm SHA256).Hash.ToLower()), its DLL sha256 $JointDllSha)" }
if ($Dry) { exit 0 }

New-Item -ItemType Directory -Force $Run, "$Run\saves" | Out-Null
New-Item -ItemType File -Force $Results | Out-Null
Log "run $Ts"

# ---- private game copy, BepInEx, the mods ---------------------------------------------------------------------------------------------------------
Log "mirroring the client into $ClientGame (first time: a few GB; afterwards only what changed)"
robocopy $SteamClient $ClientGame /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Log "copying the client failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path "$Pack\BepInExPack_Valheim")) { Expand-Archive $BepZip $Pack -Force }
$bp = "$Pack\BepInExPack_Valheim"
Copy-Item "$bp\winhttp.dll", "$bp\doorstop_config.ini" $ClientGame -Force
if (Test-Path "$ClientGame\BepInEx") { Remove-Item "$ClientGame\BepInEx" -Recurse -Force }
New-Item -ItemType Directory -Force "$ClientGame\BepInEx\config", "$ClientGame\BepInEx\plugins\QuestMod", "$ClientGame\BepInEx\plugins\QuestAutoTest" | Out-Null
Copy-Item "$bp\BepInEx\core" "$ClientGame\BepInEx\" -Recurse -Force
Copy-Item "$bp\BepInEx\config\BepInEx.cfg" "$ClientGame\BepInEx\config\" -Force
Copy-Item $ModDll, "$Mod\bin\Release\net48\QuestMod.pdb" "$ClientGame\BepInEx\plugins\QuestMod\" -Force
Copy-Item $DriverDll "$ClientGame\BepInEx\plugins\QuestAutoTest\" -Force
if ($JointPeons) {
    New-Item -ItemType Directory -Force "$ClientGame\BepInEx\plugins\PeonsPeasants" | Out-Null
    Copy-Item "$JointPack\plugins\*" "$ClientGame\BepInEx\plugins\PeonsPeasants\" -Recurse -Force
    $installed = (Get-FileHash "$ClientGame\BepInEx\plugins\PeonsPeasants\PeonsPeasants.dll" -Algorithm SHA256).Hash.ToLower()
    Check "R97-peons-package" "the Peons & Peasants plugins in the game copy are the folded package's (version $JointVersion, DLL sha256 $($JointDllSha.Substring(0, 12))..., installed $($installed.Substring(0, 12))...)" ($installed -eq $JointDllSha) "the installed DLL differs from the one in the package"
}
# -ExtraPlugin: one more mod's DLL loaded beside this one for a combined run (2026-12-14: VikingOS's release DLL with the joint and shots run).
# Refused unless its sha256 is the one given; recorded as R99.
if ($ExtraPlugin) {
    if (-not (Test-Path $ExtraPlugin)) { Write-Output "missing the extra plugin $ExtraPlugin"; exit 2 }
    $exSha = (Get-FileHash $ExtraPlugin -Algorithm SHA256).Hash.ToLower()
    if (-not $ExtraPluginSha256 -or $exSha -ne $ExtraPluginSha256.ToLower()) { Write-Output "REFUSING: the extra plugin $ExtraPlugin has sha256 $exSha, not the expected '$ExtraPluginSha256'"; exit 2 }
    $exName = [IO.Path]::GetFileNameWithoutExtension($ExtraPlugin)
    New-Item -ItemType Directory -Force "$ClientGame\BepInEx\plugins\$exName" | Out-Null
    Copy-Item $ExtraPlugin "$ClientGame\BepInEx\plugins\$exName\" -Force
    $exPdb = [IO.Path]::ChangeExtension($ExtraPlugin, ".pdb"); if (Test-Path $exPdb) { Copy-Item $exPdb "$ClientGame\BepInEx\plugins\$exName\" -Force }
    $exInstalled = (Get-FileHash "$ClientGame\BepInEx\plugins\$exName\$([IO.Path]::GetFileName($ExtraPlugin))" -Algorithm SHA256).Hash.ToLower()
    Check "R99-extra-plugin" "the extra plugin $exName in the game copy is the one given (sha256 $($exSha.Substring(0, 12))..., installed $($exInstalled.Substring(0, 12))...)" ($exInstalled -eq $exSha)
}
# -ExtraPatcher: that mod's BepInEx preloader patcher, placed in BepInEx\patchers (where the preloader loads patchers from), refused unless its sha256
# is the one given; recorded as R99b.
if ($ExtraPatcher) {
    if (-not (Test-Path $ExtraPatcher)) { Write-Output "missing the extra patcher $ExtraPatcher"; exit 2 }
    $pSha = (Get-FileHash $ExtraPatcher -Algorithm SHA256).Hash.ToLower()
    if (-not $ExtraPatcherSha256 -or $pSha -ne $ExtraPatcherSha256.ToLower()) { Write-Output "REFUSING: the extra patcher $ExtraPatcher has sha256 $pSha, not the expected '$ExtraPatcherSha256'"; exit 2 }
    New-Item -ItemType Directory -Force "$ClientGame\BepInEx\patchers" | Out-Null
    Copy-Item $ExtraPatcher "$ClientGame\BepInEx\patchers\" -Force
    $pInstalled = (Get-FileHash "$ClientGame\BepInEx\patchers\$([IO.Path]::GetFileName($ExtraPatcher))" -Algorithm SHA256).Hash.ToLower()
    Check "R99b-extra-patcher" "the extra preloader patcher $([IO.Path]::GetFileName($ExtraPatcher)) in BepInEx\patchers is the one given (sha256 $($pSha.Substring(0, 12))..., installed $($pInstalled.Substring(0, 12))...)" ($pInstalled -eq $pSha)
}
Get-ChildItem "$ClientGame\BepInEx\plugins" -Recurse -Filter *.dll | Get-FileHash | ForEach-Object { "$($_.Hash)  $($_.Path)" } | Set-Content "$Run\dll.sha256"

# ---- safety baseline: the real game data and the registry -----------------------------------------------------------------------------------------
$RealData = @("$env:USERPROFILE\AppData\LocalLow\IronGate") + @(Get-ChildItem "C:\Program Files (x86)\Steam\userdata" -Directory -ErrorAction SilentlyContinue | ForEach-Object { "$($_.FullName)\892970" } | Where-Object { Test-Path $_ })
function Hash-Real { $rows = foreach ($d in $RealData) { if (Test-Path $d) { Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName -ErrorAction SilentlyContinue).Hash)  $($_.FullName)" } } }; @($rows | Sort-Object) }
$realBefore = Hash-Real
$realBefore | Set-Content "$Run\real-data-before.txt"
$RegKey = "HKCU\Software\IronGate"
$hadReg = $false
cmd /c "reg query `"$RegKey`" >nul 2>&1"
if ($LASTEXITCODE -eq 0) { cmd /c "reg export `"$RegKey`" `"$Run\registry-before.reg`" /y >nul 2>&1"; $hadReg = $true }
Log "safety baseline: $($realBefore.Count) real game-data file(s) hashed in $($RealData.Count) folder(s); registry $RegKey $(if ($hadReg) { 'exported' } else { 'absent' })"

# The repository's screenshots\ folder is never written by a shots run: hashed here, compared after.
$ShotsBefore = @(Get-ChildItem "$Mod\screenshots" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName).Hash)  $($_.FullName)" } | Sort-Object)

# ---- the run --------------------------------------------------------------------------------------------------------------------------------------
$client = $null; $finished = $false
try {
    $env:SteamAppId = "892970"
    $env:QUEST_AUTOTEST_OUT = $Run
    $env:QUEST_AUTOTEST_TIMEOUT = "$Timeout"
    $env:QUEST_EXPECT_VERSION = $Version
    $env:QUEST_AUTOTEST_ONLY = $Only
    $env:QUEST_AUTOTEST_SAVEDIR = "$Run\saves"
    $env:QUEST_AUTOTEST_TRANSLATIONS = "$Mod\Translations"
    if ($JointPeons) { $env:QUEST_JOINT_PEONS = $JointPeons; $env:QUEST_JOINT_PEONS_VERSION = $JointVersion; $env:QUEST_JOINT_PEONS_DLL_SHA = $JointDllSha }
    if ($Shots) {
        $env:QUEST_AUTOTEST_SHOTS = "1"
        $env:QUEST_AUTOTEST_SHOTSONLY = $ShotsOnly
        $env:QUEST_AUTOTEST_SHOTSJSON = "$Mod\screenshots\shots.json"
        $env:QUEST_AUTOTEST_DLLSHA256 = (Get-FileHash $ModDll).Hash.ToLower()
    }
    $cliArgs = @("--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$ClientGame\BepInEx\core\BepInEx.Preloader.dll`"",
        "-screen-fullscreen", "0", "-screen-width", "1920", "-screen-height", "1080", "-logFile", "`"$Run\Player.log`"")
    $client = Start-Process "$ClientGame\valheim.exe" -ArgumentList $cliArgs -WorkingDirectory $ClientGame -PassThru
    Log "started the client (pid $($client.Id)); waiting for $Run\done.txt (up to $($Timeout + 180) s)"
    $t0 = Get-Date
    $doneAt = $null
    while (-not $client.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt ($Timeout + 180)) {
        if (-not $doneAt -and (Test-Path "$Run\done.txt")) { $doneAt = Get-Date; $finished = $true; Log "results written after $([int]((Get-Date) - $t0).TotalSeconds) s; letting the game log out and quit" }
        if ($doneAt -and ((Get-Date) - $doneAt).TotalSeconds -gt 120) { Log "the game did not quit 120 s after its results: stopping it"; break }
        Start-Sleep -Seconds 2
    }
    if (-not $finished -and (Test-Path "$Run\done.txt")) { $finished = $true }
    if (-not $client.HasExited) {
        if (-not $doneAt) { Log "no results after $($Timeout + 180) s: stopping the game" }
        $client.CloseMainWindow() | Out-Null
        if (-not $client.WaitForExit(20000)) { $client.Kill(); $client.WaitForExit(10000) | Out-Null }
    }
    Log "the client exited"
}
finally {
    $ErrorActionPreference = "Continue"
    # A rig never returns while a game it started is alive (tools\stop-game.ps1): stop it, WAIT for it, then look for anything left.
    . "$Mod\tools\stop-game.ps1"
    $leftAlive = Stop-RigGame $client $ClientGame
    Check "R94-no-game-left" "no Valheim process from this rig's own game folder is left running when the run ends ($leftAlive left)" ($leftAlive -eq 0) "$leftAlive still alive after 60 s"
    foreach ($v in "SteamAppId", "QUEST_AUTOTEST_OUT", "QUEST_AUTOTEST_TIMEOUT", "QUEST_EXPECT_VERSION", "QUEST_AUTOTEST_ONLY", "QUEST_AUTOTEST_SAVEDIR", "QUEST_AUTOTEST_TRANSLATIONS", "QUEST_JOINT_PEONS", "QUEST_JOINT_PEONS_VERSION", "QUEST_JOINT_PEONS_DLL_SHA", "QUEST_AUTOTEST_SHOTS", "QUEST_AUTOTEST_SHOTSONLY", "QUEST_AUTOTEST_SHOTSJSON", "QUEST_AUTOTEST_DLLSHA256") { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
    Copy-Item "$ClientGame\BepInEx\LogOutput.log" "$Run\LogOutput.log" -ErrorAction SilentlyContinue
    if ($hadReg) {
        cmd /c "reg export `"$RegKey`" `"$Run\registry-after-run.reg`" /y >nul 2>&1"
        $changed = [bool](Compare-Object (Get-Content "$Run\registry-before.reg") (Get-Content "$Run\registry-after-run.reg" -ErrorAction SilentlyContinue))
        cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"
        cmd /c "reg import `"$Run\registry-before.reg`" >nul 2>&1"
        cmd /c "reg export `"$RegKey`" `"$Run\registry-restored.reg`" /y >nul 2>&1"
        $same = -not (Compare-Object (Get-Content "$Run\registry-before.reg") (Get-Content "$Run\registry-restored.reg"))
        Check "R92-registry" "the game's registry settings ($RegKey) are exactly as before ($(if ($changed) { 'the run wrote to them; put back from the export' } else { 'untouched' }))" $same "the restored export differs; see $Run\registry-*.reg"
    } else {
        $exists = $false; cmd /c "reg query `"$RegKey`" >nul 2>&1"; if ($LASTEXITCODE -eq 0) { $exists = $true; cmd /c "reg export `"$RegKey`" `"$Run\registry-created.reg`" /y >nul 2>&1"; cmd /c "reg delete `"$RegKey`" /f >nul 2>&1" }
        Check "R92-registry" "the game's registry settings ($RegKey) did not exist before and do not now$(if ($exists) { ' (the run created them; removed)' })" $true
    }
    $realAfter = Hash-Real
    $realAfter | Set-Content "$Run\real-data-after.txt"
    $diff = @(Compare-Object $realBefore $realAfter | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    Check "R90-real-data" "the real game data ($($realBefore.Count) file(s) under AppData\LocalLow\IronGate and Steam Cloud's 892970) is byte-identical before and after" ($diff.Count -eq 0) ("SAFETY VIOLATION: " + (($diff | Select-Object -First 5) -join " | "))
}

# ---- the shots, checked by the rig itself (not the driver's word) ----
if ($Shots) {
    $ShotsAfter = @(Get-ChildItem "$Mod\screenshots" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName).Hash)  $($_.FullName)" } | Sort-Object)
    Check "R98-repo-screenshots-untouched" "the repository's screenshots\ folder is byte-identical before and after ($($ShotsBefore.Count) file(s)): the pictures wait for the owner's review" (-not (Compare-Object $ShotsBefore $ShotsAfter)) "the folder changed during the run"
    $rec = $null
    if (Test-Path "$Run\shots\shots-taken.json") { $rec = Get-Content "$Run\shots\shots-taken.json" -Raw -Encoding utf8 | ConvertFrom-Json }
    $planned = @((Get-Content "$Mod\screenshots\shots.json" -Raw -Encoding utf8 | ConvertFrom-Json).shots)
    if ($ShotsOnlyNums.Count -gt 0) { $planned = @($planned | Where-Object { (Split-Path $_.file -Leaf) -match "^(\d+)-" -and ($ShotsOnlyNums -contains [int]$Matches[1]) }) }
    $okFiles = 0; $why = @()
    foreach ($pl in $planned) {
        $name = Split-Path $pl.file -Leaf
        # @(if ...) and not "$x = if ... { @(one) }": a pipeline that yields ONE record unrolls it to the bare object, which has no .Count (PS 5.1), so every shot read "has no record" (run 20261214-061519: "0 of 9").
        $one = @(if ($rec) { @($rec.shots) | Where-Object { $_.file -eq $pl.file } })
        if ($one.Count -ne 1) { $why += "$name has no record"; continue }
        $f = "$Run\shots\$name"
        if (-not (Test-Path $f)) { $why += "$name was not written"; continue }
        if ((Get-FileHash $f).Hash.ToLower() -ne $one[0].sha256) { $why += "$name does not match its recorded sha256"; continue }
        if (-not (Test-Path "$Run\shots\orig\$([IO.Path]::GetFileNameWithoutExtension($name)).png")) { $why += "$name has no 1920x1080 original beside it"; continue }
        $okFiles++
    }
    Check "R97-shots-written" "every planned picture$(if ($ShotsOnlyNums.Count -gt 0) { " asked for (-ShotsOnly $ShotsOnly)" }) is in <run>\shots\ with a record, its recorded sha256 is the file's hash and its full frame is kept ($okFiles of $($planned.Count))" ($okFiles -eq $planned.Count -and $planned.Count -gt 0) ($why -join "; ")
    if ($rec) { Write-Output "shots: $(@($rec.shots).Count) taken, $(@($rec.shots | Where-Object { $_.frame_ok }).Count) with every frame check holding; $Run\shots\shots-taken.json" }
}

# ---- report ---------------------------------------------------------------------------------------------------------------------------------------
$errs = @(Select-String -Path "$Run\LogOutput.log" -Pattern "\[(Error|Fatal)|Exception|Feature Lost" -ErrorAction SilentlyContinue | Where-Object { $_.Line -notmatch "RESULT" } | ForEach-Object { $_.Line })
if (-not $Keep) { Remove-Item "$Run\saves" -Recurse -Force -ErrorAction SilentlyContinue }
$rows = @()
if (Test-Path "$Run\results.tsv") { $rows += @(Get-Content "$Run\results.tsv" -Encoding utf8 | Select-Object -Skip 1) }
$rows += @(Get-Content $Results -Encoding utf8)
$p = @($rows | Where-Object { $_ -match "^PASS`t" }).Count
$f = @($rows | Where-Object { $_ -match "^FAIL`t" }).Count
$s = @($rows | Where-Object { $_ -match "^SKIP`t" -and $_ -notmatch "not selected" }).Count
# The driver prints its own phase table at the start (phases.txt). A phase in that table that wrote no result line at all is a FAIL,
# by name: a count that knows only some phases cannot catch a phase nothing counts (ALICE's lesson, 2026-12-13).
$silent = @()
if (Test-Path "$Run\phases.txt") {
    $table = @(Get-Content "$Run\phases.txt" -Encoding utf8 | Where-Object { $_ })
    foreach ($ph in $table) { if (@($rows | Where-Object { ($_ -split "`t")[1] -eq $ph }).Count -eq 0) { $silent += $ph } }
    $perPhase = ($table | ForEach-Object { $ph = $_; "$ph " + @($rows | Where-Object { ($_ -split "`t")[1] -eq $ph }).Count }) -join ', '
    Check "R96-every-phase-reported" "every phase of the driver's own table wrote at least one result line ($perPhase)" ($silent.Count -eq 0) ("no line from phase " + ($silent -join ', '))
} else { Check "R96-every-phase-reported" "the driver wrote its phase table (phases.txt)" $false "no phases.txt in the run folder" }
$rows = @(); if (Test-Path "$Run\results.tsv") { $rows += @(Get-Content "$Run\results.tsv" -Encoding utf8 | Select-Object -Skip 1) }; $rows += @(Get-Content $Results -Encoding utf8)
$p = @($rows | Where-Object { $_ -match "^PASS`t" }).Count
$f = @($rows | Where-Object { $_ -match "^FAIL`t" }).Count
$why = ""
if (-not $finished) { $why = "no done.txt: the run never finished" }
elseif ((Get-Content "$Run\done.txt" -Raw) -match "overall timeout|safety refusal") { $why = (Get-Content "$Run\done.txt" -Raw).Trim() }
elseif ($p + $f -eq 0) { $why = "0 checks reported a result" }
elseif ($s -gt 0) { $why = "$s check(s) were skipped" }
Write-Output ""
Write-Output "==== results ($Run\results.txt)"
if (Test-Path "$Run\results.txt") { Get-Content "$Run\results.txt" -Encoding utf8 }
Get-Content $Results -Encoding utf8 | ForEach-Object { $_ -replace "`t", "  " }
Write-Output ""
Write-Output "==== $($errs.Count) error line(s) in LogOutput.log"
$errs | Select-Object -First 30
$verdict = if ($f -gt 0) { "FAIL" } elseif ($why) { "NOT ASSESSED" } else { "PASS" }
Write-Output ""
Write-Output "==== VERDICT: $verdict  ($p pass, $f fail, $s skipped of $($p + $f + $s) checks; $($errs.Count) error lines)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output "     DLL sha256 $((Get-FileHash $ModDll).Hash.ToLower())"
Write-Output "all output: $Run"
if ($Shots) { Write-Output "next: python tools\shots-to-review.py `"$Run`"   (builds review-shots-<run>\ for the owner; nothing is published, nothing is copied into screenshots\)" }
Add-Content "$Run\results.txt" "VERDICT: $verdict" -Encoding utf8
exit $(if ($f -gt 0) { 1 } elseif ($why) { 4 } else { 0 })
