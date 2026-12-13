param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$RuntimeZip,
    [Parameter(Mandatory)][string]$SdlDirectory,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if (!$OutputDirectory) { $OutputDirectory = $PSScriptRoot }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$base = '87f901788e88df0760a3dc486fed022a2755e2e5'
git -C $Source merge-base --is-ancestor $base HEAD
if ($LASTEXITCODE -or (git -C $Source status --porcelain)) { throw 'Expected a clean AMD 1.3.1 checkout.' }
$stage = Join-Path $OutputDirectory ("engine-stage-" + [guid]::NewGuid().ToString('N'))
$engine = Join-Path $stage 'engine'
$sources = Join-Path $stage 'sources'
New-Item -ItemType Directory -Path $engine,$sources | Out-Null
try {
    $runtime = [IO.Compression.ZipFile]::OpenRead($RuntimeZip)
    try {
        foreach ($entry in $runtime.Entries) {
            $name = $entry.FullName.Replace('\','/')
            if ($name -notmatch '^(LICENSE\.txt|msvcp140\.dll|vcruntime140(?:_1)?\.dll|(D3D12|fsr|xess|dlss)/[A-Za-z0-9_.-]+)$') { continue }
            $out = Join-Path $engine $name
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $out) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$out)
        }
    } finally { $runtime.Dispose() }
    $sdl = @{
        'SDL3.dll' = '66844F10251CC1C10619ED5D8E4E3224F564900EE6D69BA87D63DE782ADDAE40'
        'sdl3-license.txt' = '1C040B8271B37E5076359F8FD54240E371114112924D2DF81EF87C7D6A1DFDFD'
    }
    foreach ($name in $sdl.Keys) {
        $file = Join-Path $SdlDirectory $name
        if ((Get-FileHash -LiteralPath $file).Hash -ne $sdl[$name]) { throw "Unexpected SDL 3.4.20 file: $name" }
        Copy-Item -LiteralPath $file -Destination $engine
    }
    foreach ($item in 'LICENSE.txt','D3D12\D3D12Core.dll','fsr\amd_fidelityfx_loader_dx12.dll','xess\libxess_fg.dll','xess\libxell.dll','msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $engine $item))) { throw "Missing runtime: $item" }
    }
    Copy-Item "$Source\target\release\larp.exe" "$engine\Grand Theft Auto 6.exe"
    Copy-Item "$Source\target\shader-replace" $engine -Recurse
    git -C $Source archive --format=zip "--output=$sources\larp-base.zip" $base
    if ($LASTEXITCODE) { throw 'AMD source export failed' }
    git -C $Source diff --binary "--output=$sources\changes.patch" $base HEAD
    if ($LASTEXITCODE) { throw 'AMD patch export failed' }
    @"
Series Launcher AMD / LarpCity v1.3.1
https://github.com/larpcity/larp/tree/$base
Extract larp-base.zip and run git apply changes.patch from its root.
Windows x64, Visual Studio, DXC, Rust 1.98.1:
set LARP_BUILD=v1.3.1-amd-series-stable-max
set CARGO_PROFILE_RELEASE_DEBUG=0
cargo build --release --locked -p larp
Use target/shader-replace and target/release/larp.exe (Grand Theft Auto 6.exe).
Include SDL3.dll (Windows x64) and its license from https://github.com/libsdl-org/SDL/releases/tag/release-3.4.20
"@ | Set-Content "$sources\BUILD.txt" -Encoding ASCII
    [IO.Compression.ZipFile]::CreateFromDirectory($engine,"$stage\amd.zip")
    [IO.Compression.ZipFile]::CreateFromDirectory($sources,"$stage\larp-amd-sources.zip")
    Move-Item "$stage\amd.zip","$stage\larp-amd-sources.zip" -Destination $OutputDirectory -Force
} finally {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
