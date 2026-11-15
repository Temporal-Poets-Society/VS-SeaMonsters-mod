param(
    [string]$GamePath = "$env:APPDATA\Vintagestory",
    [string]$HansaBuild = "$PSScriptRoot\..\..\Hansa\bin\Release\mod"
)
# Sea is not needed to build since 0.2.4: Sea Monsters reads the sea through the open sea contracts.
$ErrorActionPreference = 'Stop'
$destination = Join-Path $PSScriptRoot '..\.dependencies'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$sources = @("$GamePath\VintagestoryAPI.dll", "$GamePath\Lib\Newtonsoft.Json.dll", "$GamePath\Lib\0Harmony.dll", "$GamePath\Lib\protobuf-net.dll", "$HansaBuild\Ships.dll")
foreach ($source in $sources) {
    if (-not (Test-Path -LiteralPath $source)) { throw "Missing library: $source. Supply a built Ships (Hansa) directory." }
    Copy-Item -LiteralPath $source -Destination $destination
}
# Offline geometry tests use the exact definition shipped alongside the reference DLL.
Copy-Item -LiteralPath "$HansaBuild\assets\ships\config\ships\caravel.json" -Destination "$destination\ships-caravel.json"
Write-Output 'Prepared reference libraries and caravel test definition. Run: dotnet build -c Release'
