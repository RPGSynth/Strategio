param([string]$Destination = (Join-Path $PSScriptRoot '..\Builds\Strategio'))
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
& dotnet publish "$PSScriptRoot\Strategio.csproj" -c Release -r win-x64 --self-contained true -o $Destination -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if($LASTEXITCODE) {throw 'Publish failed.'}

$notices=Join-Path $Destination 'Notices'
New-Item $notices -ItemType Directory -Force | Out-Null
Copy-Item "$root\LICENSE-dm-*.txt","$root\ThirdParty.txt" -Destination $notices
$deps=Get-Content "$PSScriptRoot\obj\project.assets.json" -Raw | ConvertFrom-Json
$packages=$deps.packageFolders.PSObject.Properties.Name | Select-Object -First 1
$version=($deps.targets.'net8.0-windows7.0/win-x64'.PSObject.Properties.Name |
    Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/*' } | Select-Object -First 1) -replace '^.*/',''
if (-not $version) {
    $version=($deps.project.frameworks.'net8.0-windows7.0'.downloadDependencies |
        Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64').version.Split(',')[0].TrimStart('[')
}
$runtime=Join-Path $packages "microsoft.netcore.app.runtime.win-x64\$version"
Copy-Item "$runtime\LICENSE.TXT","$runtime\THIRD-PARTY-NOTICES.TXT" -Destination $notices
Write-Output "Windows player ready in $Destination"
