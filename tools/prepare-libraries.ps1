param(
    [string]$GamePath = $(if ($env:VINTAGE_STORY) { $env:VINTAGE_STORY } else { "$env:APPDATA\Vintagestory-1.23.0-pre.4" }),
    [string]$HansaBuild = "$PSScriptRoot\..\..\Hansa\bin\Release\mod"
)
# Sea is not needed to build since 0.2.4: Sea Monsters reads the sea through the open sea contracts.
$ErrorActionPreference = 'Stop'
$destination = Join-Path $PSScriptRoot '..\.dependencies'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$sources = @("$GamePath\VintagestoryAPI.dll", "$GamePath\Lib\Newtonsoft.Json.dll", "$GamePath\Lib\0Harmony.dll", "$GamePath\Lib\protobuf-net.dll", "$HansaBuild\Ships.dll")
# The offline tests run Harmony for real, and it needs these beside it.
$sources += "$GamePath\Lib\Mono.Cecil.dll"
$sources += Get-ChildItem -Path "$GamePath\Lib\MonoMod.*.dll" | ForEach-Object { $_.FullName }
foreach ($source in $sources) {
    if (-not (Test-Path -LiteralPath $source)) { throw "Missing library: $source. Supply a built Ships (Hansa) directory." }
    Copy-Item -LiteralPath $source -Destination $destination
}
# Offline geometry tests use the exact definition shipped alongside the reference DLL.
foreach ($code in 'caravel', 'nao') { Copy-Item -LiteralPath "$HansaBuild\assets\ships\config\ships\$code.json" -Destination "$destination\ships-$code.json" }
# ... and the shader of the same game.
Copy-Item -LiteralPath "$GamePath\assets\game\shaders\entityanimated.fsh" -Destination $destination
Write-Output 'Prepared reference libraries and caravel test definition. Run: dotnet build -c Release'
