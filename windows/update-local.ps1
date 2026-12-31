# Run after configuring CMake in an x64 Visual Studio developer shell.
param([string]$BuildDir = 'out/windows-x64')
$ErrorActionPreference = 'Stop'
$oldChannel = $env:StudioChannel
$oldUi = $env:STUDIO_REQUIRE_NOVA_UI
$oldFx = $env:STUDIO_REQUIRE_NOVA_FX
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $branch = git branch --show-current
    $version = (Get-Content -LiteralPath NOVA_VERSION -Raw).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Invalid Nova target $version" }
    $name = switch ($branch) {
        'main'       { 'NovaSkinStudio.exe' }
        'motion-dev' { 'NovaSkinStudio-beta.exe' }
        default { throw 'Switch to main or motion-dev to update a local build.' }
    }
    $env:StudioChannel = $branch
    $env:STUDIO_REQUIRE_NOVA_UI = '1'
    $env:STUDIO_REQUIRE_NOVA_FX = '1'
    $common = git rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE -ne 0 -or (Split-Path $common -Leaf) -ne '.git') { throw 'Cannot locate primary worktree.' }
    $dest = Join-Path (Split-Path $common -Parent) $name
    cmake --build $BuildDir --parallel 6
    if ($LASTEXITCODE) { throw 'Build failed.' }
    ctest --test-dir $BuildDir --output-on-failure
    if ($LASTEXITCODE) { throw 'Native tests failed.' }
    cmake --install $BuildDir --prefix out/stage
    if ($LASTEXITCODE) { throw 'Native staging failed.' }
    dotnet run --project tests/windows -c Release
    if ($LASTEXITCODE) { throw 'Editor tests failed.' }
    $work = Join-Path $PSScriptRoot 'obj/local'
    & "$PSScriptRoot/publish.ps1" -SingleFile -OutputRoot $work
    $file = Get-Item -LiteralPath (Join-Path $work 'SingleFile/NovaSkinStudio.exe')
    $product = dotnet msbuild "$PSScriptRoot/NovaSkinStudio.csproj" -getProperty:Version -nologo
    if ($LASTEXITCODE -or $file.VersionInfo.ProductVersion -ne $product) { throw 'Wrong editor version.' }
    if (($branch -eq 'main' -and $product -ne $version) -or
        ($branch -eq 'motion-dev' -and $product -notlike "$version-dev.*")) { throw "Wrong channel for $product" }
    if ((git branch --show-current) -ne $branch) { throw 'Branch changed during build.' }
    [IO.File]::Move($file.FullName, $dest, $true)
    Write-Host "$branch  $product  $dest"
} finally {
    $env:StudioChannel = $oldChannel
    $env:STUDIO_REQUIRE_NOVA_UI = $oldUi
    $env:STUDIO_REQUIRE_NOVA_FX = $oldFx
    Pop-Location
}
