param(
    [string]$GamePath = "$env:APPDATA\Vintagestory",
    [string]$HansaBuild = "$PSScriptRoot\..\..\Hansa\bin\Release\mod",
    [string]$SeaBuild = "$PSScriptRoot\..\..\Sea\bin\Release\mod",
    [int]$Port = 42598,
    [int]$TimeoutSeconds = 240
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..").Path
# Keep the older test world and packages intact. Repeating this runner checks restart persistence.
$testRoot = Join-Path $root $(if ($SeaBuild) { 'testserver\ships-0.2.2' } else { 'testserver\ships-nosea' })
if ($Port -eq 42597) { throw "42597 is reserved for Hansa's development server." }
$probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $Port)
try { $probe.Start() } finally { $probe.Stop() }
New-Item -ItemType Directory -Path "$testRoot\Mods","$testRoot\ModConfig","$testRoot\Saves" -Force | Out-Null
# Sea is optional since 0.2.4: pass -SeaBuild '' to test with Ships alone (in its own test folder).
$builds = @($HansaBuild) + @($SeaBuild | Where-Object { $_ })
foreach ($build in $builds) {
    $manifest = Get-Content -LiteralPath "$build\modinfo.json" -Raw | ConvertFrom-Json
    $target = Join-Path "$testRoot\Mods" ($manifest.modid + '-' + $manifest.version + '.zip')
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path -LiteralPath $build).Path,$target)
}
$own = Get-Content -LiteralPath "$root\modinfo.json" -Raw | ConvertFrom-Json
Copy-Item -LiteralPath "$root\release\seamonsters-$($own.version).zip" -Destination "$testRoot\Mods"
# Refuse mixed dependency versions rather than deleting unknown packages.
if (@(Get-ChildItem -LiteralPath "$testRoot\Mods" -File).Count -ne $builds.Count + 1) { throw "Unexpected packages in $testRoot\Mods; use a separate test directory." }
$config = Get-Content -LiteralPath "$root\testserver\serverconfig.json" -Raw | ConvertFrom-Json
$config.Ip = '127.0.0.1'; $config.Port = $Port; $config.Upnp = $false; $config.AdvertiseServer = $false
$config.ModPaths = @("$GamePath\Mods", "$testRoot\Mods")
$config.WorldConfig.WorldName = 'Sea Monsters Ships caravel integration test'
$config.WorldConfig.SaveFileLocation = "$testRoot\Saves\kraken-test.vcdbs"
$config.WorldConfig.Seed = '417'; $config.LastLaunchMods = $null
$config | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath "$testRoot\serverconfig.json" -Encoding utf8
'{"Enabled":true}' | Set-Content -LiteralPath "$testRoot\ModConfig\seamonsters-selftest.json" -Encoding utf8
# Normal rarity defaults are tested before the self-test adjusts the live config for its pool.
'{"RequireOceanMap":false,"AttackUnmannedShips":true,"RegenerationPerSecond":0}' | Set-Content -LiteralPath "$testRoot\ModConfig\seamonsters.json" -Encoding utf8
Write-Output "Running isolated Hansa caravel server on 127.0.0.1:$Port; data: $testRoot"
$start = [Diagnostics.ProcessStartInfo]::new("$GamePath\VintagestoryServer.exe", ('--dataPath "{0}"' -f $testRoot))
$start.WorkingDirectory = $GamePath
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($start)
$stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
try {
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) {
            $process.Kill(); $process.WaitForExit()
            throw "Self-test timed out after $TimeoutSeconds seconds; its server was stopped."
        }
    }
} finally {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $stdout.Result | Set-Content -LiteralPath "$testRoot\console.log" -Encoding utf8
    $stderr.Result | Set-Content -LiteralPath "$testRoot\stderr.log" -Encoding utf8
    $process.Dispose()
}
$log = "$testRoot\Logs\server-main.log"
Select-String -LiteralPath $log -Pattern 'KRAKENTEST' | ForEach-Object { $_.Line }
if (-not (Select-String -LiteralPath $log -Pattern 'KRAKENTEST RESULT .* 0 failures')) { throw "Kraken server integration self-test failed; inspect $log." }
