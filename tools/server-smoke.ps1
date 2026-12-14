# server-smoke.ps1 [-Wait SEC] : headless dedicated-server smoke for the quest mod on WINDOWS (9L checks included).
# COPIED from AwayFromHome's tools/server-smoke.ps1 (DvergrAllies', BlightedHeart's before it) and pointed at this mod.
#
# ALWAYS through the machine's gate:
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G quest-server <this file>
#
# Boots a private copy of the dedicated server (%USERPROFILE%\valheim-testbed\autotest-questmod\server-game) with BepInEx
# 5.4.2360 + QuestMod.dll (bin/), a fresh world, waits for it, lets zones settle 30 s, and stops it (a hidden Windows server cannot
# be sent Ctrl+C: the driver ends the server itself, see "the stop" below).
# THE STOP (S21, new 2026-12-13): a hidden Windows server cannot be sent Ctrl+C, so the driver, after it has written done.txt, ends the
# server the way its owner would: Application.Quit() from inside (QUEST_AUTOTEST_QUIT=1), which runs the game's own
# OnApplicationQuit -> Game.Shutdown -> ZNet.Shutdown and with it the mod's final quest-file write. The script waits up to 90 s for the
# server to leave by itself, then (and only then) kills it as before. After it is gone the script checks the quest file: written again
# by the shutdown (its time later than the one the driver recorded in shutdown-state.txt) and still valid, with A's finished quest. If the
# server does not leave in time, or the driver never got as far as the save, S21 is NOT ASSESSED and says why.
# THE REAL BOOK (S13 to S20): the run starts with Test Quests on (the test book, S1-S12); the driver then switches the server's own
# settings to the real book (Quest Book = Files, Test Quests off) and checks the quest folder, the character key, the admin commands,
# a whole quest, the world save file and a disconnect. The quest folder must NOT exist when the real book first starts, so the script
# never makes it and removes it first if this run's (always fresh) profile somehow holds one: the driver reports how many files that was.
# THE TREASURE MAPS AND THE GIVERS (S22 to S34, new 2026-12-13; the driver's PhaseServer.cs, after S20, with two new stand-in players, A an admin and B not): the spot
# chooser on the REAL world at every map level it has (each spot read against the rules again, the milliseconds per level), a map made by the admin's command and
# granted as a numbered grant, Read (a pin for the holder, refused for another), Blow (refused far away, raising a chest after the configured blows), Open (once, for the
# digger), the treasure file written by a world save; QuestingQuestAPI.RegisterGivers as another mod calls it, quest-sets.json with one bad entry, quest_sets, the marks
# frame, and the giver reach check at 7 m and 9 m. Each writes its own line; a line that never appears fails this smoke by name (the check just before the verdict).
# 9L: a Swedish translation override (one real key, one unknown) and a broken French file: the override must load, the broken
# file only warn. The registry (HKCU\Software\IronGate) is exported before and put back after.
# The server's own setting "Test Quests" is switched ON in this run's config file, so the server holds the test book, and the
# QuestAutoTest driver (tools\quest-autotest, build it first) rides along in its server role: the quest channel, who a
# player is, the server's decisions and its refusals, on stand-in connections. Its rows are merged into this smoke's checks;
# the server is stopped when the driver writes done.txt (or after -Wait).
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
param([int]$Wait = 420)
$ErrorActionPreference = 'Stop'
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$Steam = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server'
$Base = "$env:USERPROFILE\valheim-testbed\autotest-questmod"
$Game = "$Base\server-game"
$Pack = "$Base\pack\BepInExPack_Valheim"
$Dll = "$Mod\bin\Release\net48\QuestMod.dll"
$Drv = "$Mod\tools\quest-autotest\bin\QuestAutoTest.dll"
$Out = "$Base\server-" + (Get-Date -Format 'yyyyMMdd-HHmmss')
# the mod's name, id and version are read from the one file that holds them
$Info = Get-Content "$Mod\ModInfo.cs" -Raw -Encoding utf8
$Name = [regex]::Match($Info, 'const string Name = "([^"]+)"').Groups[1].Value
$Guid = [regex]::Match($Info, 'const string Guid = "([^"]+)"').Groups[1].Value
$Version = [regex]::Match($Info, 'const string Version = "([^"]+)"').Groups[1].Value
if (-not $Name -or -not $Guid -or -not $Version) { Write-Output 'smoke: could not read the name, id and version from ModInfo.cs'; exit 2 }
# the English dictionaries' own lines ({ "qst_key", "text" }, one per line)
$Tokens = 0
foreach ($f in Get-ChildItem "$Mod\Localization\English" -Filter *.cs) { $Tokens += ([regex]::Matches((Get-Content $f.FullName -Raw -Encoding utf8), '(?m)^\s*\{\s*"qst_\w+",\s*"')).Count }

foreach ($f in @($Dll, $Drv, "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip", "$Steam\valheim_server.exe")) { if (-not (Test-Path $f)) { Write-Output "smoke: missing $f"; exit 2 } }
# The source files the DLL is built from: the top folder's own files and every folder but the build output, the rigs, the art and docs, the
# review pages and .claude (other sessions' worktrees, and a junction into libs-Tools whose decompiles a recursive walk must never enter:
# 2026-12-13, a walk into it threw on a long path and stopped the rig before it started).
$srcFiles = @(Get-ChildItem $Mod -File | Where-Object { $_.Extension -in @('.cs', '.json') }) + @(Get-ChildItem $Mod -Directory | Where-Object { $_.Name -notmatch '^(bin|obj|tools|HexiumDist|art|docs|Unity|\.claude|\.git|review.*)$' } | ForEach-Object { Get-ChildItem $_.FullName -Include *.cs, *.json -Recurse -File -ErrorAction SilentlyContinue })
$newer = @($srcFiles | Where-Object { $_.LastWriteTime -gt (Get-Item $Dll).LastWriteTime })
if ($newer.Count) { Write-Output "smoke: $($newer[0].Name) is newer than the DLL - rebuild first"; exit 2 }
if ((Get-Item $Dll).LastWriteTime -gt (Get-Item $Drv).LastWriteTime -or @(Get-ChildItem "$Mod\tools\quest-autotest\src" -Filter *.cs | Where-Object { $_.LastWriteTime -gt (Get-Item $Drv).LastWriteTime }).Count) { Write-Output 'smoke: the QuestAutoTest driver is older than the mod or its source - rebuild the driver'; exit 2 }
if (@(Get-Process valheim_server -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'smoke: a valheim_server is already running: not starting'; exit 3 }

New-Item -ItemType Directory -Force $Out, "$Out\saves" | Out-Null
robocopy $Steam $Game /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Output "smoke: copying the server failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path $Pack)) { Expand-Archive "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip" (Split-Path $Pack) -Force }
Copy-Item "$Pack\winhttp.dll", "$Pack\doorstop_config.ini" $Game -Force

$Prof = "$Out\profile"
$tr = "$Prof\BepInEx\config\$Name\Translations"
foreach ($d in 'BepInEx\plugins\QuestMod', 'BepInEx\plugins\QuestAutoTest', 'BepInEx\patchers', 'BepInEx\config') { New-Item -ItemType Directory -Force "$Prof\$d" | Out-Null }
New-Item -ItemType Directory -Force "$tr\Swedish", "$tr\French" | Out-Null
Copy-Item "$Pack\BepInEx\core" "$Prof\BepInEx\" -Recurse
Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$Prof\BepInEx\config\"
Copy-Item $Dll, "$Mod\bin\Release\net48\QuestMod.pdb" "$Prof\BepInEx\plugins\QuestMod\"
Copy-Item $Drv "$Prof\BepInEx\plugins\QuestAutoTest\"
$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText("$tr\Swedish\test.json", "{ `"qst_accept`": `"Anta`", `"qst_not_a_key`": `"x`" }`n", $utf8)
[IO.File]::WriteAllText("$tr\French\broken.json", "{ `"qst_accept`": `"oops", $utf8)
# the SERVER's own setting, in this run's own config file: the test book is on for this server only
[IO.File]::WriteAllText("$Prof\BepInEx\config\$Guid.cfg", "[1 - Server]`n`nTest Quests = true`n", $utf8)
# The quest folder is made by the SERVER the first time the real book starts (the starter set is written then, S13); this script never makes
# it. The profile is new every run, so it is not there; if it ever is, it is cleared here and the driver says how many files that was.
$qFolder = "$Prof\BepInEx\config\$Name\quests"
$qCleared = 0
if (Test-Path $qFolder) { $qCleared = @(Get-ChildItem $qFolder -Recurse -File).Count; Remove-Item $qFolder -Recurse -Force }

$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$Port = @(2584, 2586, 2588, 2590) | Where-Object { $used -notcontains $_ -and $used -notcontains ($_ + 1) } | Select-Object -First 1
if (-not $Port) { Write-Output 'smoke: ports 2584-2591 are all in use'; exit 3 }
"date $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); $Name $Version (QuestMod.dll) sha256 $((Get-FileHash $Dll).Hash.ToLower()); driver sha256 $((Get-FileHash $Drv).Hash.ToLower()); port $Port" | Tee-Object "$Out\run-info.txt"

$env:SteamAppId = '892970'
$env:QUEST_AUTOTEST_OUT = "$Out\driver"
$env:QUEST_AUTOTEST_MODE = 'server'
$env:QUEST_AUTOTEST_TIMEOUT = "$Wait"
$env:QUEST_AUTOTEST_FOLDER_CLEARED = "$qCleared"
$env:QUEST_AUTOTEST_QUIT = '1'
$p = Start-Process -FilePath "$Game\valheim_server.exe" -WorkingDirectory $Game -PassThru -WindowStyle Hidden -ArgumentList @(
  '--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$Prof\BepInEx\core\BepInEx.Preloader.dll`"",
  '-nographics', '-batchmode', '-name', 'QuestSmoke', '-port', "$Port", '-world', 'QuestDedi', '-password', 'questsmoke1234',
  '-public', '0', '-savedir', "`"$Out\saves`"", '-logFile', "`"$Out\console.log`"")
Write-Output "smoke: server pid $($p.Id), port $Port, waiting up to ${Wait}s"
$ready = $false; $t0 = Get-Date
while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt $Wait) {
  Start-Sleep -Seconds 5
  if (Select-String -Path "$Out\console.log" -Pattern 'Game server connected|Done generating locations|Opened Steam server' -Quiet -ErrorAction SilentlyContinue) {
    $ready = $true; Write-Output "smoke: server up after ~$([int]((Get-Date) - $t0).TotalSeconds) s; waiting for the driver's server checks (and at least 30 s of settling)"
    Start-Sleep -Seconds 30
    while (-not $p.HasExited -and -not (Test-Path "$Out\driver\done.txt") -and ((Get-Date) - $t0).TotalSeconds -lt ($Wait + 120)) { Start-Sleep -Seconds 5 }
    break
  }
}
$doneSeen = Test-Path "$Out\driver\done.txt"
# "exited early" means the server left BEFORE the driver finished; a server that leaves after done.txt is the driver's own stop (S21).
$exitedEarly = $p.HasExited -and -not $doneSeen
$leftByItself = $false; $exitSeconds = -1
if ($doneSeen) {
  $t1 = Get-Date
  if (-not $p.HasExited) { [void]$p.WaitForExit(90000) }
  $leftByItself = $p.HasExited; $exitSeconds = [int]((Get-Date) - $t1).TotalSeconds
}
# A rig never returns while a game it started is alive (tools\stop-game.ps1): stop it, WAIT for it, then look for anything left.
. "$PSScriptRoot\stop-game.ps1"
$leftAlive = Stop-RigGame $p $Game
foreach ($v in 'SteamAppId', 'QUEST_AUTOTEST_OUT', 'QUEST_AUTOTEST_MODE', 'QUEST_AUTOTEST_TIMEOUT', 'QUEST_AUTOTEST_FOLDER_CLEARED', 'QUEST_AUTOTEST_QUIT') { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
$regDiff = @(Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg") | ForEach-Object { $_.InputObject })
$regKeys = @($regDiff | Where-Object { $_ -match '^"' } | ForEach-Object { ($_ -split '=')[0].Trim('"') } | Sort-Object -Unique)
$regForeign = @($regKeys | Where-Object { $_ -notmatch '^(unity\.player_session|unity_connect\.)' })
if ($regDiff.Count -gt 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
$regRestored = -not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))

$log = "$Prof\BepInEx\LogOutput.log"
$L = if (Test-Path $log) { Get-Content $log -Encoding utf8 } else { @() }
$mine = [regex]::Escape($Name) + '|QuestMod|quests:'
Write-Output "==== the mod's lines (BepInEx log)"
$L | Where-Object { $_ -match $mine -and $_ -notmatch 'Quest AutoTest' } | Select-Object -First 30
# The driver's own RESULT lines are reports, not errors: one of them says "no error or exception lines", and the first run of this
# smoke (2026-12-13) counted that sentence as an exception line naming the driver.
$allErrs = @($L | Where-Object { $_ -match '\[(Error|Fatal)|Exception|NullReference' -and $_ -notmatch 'Quest AutoTest\] RESULT ' })
$errs = @($allErrs | Where-Object { $_ -match ($mine + '|Quest AutoTest') })
Write-Output "==== $($allErrs.Count) error / exception line(s), $($errs.Count) naming the mod or its driver"
$allErrs | Group-Object | ForEach-Object { "  $($_.Count)x $($_.Name)" } | Select-Object -First 30

$loaded = @($L | Where-Object { $_ -match "$([regex]::Escape($Name)) v$([regex]::Escape($Version)) loaded: (\d+) of (\d+) patch classes applied, running as a dedicated server" })
$nMod = $loaded.Count
$patched = 0; $wanted = -1
if ($nMod -ge 1) { $m = [regex]::Match($loaded[0], 'loaded: (\d+) of (\d+) patch classes'); $patched = [int]$m.Groups[1].Value; $wanted = [int]$m.Groups[2].Value }
$patchFails = @($L | Where-Object { $_ -match 'failed to patch \w+' }).Count
$locLine = @($L | Where-Object { $_ -match 'Localization: \d+ languages' }) | Select-Object -First 1
$svOk = @($L | Where-Object { $_ -match 'Translation override loaded: Swedish/test\.json' }).Count -eq 1
$unkOk = @($L | Where-Object { $_ -match 'Swedish.test\.json: 1 unknown key\(s\) ignored' -and $_ -match '\[Warning' }).Count -eq 1
$brokenWarn = @($L | Where-Object { $_ -match 'French.broken\.json skipped' -and $_ -match '\[Warning' }).Count -eq 1
$locOk = $locLine -match 'Localization: 11 languages' -and $locLine -match 'Swedish 1' -and $locLine -match "of $Tokens tokens"
$tmpl = Test-Path "$Prof\BepInEx\config\$Name\Translations\TEMPLATE-English.json"
$bookOn = @($L | Where-Object { $_ -match 'quests: server ready, the test book is on \(3 test quests' }).Count -eq 1

$why = ''
if (-not (Test-Path $log)) { $why = 'no BepInEx log: BepInEx never started' }
elseif ($exitedEarly) { $why = 'the server exited by itself before it was stopped' }
elseif (-not $ready) { $why = "the world never came up within ${Wait}s" }
elseif ($nMod -eq 0) { $why = "no '$Name v$Version loaded' line for a dedicated server" }
$checks = @(
  @("$Name $Version loaded on a dedicated server, as a server (no windows)", ($nMod -eq 1)),
  @("every Harmony patch class a server needs applied ($patched of $wanted, $patchFails failed)", ($patchFails -eq 0 -and $patched -eq $wanted -and $wanted -ge 3)),
  @("9L: 11 languages (10 built in + the Swedish override) of $Tokens tokens: $locLine", [bool]$locOk),
  @('9L: Swedish override loaded', $svOk),
  @('9L: its unknown key ignored with a warning', $unkOk),
  @('9L: broken French file skipped with a warning', $brokenWarn),
  @('9L: TEMPLATE-English.json written beside the overrides', $tmpl),
  @('the server-owned setting Test Quests, switched on in this server''s config, put the test book in force', $bookOn),
  @("the driver's server checks finished ($(if (Test-Path "$Out\driver\done.txt") { (Get-Content "$Out\driver\done.txt" -Encoding utf8) -join '; ' } else { 'no done.txt' }))", (Test-Path "$Out\driver\done.txt")),
  @("0 error / exception lines naming the mod or its driver ($($errs.Count); $($allErrs.Count - $errs.Count) other)", ($errs.Count -eq 0)),
  @("registry $RegKey exactly as before ($(if ($regKeys.Count) { "the run wrote $($regKeys -join ', '); put back" } else { 'untouched' }))", $regRestored),
  @("no Valheim process from this rig's own game folder is left running when the run ends ($leftAlive left)", ($leftAlive -eq 0)),
  @("registry: no player setting written ($(if ($regForeign.Count) { $regForeign -join ', ' } else { 'only Unity session bookkeeping' }))", ($regForeign.Count -eq 0))
)
Write-Output '==== the driver, server role (driver.log)'
if (Test-Path "$Out\driver\driver.log") { Get-Content "$Out\driver\driver.log" -Encoding utf8 }
$rows = if (Test-Path "$Out\driver\results.tsv") { @(Get-Content "$Out\driver\results.tsv" -Encoding utf8 | Select-Object -Skip 1) } else { @() }
$nf = 0; $nna = 0; $nr = 0
foreach ($c in $checks) { if (-not $c[1]) { $nf++ }; Write-Output ("{0}  {1}" -f $(if ($c[1]) { 'PASS' } else { 'FAIL' }), $c[0]) }
foreach ($r in $rows) { $f = $r -split "`t"; if ($f[0] -eq 'INFO') { Write-Output ("INFO  {0} {1} :: {2}" -f $f[1], $f[2], $f[3]); continue }; $nr++; if ($f[0] -eq 'FAIL') { $nf++ } elseif ($f[0] -ne 'PASS') { $nna++ }; Write-Output ("{0}  {1} {2} :: {3}" -f $(if ($f[0] -eq 'SKIP') { 'NOT ASSESSED' } else { $f[0] }), $f[1], $f[2], $f[3]) }
# THE CHECKS THE DRIVER MUST REPORT: S1 to S20 and S22 to S34 (PhaseServer.cs; S21 is this script's own, below). One that never wrote a line (the driver stopped,
# threw, or skipped a step) is a failed check by name, not a shorter list that still passes. Every line the driver writes is counted above; this only adds the gap.
$expected = (@(1..20) + @(22..36)) | ForEach-Object { "S$_" }
$seen = @($rows | ForEach-Object { $f = $_ -split "`t"; if ($f.Count -ge 3 -and $f[2] -match '^(S\d+) ') { $Matches[1] } } | Sort-Object -Unique)
$missing = @($expected | Where-Object { $seen -notcontains $_ })
$nExtra = 0
if ($missing.Count -gt 0) { $nf++; $nExtra++; Write-Output "FAIL  the driver reported every expected server check, $($expected.Count - $missing.Count) of $($expected.Count) (never reported: $($missing -join ', '))" }
else { $nExtra++; Write-Output "PASS  the driver reported every expected server check, $($expected.Count) of $($expected.Count) (S1 to S20 and S22 to S36)" }

# S21, THE SHUTDOWN WRITE: the server was ended by the driver's own Application.Quit (the game's own shutdown). After it is gone, the quest
# file must have been written AGAIN (later than the time the driver recorded) and still be valid and hold A's finished quest.
$s21 = 'S21 the server ended by its own shutdown (Application.Quit) wrote the quest file once more'
$stateFile = "$Out\driver\shutdown-state.txt"
$state = if (Test-Path $stateFile) { @(Get-Content $stateFile -Encoding utf8) } else { @() }
$s21why = ''
if ($state.Count -lt 4 -or $state[0] -eq 'none') { $s21why = "the driver did not get as far as the real book's save (shutdown-state.txt: $(if ($state.Count) { $state[1] } else { 'missing' }))" }
elseif (-not $leftByItself) { $s21why = "the server did not leave by itself within ${exitSeconds}s of the driver's Application.Quit, so it was killed and its own shutdown did not finish" }
elseif ($exitedEarly) { $s21why = 'the server left before the driver finished' }
if ($s21why) { $nna++; $nExtra++; Write-Output "NOT ASSESSED  $s21 :: $s21why" }
else {
  $qpath = $state[0]; $ticksBefore = [int64]$state[1]; $keyA = $state[2]; $questId = $state[3]
  $exists = Test-Path $qpath
  $ticksAfter = if ($exists) { (Get-Item $qpath).LastWriteTimeUtc.Ticks } else { 0 }
  $text = if ($exists) { [IO.File]::ReadAllText($qpath) } else { '' }
  $valid = $false; try { $null = $text | ConvertFrom-Json; $valid = $true } catch { }
  $holds = $text.Contains($keyA) -and $text.Contains($questId)
  $logged = @($L | Where-Object { $_ -match 'the quest file was saved \(the world is shutting down\)' }).Count
  $moved = $ticksAfter -gt $ticksBefore
  $ok21 = $exists -and $moved -and $valid -and $holds
  $nExtra++; if (-not $ok21) { $nf++ }
  Write-Output ("{0}  {1} :: {2}; the file was last written {3:N1} s after the driver's own read of it (moved {4}), valid JSON {5}, holds A's record and {6} {7}; the mod logged the shutdown save {8}x; the server left {9}s after Application.Quit" -f $(if ($ok21) { 'PASS' } else { 'FAIL' }), $s21, $qpath, (($ticksAfter - $ticksBefore) / 1e7), $moved, $valid, $questId, $holds, $logged, $exitSeconds)
}
if (-not $why -and $nna -gt 0) { $why = "$nna server check(s) not assessed" }
if (-not $why -and $nr -eq 0) { $why = 'the driver reported no server checks' }
$n = $checks.Count + $nr + $nExtra
$v = if ($nf -gt 0) { 'FAIL' } elseif ($why) { 'NOT ASSESSED' } else { 'PASS' }
Write-Output "==== VERDICT: $v  ($nf failed, $nna not assessed of $n checks; ready=$ready)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output '     note: the shutdown save (S21) is checked only when the server left by its own Application.Quit; no client joined: the connections in the server checks are stand-ins, and the version handshake against a real client is not shown here'
Write-Output "     DLL sha256 $((Get-FileHash $Dll).Hash.ToLower())"
Write-Output "all output: $Out"
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
