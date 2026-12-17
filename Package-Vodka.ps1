param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Upstream,
    [Parameter(Mandatory)][string]$VisualCppRuntime,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if (!$OutputDirectory) { $OutputDirectory = $PSScriptRoot }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$commit = '926b76cb0a931daeb6f8bf04cd99907f4ff2f1cf'
$archive = Join-Path $Upstream 'vodka-win64.zip'
$runtimes = Join-Path $Upstream 'runtimes'
$executable = Join-Path $Source 'target\x86_64-pc-windows-msvc\release\vodka.exe'
$stage = Join-Path $OutputDirectory "engine-stage-$([Guid]::NewGuid().ToString('N'))"
$engineZip = Join-Path $OutputDirectory 'nvidia.zip'
$sourceZip = Join-Path $OutputDirectory 'vodka-nvidia-sources.zip'

git -C $Source merge-base --is-ancestor $commit HEAD
if ($LASTEXITCODE) { throw 'Unexpected VODKA source revision.' }
if ((Get-FileHash -LiteralPath $archive).Hash -ne '7470b853d01d175240aa90221274b3f174489d6c28a905cfe10da053b3536607') { throw 'Unexpected VODKA release ZIP.' }
foreach ($file in 'D3D12\D3D12Core.dll','dlss\nvngx_dlss.dll','streamline\sl.interposer.dll','streamline\sl.dlss_g.dll','streamline\nvngx_dlssg.dll','fsr\amd_fidelityfx_loader_dx12.dll','xess\libxell.dll','xess\libxess_fg.dll','SDL3.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $runtimes $file) -PathType Leaf)) { throw "Missing runtime: $file" }
}

try {
    New-Item -ItemType Directory -Path (Join-Path $stage 'upstream'),(Join-Path $stage 'engine'),(Join-Path $stage 'sources') | Out-Null
    tar -xf $archive -C (Join-Path $stage 'upstream')
    if ($LASTEXITCODE) { throw 'Could not extract VODKA release ZIP.' }
    $engine = Join-Path $stage 'engine'
    $sources = Join-Path $stage 'sources'
    foreach ($entry in 'LICENSE','licenses','README.md','CHANGELOG.md','shader-replace','scripts') {
        Copy-Item -LiteralPath (Join-Path $stage "upstream\$entry") -Destination $engine -Recurse
    }
    foreach ($entry in 'D3D12','dlss','streamline','fsr','xess','SDL3.dll','sdl3-license.txt') {
        Copy-Item -LiteralPath (Join-Path $runtimes $entry) -Destination $engine -Recurse
    }
    foreach ($dll in 'msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll') {
        $file = Join-Path $VisualCppRuntime $dll
        $signature = Get-AuthenticodeSignature -LiteralPath $file
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(?:^|, )O=Microsoft Corporation(?:,|$)') {
            throw "Unexpected Visual C++ runtime: $file"
        }
        Copy-Item -LiteralPath $file -Destination $engine
    }
    Copy-Item -LiteralPath $executable -Destination (Join-Path $engine 'SeriesLauncher.Vodka.exe')
    $baseZip = Join-Path $sources 'vodka-base.zip'
    git -C $Source archive --format=zip "--output=$baseZip" $commit
    if ($LASTEXITCODE) { throw 'Could not export VODKA sources.' }
    $patch = Join-Path $sources 'changes.patch'
    git -C $Source diff --binary "--output=$patch" $commit --
    if ($LASTEXITCODE -or (Get-Item -LiteralPath $patch).Length -eq 0) { throw 'Missing launcher patches.' }
    $committedPatch = Join-Path $PSScriptRoot 'vodka-v0.7.5.patch'
    if ((Get-FileHash -LiteralPath $committedPatch).Hash -ne (Get-FileHash -LiteralPath $patch).Hash) {
        throw 'VODKA source changes differ from vodka-v0.7.5.patch.'
    }
    @'
VODKA v0.7.5, GPL-3.0-or-later
https://github.com/skuza-oss/vodka/tree/926b76cb0a931daeb6f8bf04cd99907f4ff2f1cf

Extract vodka-base.zip and run git apply changes.patch from the extracted root.
From a Visual Studio x64 developer prompt with the Windows SDK and Rust installed:
    set VODKA_BUILD_ID=v0.7.5-series-max
    set CARGO_PROFILE_RELEASE_DEBUG=0
    For Series XeFG 3x, first build the adapter as described in BUILD.md
    and set SERIES_ADAPTER_BUILD_HASH to its lowercase BLAKE3 digest.
    cargo +1.98.1 build --release --locked -p larp --target x86_64-pc-windows-msvc
Rename target\x86_64-pc-windows-msvc\release\vodka.exe to SeriesLauncher.Vodka.exe.
Use the shader-replace directory from the official v0.7.5 ZIP and install the
runtimes with the same release's scripts/get-runtimes.ps1 (D3D12, DLSS,
Streamline, FSR, XeSS, SDL3). Install the Microsoft Visual C++ x64 Redistributable
or copy msvcp140.dll, vcruntime140.dll and vcruntime140_1.dll from the Visual
Studio x64 Microsoft.VC143.CRT redistributable directory alongside the executable.
'@ | Set-Content -LiteralPath (Join-Path $sources 'BUILD.txt') -Encoding Ascii

    [IO.Compression.ZipFile]::CreateFromDirectory($engine, (Join-Path $stage 'engine.zip'))
    [IO.Compression.ZipFile]::CreateFromDirectory($sources, (Join-Path $stage 'sources.zip'))
    Move-Item -LiteralPath (Join-Path $stage 'engine.zip') -Destination $engineZip -Force
    Move-Item -LiteralPath (Join-Path $stage 'sources.zip') -Destination $sourceZip -Force
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
