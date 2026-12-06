# Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.
#
# Builds Munt's libmt32emu (LGPL-2.1-or-later) as a 64-bit DLL for the Sonority MT-32 (Munt) add-on and copies it
# to Plugins\Windows\x86_64\mt32emu.dll. Nothing from Munt is stored in this repository: the source is cloned at a
# pinned release tag into a temporary build folder.
#
# Usage (PowerShell):  .\Native~\build-libmt32emu.ps1 [-Tag libmt32emu_X_Y_Z] [-Out <dir>] [-Generator "<CMake generator>"] [-Keep]
#
# Requirements: git, CMake 3.5+ and Visual Studio 2017 or later with the "Desktop development with C++" workload
# (or another 64-bit toolchain CMake can find). The output is named mt32emu.dll, which is what [DllImport("mt32emu")]
# loads; CMake itself names it mt32emu-2.dll.

[CmdletBinding()]
param(
    [string]$Tag = "libmt32emu_2_8_6",
    [string]$Out = "",
    [string]$Generator = "",
    [switch]$Keep
)

$ErrorActionPreference = "Stop"
$Repo = "https://github.com/munt/munt.git"
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$Pkg = Split-Path -Parent $Here
$Build = Join-Path $Here "build"
if (-not $Out) { $Out = Join-Path $Pkg "Plugins\Windows\x86_64" }
$CMake = if ($env:CMAKE) { $env:CMAKE } else { "cmake" }

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe exited with code $LASTEXITCODE" }
}

if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw "git not found" }
if (-not (Get-Command $CMake -ErrorAction SilentlyContinue)) { throw "cmake not found (install CMake 3.5+ or set `$env:CMAKE)" }

Write-Host "== Fetching Munt $Tag"
if (Test-Path $Build) { Remove-Item -Recurse -Force $Build }
New-Item -ItemType Directory -Force -Path $Build | Out-Null
Invoke-Checked git @("-c", "advice.detachedHead=false", "clone", "--quiet", "--depth", "1", "--branch", $Tag, $Repo, (Join-Path $Build "munt"))

# Only the library sub-project (mt32emu\) is configured, so the Qt GUI, smf2wav and the MME driver are never built.
$configure = @(
    "-S", (Join-Path $Build "munt\mt32emu"), "-B", (Join-Path $Build "out"),
    "-DCMAKE_BUILD_TYPE=Release",
    "-DCMAKE_POLICY_VERSION_MINIMUM=3.5",
    "-Dlibmt32emu_SHARED=ON",
    "-Dlibmt32emu_C_INTERFACE=ON",
    "-Dlibmt32emu_CPP_INTERFACE=OFF",
    "-Dlibmt32emu_WITH_VERSION_TAGGING=OFF",
    "-DBUILD_TESTING=OFF",
    # Link the C runtime statically so the DLL doesn't need the Visual C++ Redistributable on players' machines.
    "-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded"
)
if ($Generator) { $configure += @("-G", $Generator) }
# Visual Studio generators need the platform spelled out to get a 64-bit DLL.
if (-not $Generator -or $Generator -like "Visual Studio*") { $configure += @("-A", "x64") }

Write-Host "== Configuring"
Invoke-Checked $CMake $configure
Write-Host "== Building"
Invoke-Checked $CMake @("--build", (Join-Path $Build "out"), "--config", "Release", "--target", "mt32emu", "--parallel")

$built = Get-ChildItem -Path (Join-Path $Build "out") -Recurse -Filter "mt32emu*.dll" | Select-Object -First 1
if (-not $built) { throw "Build finished but no mt32emu DLL was found under $Build\out" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
Copy-Item $built.FullName (Join-Path $Out "mt32emu.dll") -Force

Write-Host "== Built $($built.Name) -> $(Join-Path $Out 'mt32emu.dll')"
if (-not $Keep) { Remove-Item -Recurse -Force $Build }
Write-Host "Done. Munt $Tag is LGPL-2.1-or-later: see THIRD-PARTY-NOTICES.md before shipping it with a game."
