param(
    [string]$GamePath = $(if ($env:VINTAGE_STORY) { $env:VINTAGE_STORY } else { "$env:APPDATA\Vintagestory-1.23.0-pre.4" }),
    [string]$HansaBuild = "$PSScriptRoot\..\..\Hansa\bin\Release\mod",
    [string]$SeaBuild = "$PSScriptRoot\..\..\Sea\bin\Release\mod",
    [string]$TestRoot = '',
    [string]$Ship = 'caravel',
    [int]$Port = 42598,
    [int]$TimeoutSeconds = 240
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..").Path
# Repeating this runner on the same test folder checks restart persistence.
if (-not $TestRoot) { $TestRoot = Join-Path $root $(if ($SeaBuild) { 'testserver\ships-1.23' } else { 'testserver\ships-1.23-nosea' }) }
$testRoot = [IO.Path]::GetFullPath($TestRoot)
if ($Port -eq 42597) { throw "42597 is reserved for Hansa's development server." }
$probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $Port)
try { $probe.Start() } finally { $probe.Stop() }
New-Item -ItemType Directory -Path "$testRoot\Mods","$testRoot\ModConfig","$testRoot\Saves" -Force | Out-Null
# Ships and Sea: each a built mod folder or a packaged zip, which is then tested as it is.
# Sea is optional: pass -SeaBuild '' to test with Ships alone (in its own test folder).
Add-Type -AssemblyName System.IO.Compression.FileSystem
$builds = @($HansaBuild) + @($SeaBuild | Where-Object { $_ })
foreach ($build in $builds) {
    if ($build -like '*.zip') { Copy-Item -LiteralPath $build -Destination "$testRoot\Mods" -Force; continue }
    $manifest = Get-Content -LiteralPath "$build\modinfo.json" -Raw | ConvertFrom-Json
    $target = Join-Path "$testRoot\Mods" ($manifest.modid + '-' + $manifest.version + '.zip')
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target }
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path -LiteralPath $build).Path,$target)
}
$own = Get-Content -LiteralPath "$root\modinfo.json" -Raw | ConvertFrom-Json
Copy-Item -LiteralPath "$root\release\seamonsters-$($own.version).zip" -Destination "$testRoot\Mods"
# Refuse mixed dependency versions rather than deleting unknown packages.
if (@(Get-ChildItem -LiteralPath "$testRoot\Mods" -File).Count -ne $builds.Count + 1) { throw "Unexpected packages in $testRoot\Mods; use a separate test directory." }
function Start-Server([string]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new("$GamePath\VintagestoryServer.exe", ('--dataPath "{0}" {1}' -f $testRoot, $Arguments))
    $start.WorkingDirectory = $GamePath
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    [Diagnostics.Process]::Start($start)
}
# The game writes its own default config; only what the test needs is changed in it.
$generate = Start-Server '--genconfig'
$null = $generate.StandardOutput.ReadToEndAsync(); $null = $generate.StandardError.ReadToEndAsync()
if (-not $generate.WaitForExit(60000)) { $generate.Kill(); throw 'The server did not write its default config.' }
$config = Get-Content -LiteralPath "$testRoot\serverconfig.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$config.Ip = '127.0.0.1'; $config.Port = $Port; $config.Upnp = $false; $config.AdvertiseServer = $false
$config.ModPaths = @("$GamePath\Mods", "$testRoot\Mods")
$config.WorldConfig = @{
    Seed = '417'; WorldName = 'Sea Monsters self-test'; SaveFileLocation = "$testRoot\Saves\kraken-test.vcdbs"; MapSizeY = 256
    PlayStyle = 'surviveandbuild'; PlayStyleLangCode = 'surviveandbuild-bands'; WorldType = 'standard'; AllowCreativeMode = $true
    WorldConfiguration = @{ worldWidth = '4096'; worldLength = '4096'; worldEdge = 'blocked'; gameMode = 'creative' }
}
$plain = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText("$testRoot\serverconfig.json", ($config | ConvertTo-Json -Depth 20), $plain)
[IO.File]::WriteAllText("$testRoot\ModConfig\seamonsters-selftest.json", (@{ Enabled = $true; Ship = $Ship } | ConvertTo-Json), $plain)
# Normal rarity defaults are tested before the self-test adjusts the live config for its pool.
'{"RequireOceanMap":false,"AttackUnmannedShips":true,"RegenerationPerSecond":0}' | Set-Content -LiteralPath "$testRoot\ModConfig\seamonsters.json" -Encoding utf8
Write-Output "Running isolated Ships $Ship server on 127.0.0.1:$Port; data: $testRoot"
$process = Start-Server ''
Write-Output "Server pid $($process.Id)"
$peak = [long]0
$stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
try {
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (-not $process.WaitForExit(1000)) {
        $process.Refresh(); if (-not $process.HasExited) { $peak = [Math]::Max($peak, $process.PeakPagedMemorySize64) }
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
Write-Output "Peak commit memory: $([int]($peak / 1MB)) MB"
# Every error and warning of the run but the self-test's own lines, for the eye; only the result line decides.
Get-ChildItem -LiteralPath "$testRoot\Logs" -Filter 'server-*.log' | Select-String -Pattern '\[(Error|Fatal|Warning)\]|Exception' |
    Where-Object { $_.Line -notmatch 'KRAKENTEST' } | ForEach-Object { "$($_.Filename): $($_.Line)" }
if (-not (Select-String -LiteralPath $log -Pattern 'KRAKENTEST RESULT .* 0 failures')) { throw "Kraken server integration self-test failed; inspect $log." }
