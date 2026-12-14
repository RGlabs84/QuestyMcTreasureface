# run-mutations.ps1 [-Only id,id] [-Dry] [-KeepTemp] [-TimeoutSec n]
# The mutation driver: shows each important offline check FAILING when its fix is taken out of the shipping engine (design section 15.1:
# "every new test shown to fail without its fix"). PORTED from VALtimaOnline's tools\VALtima.Quests.Tests\run-mutations.sh + mutations.py
# (49 mutations; milestone 1's hand-over listed them as NOT ASSESSED until this driver existed). Written for Windows with the memory gate.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\mutations\run-mutations.ps1
#   ... -Only game-day-is-a-real-day,kill-radius-ignored     only those
#   ... -Dry          prints the plan and starts nothing
#   ... -KeepTemp     leaves the temp copy for a look (there is no junction in it; it can simply be deleted)
#
# HOW IT WORKS (nothing here ever edits the real tree):
#   1. the source is COPIED to <evidence>\root\mod (the project, Quests, Translations, docs, HexiumDist for G2, tools\quest-offline; no .git, .claude, bin, obj, art).
#      NO JUNCTION (studio rule since 2026-12-13): both builds get -p:LibsTools=<the real libs-Tools> instead, so nothing in the temp copy
#      can lead a recursive delete into the real libs-Tools;
#   2. BASELINE: the unmutated copy is built (QuestMod, then QuestOffline) and its offline run must PASS, or nothing is judged (exit 2);
#   3. for each mutation in mutations.py: its edits are made in the COPY (exit 3 from mutations.py = the code moved = NOT ASSESSED, by name),
#      the mod is built (ONE gated incremental build, `heavy.ps1 4G quest-mutant dotnet build ...`), the mutated DLL is put beside the
#      prebuilt offline program, and the offline program runs against it (gated, with a time limit). The mutation is KILLED when every
#      check name it lists is in a FAIL line of that run, SURVIVED when one stayed green. The copy's files are then put back from the real
#      tree (guaranteed: a `finally`), and at the end the copy is compared with the real tree by hash;
#   4. one verdict, with the count: "N killed of M". FAIL if any survived; NOT ASSESSED if none survived but one could not be judged
#      (its edit no longer applies, the mutant does not build, the DLL did not change, the run did not finish); PASS only when all are killed.
#      Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2 or 3 could not run.
# The mutant builds run with TreatWarningsAsErrors=false: a mutant such as `if (false) return ...` leaves unreachable code, and the shipped build
# is not what is being tested here (the shipped build and its offline run are steps 1 and 3 of the chain). Each mutant costs one build and
# one offline run (the whole rig: groups E, K, C, V, T, P, G, S, R, B, Q, A; there is no per-group run).
param([string[]]$Only = @(), [switch]$Dry, [switch]$KeepTemp, [int]$TimeoutSec = 300, [string]$LibsTools = "")
$ErrorActionPreference = "Stop"
$Src = (Resolve-Path "$PSScriptRoot\..\..").Path
$Py = (Get-Command python).Source
$Muts = "$PSScriptRoot\mutations.py"
$Gate = "$env:USERPROFILE\valheim-testbed\heavy.ps1"
$LtPath = $null
foreach ($cand in @("$Src\..\libs-Tools", "$Src\..\..\..\..\libs-Tools")) { if (Test-Path "$cand\CURRENT-GAME-VERSION.md") { $LtPath = (Resolve-Path $cand).Path; break } }
if ($LibsTools) { $LtPath = $LibsTools }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$stamp = Get-Date -Format yyyyMMdd-HHmmss
$Ev = "$env:USERPROFILE\valheim-testbed\autotest-questmod\mutations\$stamp"
$Root = "$Ev\root"; $Mod = "$Root\mod"
$PS = "powershell"; $PSArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File")

function Fail-Setup($code, $why) { Write-Output "run-mutations.ps1: $why"; exit $code }
if (-not (Test-Path $Gate)) { Fail-Setup 3 "the memory gate is missing: $Gate" }
if (-not $LtPath -or -not (Test-Path "$LtPath\CURRENT-GAME-VERSION.md")) { Fail-Setup 3 "libs-Tools does not resolve from $Src (..\libs-Tools, or four levels up from a .claude\worktrees\<name> worktree); pass -LibsTools <path>" }

# ---- the list --------------------------------------------------------------------------------------------------------------------------------
$all = @(& $Py -I $Muts list | ForEach-Object { ($_ -split "`t")[0] })
if ($all.Count -eq 0) { Fail-Setup 3 "mutations.py listed nothing" }
$todo = if ($Only.Count -gt 0) { $Only = @($Only | ForEach-Object { $_ -split "," } | Where-Object { $_ }); $bad = @($Only | Where-Object { $all -notcontains $_ }); if ($bad.Count -gt 0) { Fail-Setup 2 "no such mutation: $($bad -join ', ')" }; @($all | Where-Object { $Only -contains $_ }) } else { $all }
Write-Output "[mutations] $($todo.Count) of $($all.Count) mutation(s) from $Src; evidence $Ev"
if ($Dry) {
    Write-Output "[plan] copy the source to $Mod; builds get -p:LibsTools=$LtPath (no junction)"
    Write-Output "[plan] baseline: heavy.ps1 4G quest-mutant dotnet build QuestMod.csproj ...; dotnet build QuestOffline.csproj ...; heavy.ps1 4G quest-mutant-run run-offline.ps1 (must PASS)"
    foreach ($id in $todo) { Write-Output ("[plan] {0,-44} edit the copy; build (4G); offline run (4G); killed when {1}" -f $id, ((& $Py -I $Muts expect $id) -join " | ")) }
    exit 0
}

# ---- one step through the memory gate ----------------------------------------------------------------------------------------------------------
# A native program may write a note to stderr; under Stop, Windows PowerShell 5.1 turns it into a terminating error and the gate would kill
# the job with no END line. So the call runs under Continue and pass or fail is decided from the exit code alone (as gate-run.ps1 does).
function Gate([string]$cap, [string]$label, [string[]]$cmd, [string]$log) {
    $eap = $ErrorActionPreference; $ErrorActionPreference = "Continue"
    $out = @(& $PS @PSArgs $Gate $cap $label @cmd 2>&1 | Where-Object { "$_" -notmatch 'heavy\.ps1: waiting' } | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $ErrorActionPreference = $eap
    [IO.File]::WriteAllLines($log, [string[]]$out, $utf8)
    return @{ Code = $code; Out = $out }
}

function Tree-Hash([string]$dir) {
    $sb = New-Object System.Text.StringBuilder
    foreach ($f in (Get-ChildItem $dir -Recurse -File | Sort-Object FullName)) { [void]$sb.Append($f.FullName.Substring($dir.Length)).Append(":").Append((Get-FileHash $f.FullName).Hash).Append("`n") }
    $bytes = $utf8.GetBytes($sb.ToString())
    return ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)) -replace "-", "").ToLower()
}

function Remove-Temp {
    if (-not (Test-Path $Root)) { return }
    $links = @(Get-ChildItem $Root -Recurse -Force -Attributes ReparsePoint -ErrorAction SilentlyContinue)
    if ($links.Count -gt 0) { Write-Output "run-mutations.ps1: a link is left in the temp copy ($($links[0].FullName)); NOT deleting it"; return }
    Remove-Item $Root -Recurse -Force
}

New-Item -ItemType Directory -Force $Ev | Out-Null
# The offline rig finds libs-Tools (the game's assembly for C28-C29, the asset data for Z63) by walking up from its folder; the temp copy has none beside
# it and no junction, so the rig is told where it is (the gate's child process inherits this).
$env:QUEST_LIBS_TOOLS = $LtPath
$srcBefore = Tree-Hash "$Src\Quests"
$results = New-Object System.Collections.ArrayList
$verdictOut = $null

try {
    # ---- 1. the copy ---------------------------------------------------------------------------------------------------------------------------
    New-Item -ItemType Directory -Force $Mod | Out-Null
    & robocopy $Src $Mod /E /XD .git .claude bin obj art tools Unity screenshots-review "review*" /XF *.user /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Fail-Setup 3 "robocopy of the source failed ($LASTEXITCODE)" }
    # the notice board's bundle is embedded in the DLL from art\notice-board\bundle (QuestMod.csproj); without it the copy's DLL has no art and NB9/NB10 fail
    & robocopy "$Src\art\notice-board\bundle" "$Mod\art\notice-board\bundle" /E /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Fail-Setup 3 "robocopy of the board's bundle failed ($LASTEXITCODE)" }
    & robocopy "$Src\tools\quest-offline" "$Mod\tools\quest-offline" /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Fail-Setup 3 "robocopy of tools\quest-offline failed ($LASTEXITCODE)" }
    $same0 = (Tree-Hash "$Src\Quests") -eq (Tree-Hash "$Mod\Quests")
    if (-not $same0) { Fail-Setup 3 "the temp copy of Quests differs from the source before any edit" }

    # ---- 2. the baseline -----------------------------------------------------------------------------------------------------------------------
    $buildArgs = @("build", "QuestMod.csproj", "-c", "Release", "-nologo", "-v", "q", "-p:TreatWarningsAsErrors=false", "-p:LibsTools=$LtPath")
    Set-Location $Mod
    Write-Output "[baseline] building the unmutated copy (first build: restore and a full compile)"
    $b = Gate "4G" "quest-mutant" (@("dotnet") + $buildArgs) "$Ev\baseline-build.log"
    if ($b.Code -ne 0) { Write-Output ($b.Out | Select-Object -Last 8); Fail-Setup 2 "the unmutated copy does not build (exit $($b.Code)); see $Ev\baseline-build.log" }
    $dll = "$Mod\bin\Release\net48\QuestMod.dll"
    $baseSha = (Get-FileHash $dll).Hash.ToLower()
    $b = Gate "4G" "quest-mutant" @("dotnet", "build", "tools\quest-offline\QuestOffline.csproj", "-c", "Release", "-nologo", "-v", "q", "-p:LibsTools=$LtPath") "$Ev\baseline-offline-build.log"
    if ($b.Code -ne 0) { Write-Output ($b.Out | Select-Object -Last 8); Fail-Setup 2 "the offline program does not build (exit $($b.Code)); see $Ev\baseline-offline-build.log" }
    $offBin = "$Mod\tools\quest-offline\bin"
    $exe = "$offBin\QuestOffline.exe"
    if (-not (Test-Path $exe)) { Fail-Setup 2 "no QuestOffline.exe at $exe" }
    $runCmd = (@($PS) + $PSArgs + @("$PSScriptRoot\run-offline.ps1", $exe, "$TimeoutSec"))
    $b = Gate "4G" "quest-mutant-run" $runCmd "$Ev\baseline-run.log"
    $vline = @($b.Out | Where-Object { $_ -match '==== VERDICT' }) | Select-Object -Last 1
    if ($b.Code -ne 0 -or -not $vline -or $vline -notmatch 'VERDICT: PASS') { Write-Output ($b.Out | Where-Object { $_ -match 'FAIL' } | Select-Object -First 10); Fail-Setup 2 "the unmutated copy's offline run is not a PASS (exit $($b.Code): $vline); nothing can be judged; see $Ev\baseline-run.log" }
    Write-Output "[baseline] PASS: $vline; QuestMod.dll sha256 $baseSha"
    $naLines = @($b.Out | Where-Object { $_ -match 'NOT ASSESSED' })
    if ($naLines.Count -gt 0) { Write-Output "[baseline] WARNING: $($naLines.Count) check line(s) in the baseline run say NOT ASSESSED (a mutation that depends on them cannot be killed):"; $naLines | ForEach-Object { Write-Output "    $_" } }

    # ---- 3. the mutations ----------------------------------------------------------------------------------------------------------------------
    $n = 0
    foreach ($id in $todo) {
        $n++
        $files = @(& $Py -I $Muts files $id)
        $expect = @(& $Py -I $Muts expect $id)
        $verdict = "NOT ASSESSED"; $detail = ""
        try {
            $ap = @(& $Py -I $Muts apply $Mod $id)
            if ($LASTEXITCODE -eq 3) { $detail = "does not apply: " + ($ap -join " "); throw [System.OperationCanceledException]::new("na") }
            if ($LASTEXITCODE -ne 0) { $detail = "mutations.py apply failed ($LASTEXITCODE): " + ($ap -join " "); throw [System.OperationCanceledException]::new("na") }
            $b = Gate "4G" "quest-mutant" (@("dotnet") + $buildArgs) "$Ev\$id-build.log"
            if ($b.Code -ne 0) {
                $err = @($b.Out | Where-Object { $_ -match 'error' } | Select-Object -First 2) -join " | "
                $detail = "the mutated code does not build: $err"
                throw [System.OperationCanceledException]::new("na")
            }
            $mutSha = (Get-FileHash $dll).Hash.ToLower()
            if ($mutSha -eq $baseSha) { $detail = "the mutated build is byte-identical to the baseline (the edit changed no code)"; throw [System.OperationCanceledException]::new("na") }
            Copy-Item $dll "$offBin\QuestMod.dll" -Force
            $r = Gate "4G" "quest-mutant-run" $runCmd "$Ev\$id-run.log"
            $fails = @($r.Out | Where-Object { $_ -match '^\s*FAIL' })
            $vl = @($r.Out | Where-Object { $_ -match '==== VERDICT' }) | Select-Object -Last 1
            $lacking = @($expect | Where-Object { $e = $_; -not (@($fails | Where-Object { $_.Contains($e) }).Count -gt 0) })
            if ($lacking.Count -eq 0 -and $fails.Count -gt 0) {
                $verdict = "killed"; $detail = "$($fails.Count) failing line(s); e.g. `"$($expect[0])`""
            }
            elseif (-not $vl -and $r.Code -ne 0) {
                $detail = "the offline run did not finish (exit $($r.Code)) and these names never failed: " + ($lacking -join " | ")
                if ($lacking.Count -eq 0) { $verdict = "killed" }
            }
            else {
                $verdict = "survived"; $detail = "these checks stayed green: " + ($lacking -join " | ")
            }
        }
        catch [System.OperationCanceledException] { }
        finally {
            foreach ($f in $files) { Copy-Item "$Src\$($f -replace '/', '\')" "$Mod\$($f -replace '/', '\')" -Force }   # the copy is put back from the real tree
        }
        [void]$results.Add([pscustomobject]@{ Id = $id; Verdict = $verdict; Detail = $detail })
        Write-Output ("[{0,2}/{1}] {2,-44} {3,-12} {4}" -f $n, $todo.Count, $id, $verdict, $detail)
    }

    # ---- 4. the proof that nothing was left behind --------------------------------------------------------------------------------------------
    $restored = (Tree-Hash "$Src\Quests") -eq (Tree-Hash "$Mod\Quests")
    $srcAfter = (Tree-Hash "$Src\Quests") -eq $srcBefore
    Write-Output "[proof] the copy's Quests tree equals the real tree after the last restore: $restored; the real Quests tree is unchanged by this run: $srcAfter"
}
finally {
    Set-Location $Src
    if ($KeepTemp) { Write-Output "[temp] kept: $Root (no junction in it; delete the folder when done)" } else { Remove-Temp }
}

$killed = @($results | Where-Object { $_.Verdict -eq "killed" })
$survived = @($results | Where-Object { $_.Verdict -eq "survived" })
$na = @($results | Where-Object { $_.Verdict -eq "NOT ASSESSED" })
$tsv = @("id`tverdict`tdetail") + @($results | ForEach-Object { "$($_.Id)`t$($_.Verdict)`t$($_.Detail)" })
[IO.File]::WriteAllLines("$Ev\results.tsv", [string[]]$tsv, $utf8)
$word = if ($survived.Count -gt 0 -or -not $restored -or -not $srcAfter) { "FAIL" } elseif ($na.Count -gt 0) { "NOT ASSESSED" } else { "PASS" }
$line = "==== VERDICT: $word  ($($killed.Count) killed of $($results.Count) mutations; $($survived.Count) survived$(if ($survived.Count) { ': ' + ($survived.Id -join ', ') }); $($na.Count) not assessed$(if ($na.Count) { ': ' + ($na.Id -join ', ') }); baseline QuestMod.dll sha256 $baseSha)"
Write-Output $line
[IO.File]::AppendAllText("$Ev\results.tsv", $line + "`n", $utf8)
Write-Output "evidence: $Ev\results.tsv"
exit $(switch ($word) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
