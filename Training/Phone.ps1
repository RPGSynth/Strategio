param(
    [ValidateSet('Start','Stop','Link')][string]$Mode = 'Start',
    [switch]$Watch,
    [string]$Python = 'python',
    [string]$Run = (Join-Path $PSScriptRoot 'runs\duels'),
    [string]$Cloudflared,
    [string]$Packages,
    [int]$Port = 8760,
    [ValidateRange(1,48)][int]$Hours = 12
)
$ErrorActionPreference = 'Stop'
$Run = [System.IO.Path]::GetFullPath($Run)
$dir = Join-Path $Run 'phone'
$pidFile = Join-Path $dir 'pid'
$online = $false
if (Test-Path -LiteralPath $pidFile) {
    $id = [int](Get-Content -Raw -LiteralPath $pidFile)
    if (Get-Process -Id $id -ErrorAction SilentlyContinue) { $online = $true }
}
if ($Mode -eq 'Stop') {
    if ($online) { Set-Content -LiteralPath (Join-Path $dir 'STOP') -Value 'stop' }
    Write-Output 'Phone play will close. Training is unaffected.'
    return
}
if ($Mode -eq 'Link') {
    if (!$online) { throw 'Phone play is offline.' }
    $link = Join-Path $dir 'link.txt'
    if (!(Test-Path -LiteralPath $link)) { $link = Join-Path $dir 'local.txt' }
    $address = Get-Content -LiteralPath $link -Raw
    if ($address.StartsWith("https://")) {
        try {
            $page = Invoke-WebRequest -UseBasicParsing -Uri $address.Split('#')[0] -MaximumRedirection 0 -TimeoutSec 6
            if ($page.StatusCode -ne 200 -or !$page.Content.Contains("Strategio")) { throw "Still connecting" }
        } catch { Write-Warning "The remote address is not ready yet. Allow several minutes and retry this same link." }
    }
    if ($Watch) { $address = $address.Replace("/#", "/?watch=1#") }
    Write-Output $address
    return
}
if ($online) { Write-Output "Phone play is already running. Use -Mode Link."; return }
if (!(Test-Path -LiteralPath (Join-Path $Run 'latest.pt'))) { throw 'Wait for self-play to save its first policy.' }
$exe = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
& dotnet build (Join-Path $PSScriptRoot 'PhoneEngine\PhoneEngine.csproj') -c Release
if ($LASTEXITCODE) { throw 'Game engine build failed.' }
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$arguments = @('-u','phone.py','--run',('"' + $Run + '"'),'--port',$Port,'--hours',$Hours)
$link = Join-Path $dir 'local.txt'
if ($Cloudflared) {
    $tunnel = (Get-Command $Cloudflared -CommandType Application | Select-Object -First 1).Source
    $arguments += @('--cloudflared',('"' + $tunnel + '"'))
    $link = Join-Path $dir 'link.txt'
}
$previous = $env:PYTHONPATH
try {
    if ($Packages) { $env:PYTHONPATH = (Resolve-Path -LiteralPath $Packages).Path }
    $job = Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $dir 'server.log') -RedirectStandardError (Join-Path $dir 'error.log')
}
finally { $env:PYTHONPATH = $previous }
for ($i=0; $i -lt 100; $i++) {
    Start-Sleep -Milliseconds 250
    if ($job.HasExited) { throw "Phone server exited. See $dir\error.log and tunnel.log." }
    if ((Test-Path -LiteralPath $link) -and (Test-Path -LiteralPath $pidFile) -and [int](Get-Content -LiteralPath $pidFile -Raw) -eq $job.Id) {
        Write-Output "Game running for up to $Hours hours. Private address in $link"
        if ($Cloudflared) { Write-Output "Allow a few minutes for the public address to start working." }
        return
    }
}
Write-Output "Waiting for a connection. Check $dir for logs."
