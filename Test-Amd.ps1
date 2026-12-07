param(
    [ValidateSet(75, 100)] [int] $Rumble = 75,
    [string] $ComparisonFolder,
    [string] $SaveZip,
    [Parameter(Mandatory = $true)] [string] $Game
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Get-Process -Name 'Grand Theft Auto 6', larp, larp-diag, jaxe, game_scarlett_master -ErrorAction SilentlyContinue) { throw 'A game is already running' }

$base = Split-Path -Parent $PSScriptRoot
if (!$ComparisonFolder) {
    $ComparisonFolder = Join-Path $base ('larp124-comparaison-rx6700-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    New-Item -ItemType Directory -Path $ComparisonFolder | Out-Null
    $reference = Get-ChildItem -LiteralPath $base -Directory -Filter 'larp124-quotidien-rx6700-*' |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'cache\pipelines') } |
        Sort-Object Name -Descending | Select-Object -First 1
    if ($reference) {
        robocopy "$($reference.FullName)\cache" "$ComparisonFolder\cache" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { throw 'Failed to copy the reference cache' }
    }
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PSScriptRoot 'amd.zip'), (Join-Path $ComparisonFolder 'bin'))
}
$test = Join-Path $ComparisonFolder "rumble-$Rumble"
if (Test-Path -LiteralPath $test) {
    $test = Join-Path $ComparisonFolder ("rumble-$Rumble-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
New-Item -ItemType Directory -Path $test, "$test\data\7952987A", "$test\capture" | Out-Null
if ($SaveZip) {
    [IO.Compression.ZipFile]::ExtractToDirectory($SaveZip, "$test\data\7952987A")
    $save = "$test\data\7952987A\saves\0009000000000001\00000000-0000-0000-0000-00007952987a"
    if (!(Get-ChildItem -LiteralPath $save -Recurse -File -Filter manifest)) { throw 'No Xbox save found in the ZIP' }
}
$bin = Join-Path $ComparisonFolder bin
$game = (Resolve-Path -LiteralPath $Game).Path
$options = @{
    CACHE_DIR = "$ComparisonFolder\cache"; DATA_DIR = "$test\data"; CONTROLS_INI = "$test\controls.ini"
    CONTROLS = 'auto'; PROMPTS = 'auto'; DS_TRIGGERS = '1'; NO_MODS = '1'; TRAINER = '0'
    LAUNCHER_ADAPTER = '0'; RESOLUTION = '1920x1080'; DISPLAY_MODE = 'borderless'
    WINDOW_CENTER = '960,540'; WINDOW_ICON = "$PSScriptRoot\gta.ico"; QUIET_WINDOW = '1'
    PERF_OVERLAY = 'off'; HIDE_PIPELINE_PROGRESS = '1'; FRAME_RATE = '30'
    FSR_PATH = "$bin\fsr"; FSR_VERSION = '4.1.2'; UPSCALER = 'fsr'; RENDER_1080P = '1'; UPSCALER_SCALE = 'native'
    FRAME_GENERATOR = 'xefg'; FRAME_GENERATION = '2x'; ASYNC_PIPELINES = '1'; KEEP_WORLD_LOAD = '1'
    D3D12_DRED = '1'; BORDERLESS_COMPOSED = '1'; BORDERLESS_EXACT = '1'; OPT_SKIP_EMPTY_LISTS = '0'
    CAPTURE = "$test\capture"; XINPUT_RUMBLE_PERCENT = "$Rumble"
}
Set-Content -LiteralPath "$test\controls.ini" -Encoding ASCII -Value '[global]'
Set-Content -LiteralPath "$test\data\7952987A\settings.ini" -Encoding ASCII -Value '[picture]', 'gamma = 15'
Get-ChildItem Env:LARP_* | ForEach-Object { Remove-Item -LiteralPath "Env:$($_.Name)" }
foreach ($key in $options.Keys) { Set-Item -LiteralPath "Env:LARP_$key" -Value $options[$key] }

$program = "$bin\Grand Theft Auto 6.exe"
if (!(Test-Path -LiteralPath $program)) { $program = "$bin\larp.exe" }
$p = Start-Process -FilePath $program -WorkingDirectory $bin -WindowStyle Hidden -PassThru `
    -ArgumentList @('run', "`"$game`"", '--execute', '--console', 'series-s', '--') `
    -RedirectStandardOutput "$test\engine.stdout.log" -RedirectStandardError "$test\engine.stderr.log"
$identity = [pscustomobject]@{ Id = $p.Id; StartUtc = $p.StartTime.ToUniversalTime().ToString('o'); Path = $program }
$identity | ConvertTo-Json | Set-Content -LiteralPath "$test\process.json"
$test
$identity
$p.WaitForExit()
"Exit: $($p.ExitCode)"
$p.Dispose()
