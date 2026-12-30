$ErrorActionPreference = 'Stop'
$fxc = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\fxc.exe" |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $fxc) { throw 'Install the Windows SDK with fxc.exe.' }
foreach ($stage in @('vs','ps')) {
    & $fxc.FullName /nologo /O3 /T "${stage}_5_0" /E $stage.ToUpper() /Fo "$PSScriptRoot\$stage.cso" "$PSScriptRoot\Draw.hlsl"
    if ($LASTEXITCODE) { throw "Shader compilation failed ($stage)." }
}
