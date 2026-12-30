param([string]$Editor='C:\Unity\2022.3.50f1\Editor', [string]$Assemblies)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$data=Join-Path $Editor 'Data'
$refs=@("$data\NetStandard\ref\2.1.0\netstandard.dll")
$refs+=(Get-ChildItem "$data\Managed\UnityEngine\UnityEngine*.dll").FullName
$refs+=(Get-ChildItem "$data\NetStandard\compat\2.1.0\shims" -Recurse -Filter *.dll).FullName
$sources=(Get-ChildItem "$root\Assets\Strategio" -Filter *.cs).FullName
$sources+="$root\Assets\scripts\Palette\RandomPolyomino.cs"
if ($Assemblies) {
    $refs+=@("$Assemblies\Unity.TextMeshPro.dll","$Assemblies\UnityEngine.UI.dll")
    $sources=(Get-ChildItem "$root\Assets\scripts" -Recurse -Filter *.cs).FullName
    $sources+=(Get-ChildItem "$root\Assets\Strategio" -Filter *.cs).FullName
}
$out=Join-Path $env:TEMP "Strategio-check-$PID.dll"
& dotnet "$data\DotNetSdkRoslyn\csc.dll" /nologo /target:library /nostdlib /langversion:9 /define:UNITY_5_3_OR_NEWER,UNITY_EDITOR "/out:$out" "/reference:$($refs -join ',')" $sources
if($LASTEXITCODE) {throw 'The Unity API compile check failed.'}
Remove-Item -LiteralPath $out
Write-Output 'Unity C# API check passed.'
