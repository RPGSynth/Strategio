param(
    [ValidateSet('Train','Stop','Status','Monitor','Evaluate')][string]$Mode = 'Train',
    [string]$Python = 'python',
    [string]$Run = (Join-Path $PSScriptRoot 'runs\duels'),
    [int]$Games = 1000000, [int]$Minutes = 120,
    [int]$Actors = 256, [int]$Threads = 12, [int]$Sims = 16,
    [int]$Seed = 3419, [ValidateRange(1,12)][int]$SearchEvery = 1,
    [switch]$Pipeline, [switch]$Turbo, [switch]$SquareOnly,
    [int]$MinSide = 8, [int]$MaxSide = 20, [int]$Port = 8756,
    [switch]$Background
)
$ErrorActionPreference = 'Stop'
if ($Turbo) {
    if (!$PSBoundParameters.ContainsKey('Actors')) { $Actors = 512 }
    if (!$PSBoundParameters.ContainsKey('SearchEvery')) { $SearchEvery = 12 }
    $Pipeline = $true
}
$Run = [System.IO.Path]::GetFullPath($Run)
$checkpoint = Join-Path $Run 'latest.pt'
$log = Join-Path $Run 'metrics.jsonl'
if ($Mode -eq 'Stop') {
    if (!(Test-Path -LiteralPath (Join-Path $Run 'pid'))) { Write-Output 'No active trainer recorded.'; return }
    Set-Content -LiteralPath (Join-Path $Run 'STOP') -Value 'stop'
    Write-Output "Stop requested. The trainer saves its current network after the next batch."
    return
}
if ($Mode -eq 'Status') {
    if (!(Test-Path -LiteralPath $log)) { Write-Output 'No game batches recorded yet.'; return }
    Get-Content -LiteralPath $log -Tail 1 | ConvertFrom-Json | Format-List
    return
}
$exe = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
if ($Mode -eq 'Monitor') {
    & $exe -u (Join-Path $PSScriptRoot 'monitor.py') --run $Run --port $Port
    return
}

if ($Mode -eq 'Train' -and (Test-Path -LiteralPath (Join-Path $Run 'pid'))) {
    $trainer = [int](Get-Content -LiteralPath (Join-Path $Run 'pid') -Raw)
    if (Get-Process -Id $trainer -ErrorAction SilentlyContinue) {
        Write-Output "Training already running. See http://127.0.0.1:$Port/"
        return
    }
}
# Resume and manual challenges should use the board distribution of this run.
$config = Join-Path $Run 'config.json'
if ((Test-Path -LiteralPath $checkpoint) -and (Test-Path -LiteralPath $config)) {
    $saved = Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
    if (!$PSBoundParameters.ContainsKey('MinSide') -and $saved.min_side) { $MinSide = $saved.min_side }
    if (!$PSBoundParameters.ContainsKey('MaxSide') -and $saved.max_side) { $MaxSide = $saved.max_side }
    if (!$PSBoundParameters.ContainsKey('SquareOnly')) { $SquareOnly = [bool]$saved.square_only }
}
& dotnet build (Join-Path $PSScriptRoot 'SelfPlay.csproj') -c Release
if ($LASTEXITCODE) { throw 'Failed to build the simulation worker.' }
$arguments = @('-u','train.py','--run',$Run,'--games',$Games,'--minutes',$Minutes,'--actors',$Actors,
               '--sims',$Sims,'--threads',$Threads,'--min-side',$MinSide,'--max-side',$MaxSide,
               '--port',$Port,'--seed',$Seed,'--search-every',$SearchEvery,
               '--eval-every',(1000 * $SearchEvery),'--save-every',(500 * [Math]::Min(4,$SearchEvery)),
               '--log-every',(50 * [Math]::Min(4,$SearchEvery)))
if ($Pipeline) { $arguments += '--pipeline' }
if ($SquareOnly) { $arguments += '--square-only' }
if ($Mode -eq 'Evaluate') { $arguments += '--evaluate' }
elseif (Test-Path -LiteralPath $checkpoint) { $arguments += '--resume' }
if ($Background) {
    if ($Mode -ne 'Train') { throw 'Only training can run in the background.' }
    New-Item -ItemType Directory -Force -Path $Run | Out-Null
    $arguments[3] = '"' + $Run + '"'
    $stdout = Join-Path $Run 'trainer.log'
    $stderr = Join-Path $Run 'error.log'
    $job = Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    Write-Output "Trainer PID $($job.Id). Monitor http://127.0.0.1:$Port/"
    Write-Output "Run directory $Run"
    return
}
Push-Location -LiteralPath $PSScriptRoot
try {
    & $exe @arguments
    if ($LASTEXITCODE) { throw 'Training process returned an error.' }
}
finally { Pop-Location }
