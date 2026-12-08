param(
    [ValidateSet('amd', 'nvidia')]
    [string[]]$Engines = @('amd', 'nvidia'),
    [string]$OutputDirectory = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$base = Split-Path -Parent $PSScriptRoot
$sourcesByEngine = @{
    amd = 'larp124-amd-build-base'
    nvidia = 'larp126-nvidia-quotidien-src'
}
$versions = @{ amd = 'v1.2.4'; nvidia = 'v1.2.6-rc.1' }
foreach ($engine in $Engines) {
    $src = Join-Path $base $sourcesByEngine[$engine]
    $runtimeZip = Join-Path $PSScriptRoot "$engine.zip"
    $zip = Join-Path $OutputDirectory "$engine.zip"
    $stage = Join-Path $OutputDirectory ("engine-stage-" + [Guid]::NewGuid().ToString('N'))
    $tempZip = "$stage.zip"
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        $extra = if ($engine -eq 'amd') { 'xess' } else { 'dlss' }
        # Reuse the previously verified redistributables. Replace the engine, shaders and source below.
        $runtime = [IO.Compression.ZipFile]::OpenRead($runtimeZip)
        try {
            foreach ($entry in $runtime.Entries) {
                $name = $entry.FullName.Replace('\', '/')
                if ($name -notmatch "^(LICENSE\.txt|msvcp140\.dll|vcruntime140(?:_1)?\.dll|(D3D12|fsr|$extra)/[A-Za-z0-9_.-]+)$") { continue }
                $target = Join-Path $stage $name
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target)
            }
        }
        finally { $runtime.Dispose() }
        if ($engine -eq 'nvidia') {
            $xess = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot 'amd.zip'))
            try {
                New-Item -ItemType Directory -Path "$stage\xess" | Out-Null
                foreach ($entry in $xess.Entries) {
                    $name = $entry.FullName.Replace('\', '/')
                    if ($name -notmatch '^xess/(libxess_fg\.dll|libxell\.dll|LICENSE\.txt)$') { continue }
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $stage $name))
                }
            }
            finally { $xess.Dispose() }
        }
        foreach ($item in 'LICENSE.txt', 'D3D12\D3D12Core.dll', 'fsr\amd_fidelityfx_loader_dx12.dll', 'xess\libxell.dll', 'xess\libxess_fg.dll', 'xess\LICENSE.txt', $extra) {
            if (!(Test-Path -LiteralPath (Join-Path $stage $item))) { throw "Runtime missing: $engine/$item" }
        }
        if ($engine -eq 'nvidia' -and !(Test-Path -LiteralPath "$stage\dlss\nvngx_dlss.dll")) { throw 'DLSS Super Resolution DLL missing' }
        Copy-Item -LiteralPath "$src\target\shader-replace" -Destination $stage -Recurse
        Copy-Item -LiteralPath "$src\target\release\larp.exe" -Destination "$stage\Grand Theft Auto 6.exe"

        # Ship the exact corresponding source as a clean Git base plus the working delta.
        $sources = New-Item -ItemType Directory -Path "$stage\source"
        git -C $src archive --format=zip --output="$sources\larp-base.zip" HEAD
        if ($LASTEXITCODE) { throw 'Git archive failed' }
        $patch = "$sources\changes.patch"
        git -C $src -c core.safecrlf=false diff --binary --output=$patch HEAD
        if ($LASTEXITCODE) { throw 'Git diff failed' }
        foreach ($file in 'crates/larp-gpu/src/xefg.rs', 'crates/larp-hle/src/modules/gameinput/last_input.rs') {
            if ((Test-Path -LiteralPath (Join-Path $src $file)) -and !(git -C $src ls-files -- $file)) {
                $newFilePatch = Join-Path $sources ([IO.Path]::GetFileNameWithoutExtension($file) + '.patch')
                git -C $src -c core.safecrlf=false diff --no-index --binary --output=$newFilePatch -- /dev/null $file
                if ($LASTEXITCODE -ne 1 -or !(Test-Path -LiteralPath $newFilePatch)) { throw "Could not package source: $file" }
            }
        }
        $commit = git -C $src rev-parse HEAD
        @"
LarpCity $($versions[$engine]) - $engine launcher build, base $commit
Upstream: https://github.com/larpcity/larp
Extract larp-base.zip and apply changes.patch, then any additional .patch files, with git apply.
Build: cargo build --locked --release -p larp (Windows x64, with dxc available).
Release builds use --remap-path-prefix for the workspace and the build account's home directory.
Set LARP_BUILD_ICON to the path to the optional Windows icon before building.
See LICENSE.txt and the upstream source's build instructions for details.
"@ | Set-Content -LiteralPath "$sources\BUILD.txt" -Encoding UTF8

        [IO.Compression.ZipFile]::CreateFromDirectory($stage, $tempZip, [IO.Compression.CompressionLevel]::Optimal, $false)
        if (Test-Path -LiteralPath $zip) {
            [IO.File]::Replace($tempZip, $zip, "$stage.runtime.zip")
        } else {
            [IO.File]::Move($tempZip, $zip)
        }
        Get-Item -LiteralPath $zip | Select-Object Name, Length
    }
    finally {
        Remove-Item -LiteralPath $stage -Recurse -Force
        if (Test-Path -LiteralPath $tempZip) { Remove-Item -LiteralPath $tempZip -Force }
        if (Test-Path -LiteralPath "$stage.runtime.zip") { Remove-Item -LiteralPath "$stage.runtime.zip" -Force }
    }
}
