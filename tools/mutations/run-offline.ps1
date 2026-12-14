# run-offline.ps1 <QuestOffline.exe> [timeout seconds]: runs the offline checks' program with a time limit, so that a mutant that makes the code loop
# forever is a result (exit 124) and not a hung job. Started by run-mutations.ps1 INSIDE the memory gate; prints the program's output
# and passes its exit code on. Never started on its own against the real build (the real offline run is `dotnet run --project tools\quest-offline`).
param([Parameter(Mandatory = $true)][string]$Exe, [int]$TimeoutSec = 300)
$ErrorActionPreference = "Stop"
$outFile = [IO.Path]::GetTempFileName(); $errFile = [IO.Path]::GetTempFileName()
try {
    $p = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -RedirectStandardOutput $outFile -RedirectStandardError $errFile -PassThru -NoNewWindow
    if (-not $p.WaitForExit($TimeoutSec * 1000)) {
        & taskkill /T /F /PID $p.Id | Out-Null
        Get-Content $outFile -Encoding UTF8 | Write-Output
        Write-Output "run-offline.ps1: the offline run did not end in $TimeoutSec s and was stopped"
        exit 124
    }
    $p.WaitForExit()
    Get-Content $outFile -Encoding UTF8 | Write-Output
    Get-Content $errFile -Encoding UTF8 | Select-Object -First 20 | ForEach-Object { Write-Output "stderr: $_" }
    exit $p.ExitCode
}
finally {
    Remove-Item $outFile, $errFile -Force -ErrorAction SilentlyContinue
}
