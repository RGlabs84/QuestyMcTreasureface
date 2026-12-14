# run-joint.ps1 [-Zip PATH] [-Sha256 HEX] [-Timeout SEC] [-Keep] [-Dry] : the quest mod's JOINT TEST with Peons & Peasants (Order of Ops v1 step 7;
# Autotester Standard v2.2). A THIN WRAPPER: it calls tools\quest-autotest\run-autotest.ps1 -JointPeons <zip>, which is the real client (windowed 1920 x 1080,
# single-player world, QuestMod + the folded Peons & Peasants package's plugins + the driver) running phase J alone (tools\quest-autotest\src\PhaseJ.cs).
# The Peons zip is read-only: its sha256 is checked (refused on a mismatch), its plugins\ are unpacked into the test client's private copy.
# Default zip: Peons & Peasants 0.1.2's folded package, sha256 a272e660... (the refold of 2026-12-14; the DLL inside, 5e1389d2..., is unchanged by it).
#
# ALWAYS through the gate (a game client: one heavy job), from the mod folder, and only on the owner's go (it takes over the screen for minutes):
#     powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G quest-joint powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-joint.ps1
# Needs: Steam running, QuestMod built (bin\Release\net48) and the driver built AFTER it. Exit codes as run-autotest.ps1: 0 PASS, 1 FAIL, 2 setup error,
# 3 not safe to start, 4 NOT ASSESSED. Results: %USERPROFILE%\valheim-testbed\autotest-questmod\runs\<stamp>\ .
param([string]$Zip = (Join-Path $PSScriptRoot "..\..\PeonsPeasants\HexiumDist\PeonsPeasants-v0.1.2.zip"),
      [string]$Sha256 = "a272e660677ec1cc52891df9a2bbc179e4acc14abf4c7bc95bb4d9eeed2ed817",
      [int]$Timeout = 900, [switch]$Keep, [switch]$Dry)
$ErrorActionPreference = "Stop"
$runner = Join-Path $PSScriptRoot "quest-autotest\run-autotest.ps1"
$args2 = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $runner, "-JointPeons", $Zip, "-JointPeonsSha256", $Sha256, "-Timeout", "$Timeout")
if ($Keep) { $args2 += "-Keep" }
if ($Dry) { $args2 += "-Dry" }
& powershell.exe @args2
exit $LASTEXITCODE
