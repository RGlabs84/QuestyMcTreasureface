# gate-run.ps1 [-WithScreen] [-Dry] : the quest mod's test chain, in the order of Order of Ops v1 (libs-Tools\ORDER-OF-OPS-v1.md).
# COPIED from AwayFromHome's tools\gate-run.ps1 (Fatty's Step function, hash line and NOT ASSESSED bookkeeping before it).
#
# ONE GATE JOB PER STEP: the chain is started plainly, each step is its own heavy.ps1 call with its own cap, the chain stops at the
# first step that does not pass, and the verdict is the worst step: FAIL over NOT ASSESSED over PASS. A step the chain did not
# run is NOT ASSESSED, by name, never a pass.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gate-run.ps1               steps 1 to 7
#   ... -WithScreen    adds step 8, the client autotest, and step 9, the two-player test (both take the screen: only on the owner's go)
#   ... -Dry           prints the plan and runs nothing
#
# Steps:
#   1 build, Release, warnings as errors (4G)          2 reference check, client then server (4G each)
#   3 offline: the translation checker, the reader and the server's rules (tools\quest-offline) (4G each)
#   4 stage the DLL and PDB (a copy, hashes compared)   5 build the driver (4G)
#   6 server smoke, with the driver in its server role (6G)
#   7 joint test: NOT APPLICABLE (see below)
#   8 client autotest (6G, screen)   9 two-player test: no rig yet (NOT ASSESSED)
#   10 pictures on a review page (a person)   11 design check (DESIGN.md + DESIGN-CHECK.tsv, by hand after the screen steps)
#   12 fold: nothing to fold yet, the mod has no package (NOT ASSESSED)
# After step 4 any rebuild starts the chain again from step 1.
param([switch]$WithScreen, [switch]$Dry)
$ErrorActionPreference = "Stop"
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$Gate = "$env:USERPROFILE\valheim-testbed\heavy.ps1"
$Dll = "$Mod\bin\Release\net48\QuestMod.dll"
$Pdb = "$Mod\bin\Release\net48\QuestMod.pdb"
$Staged = "$Mod\HexiumDist\plugins\QuestMod.dll"
$Info = Get-Content "$Mod\ModInfo.cs" -Raw -Encoding utf8
$Name = [regex]::Match($Info, 'const string Name = "([^"]+)"').Groups[1].Value
$Version = [regex]::Match($Info, 'const string Version = "([^"]+)"').Groups[1].Value
$Ev = "$env:USERPROFILE\valheim-testbed\autotest-questmod\chains\chain-" + (Get-Date -Format yyyyMMdd-HHmmss)
$SteamCl = "C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim_Data\Managed"
$SteamSv = "C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server\valheim_server_Data\Managed"
$PS = "powershell"; $PSArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File")

$script:ran = @(); $script:worst = "PASS"; $script:notRun = @()
function Rank($v) { switch ($v) { "FAIL" { 3 } "NOT ASSESSED" { 2 } default { 1 } } }
function Note($n, $what, $verdict, $detail) {
    $script:ran += "step $n $what : $verdict $detail"
    Write-Output ("[chain] step {0,-2} {1,-46} {2}  {3}" -f $n, $what, $verdict, $detail)
    if ((Rank $verdict) -gt (Rank $script:worst)) { $script:worst = $verdict }
}
function Finish($why) {
    if ($script:worst -eq "PASS" -and $script:notRun.Count -gt 0) { $script:worst = "NOT ASSESSED" }
    $sha = if (Test-Path $Staged) { (Get-FileHash $Staged).Hash.ToLower() } else { "none staged" }
    $line = "==== CHAIN: $($script:worst) at $why ($($script:ran.Count) step result(s) reported; $($script:notRun.Count) NOT ASSESSED: $($script:notRun -join '; ')); staged DLL sha256 $sha"
    Write-Output $line
    New-Item -ItemType Directory -Force $Ev | Out-Null
    [IO.File]::WriteAllText("$Ev\chain.txt", (($script:ran + $line) -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "evidence: $Ev\chain.txt"
    exit $(switch ($script:worst) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
}
# One step through the memory gate. $ok = the exit codes that are a PASS; 4 (the rigs' NOT ASSESSED) stops the chain too.
function Step($n, $what, $cap, $label, [string[]]$cmd, [int[]]$ok = @(0)) {
    if ($Dry) { Write-Output "[plan] step $n $what : heavy.ps1 $cap $label $($cmd -join ' ')"; return }
    # A native program may write a harmless note to stderr. Under ErrorActionPreference Stop, Windows PowerShell 5.1 turns such a
    # line into a terminating error at the 2>&1 below: the chain would die there and the gate would kill the job it was running,
    # with no END line in heavy.log (found by the ALICE worker, 2026-12-13). So the call runs under Continue, and pass or fail is
    # decided from the exit code alone.
    $eap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $out = & $PS @PSArgs $Gate $cap $label @cmd 2>&1 | Where-Object { "$_" -notmatch 'heavy\.ps1: waiting' }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $eap
    New-Item -ItemType Directory -Force $Ev | Out-Null
    $out | ForEach-Object { "$_" } | Add-Content "$Ev\step-$n-$label.log" -Encoding utf8
    $tail = ($out | Where-Object { "$_" -match 'VERDICT|failed of|Error\(s\)|Warning\(s\)|OK|MISSING' } | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | "
    if (-not $tail) { $tail = ($out | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | " }
    $verdict = if ($ok -contains $code) { "PASS" } elseif ($code -eq 4) { "NOT ASSESSED" } else { "FAIL" }
    Note $n $what $verdict "(exit $code) $tail"
    if ($verdict -ne "PASS") { Finish "step $n $what" }
}

Set-Location $Mod
Write-Output "[chain] $Name $($Version): screen $(if ($WithScreen) { 'ON' } else { 'off' }); evidence $Ev"

Step 1 "build, Release, warnings as errors" "4G" "quest-build" @("dotnet", "build", "QuestMod.csproj", "-c", "Release", "-nologo", "-v", "q", "-warnaserror")
Step 2 "reference check, client" "4G" "quest-refcheck" @("dotnet", "run", "--project", "$LT\refcheck", "-c", "Release", "--", $Dll, "--refs", $SteamCl, "--refs", $LT)
Step 2 "reference check, dedicated server" "4G" "quest-refcheck" @("dotnet", "run", "--project", "$LT\refcheck", "-c", "Release", "--", $Dll, "--refs", $SteamSv, "--refs", $LT)
Step 3 "offline: the translation checker" "4G" "quest-translations" @("python", "-I", "tools\check_translations.py")
Step 3 "offline: the reader and the server's rules" "4G" "quest-offline" @("dotnet", "run", "--project", "tools\quest-offline\QuestOffline.csproj", "-c", "Release")

if ($Dry) { Write-Output "[plan] step 4 stage the DLL and PDB into HexiumDist\plugins and compare hashes (no gate job: a copy)" }
else {
    New-Item -ItemType Directory -Force "$Mod\HexiumDist\plugins" | Out-Null
    Copy-Item $Dll, $Pdb "$Mod\HexiumDist\plugins\" -Force
    $a = (Get-FileHash $Dll).Hash; $b = (Get-FileHash $Staged).Hash
    $c = (Get-FileHash "$Mod\tools\quest-offline\bin\QuestMod.dll").Hash
    Note 4 "stage the DLL and PDB" $(if ($a -eq $b -and $a -eq $c) { "PASS" } else { "FAIL" }) "DLL sha256 $($a.ToLower()) (staged $($b.Substring(0,12).ToLower()), offline checks ran on $($c.Substring(0,12).ToLower()))"
    if ($a -ne $b -or $a -ne $c) { Finish "step 4 stage" }
}

Step 5 "build the driver" "4G" "quest-driver-build" @("dotnet", "build", "tools\quest-autotest\QuestAutoTest.csproj", "-c", "Release", "-nologo", "-v", "q", "-warnaserror")
Step 6 "server smoke + the driver's server role" "6G" "quest-server" (@($PS) + $PSArgs + @("tools\server-smoke.ps1"))

# Step 7 has nothing to run YET, and is said so by name (Order of Ops, section 2): the mod is built to work with VikingOS and
# Peons & Peasants through QuestingQuestAPI, but no build of either that calls it exists. When one does, its packed zip goes here.
$verdict7 = "not applicable in this run: no partner build that calls QuestingQuestAPI exists yet (VikingOS 0.13, Peons & Peasants 0.1.2); the joint rows are in docs\QUESTINGQUEST-API.md, section 9"
if ($Dry) { Write-Output "[plan] step 7 joint test: $verdict7" } else { $script:ran += "step 7 joint test : $verdict7"; Write-Output ("[chain] step 7  {0,-46} {1}" -f "joint test", $verdict7) }

if ($WithScreen) {
    Step 8 "client autotest (takes the screen)" "6G" "quest-client" (@($PS) + $PSArgs + @("tools\quest-autotest\run-autotest.ps1"))
} else {
    $script:notRun += "step 8 client autotest (needs -WithScreen and the owner's go)"
}
if ($WithScreen) {
    # Step 9 (2026-12-13): tools\run-mp.ps1, copied from Fatty's (Njord's before it): one real client joins a real server. 12G: a server
    # and a client at once. It takes the screen for about 15 minutes.
    Step 9 "two-player test (takes the screen)" "12G" "quest-mp" (@($PS) + $PSArgs + @("tools\run-mp.ps1"))
} else {
    $script:notRun += "step 9 two-player test (needs -WithScreen and the owner's go)"
}
$script:notRun += "step 10 pictures approved on a review page (a person; there is no store page yet)"
$script:notRun += "step 11 design check (DESIGN-CHECK.tsv against the screen step's results: by hand after it)"
$script:notRun += "step 12 fold and the hash check (the mod has no package and no fold script yet)"

if ($Dry) { exit 0 }
Finish "the end"
