# Run after configuring CMake in an x64 Visual Studio developer shell.
param([string]$BuildDir = 'out/windows-x64')
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $branch = git branch --show-current
    $version = (Get-Content -LiteralPath NOVA_VERSION -Raw).Trim()
    $name = switch ($branch) {
        'main' {
            if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Invalid release version $version" }
            'NovaSkinStudio.exe'
        }
        'beta' {
            if ($version -notmatch '^\d+\.\d+\.\d+\.\d+-beta\.\d+$') { throw "Invalid beta version $version" }
            'NovaSkinStudio-beta.exe'
        }
        default { throw 'Switch to main or beta to update a local build.' }
    }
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
    if ($file.VersionInfo.ProductVersion -ne $version) { throw 'Wrong editor version.' }
    [IO.File]::Move($file.FullName, $dest, $true)
    Write-Host "$branch  $version  $dest"
} finally {
    Pop-Location
}
