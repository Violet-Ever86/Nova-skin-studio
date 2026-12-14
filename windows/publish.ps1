# Run after the native install step, from an x64 MSVC development shell.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $root 'out/Studio'
if (-not $env:VCToolsRedistDir) { throw 'Run in the MSVC x64 developer shell.' }
$crt = Get-Item -Path (Join-Path $env:VCToolsRedistDir 'x64/Microsoft.VC*.CRT') | Select-Object -First 1
if (-not $crt) { throw 'The x64 Visual C++ Redistributable files are missing.' }
dotnet publish "$PSScriptRoot/NovaSkinStudio.csproj" -c Release -r win-x64 --self-contained true -o $destination -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
foreach ($name in 'msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') {
    Copy-Item -LiteralPath (Join-Path $crt.FullName $name) -Destination $destination -Force
}
$assets = Get-Content -LiteralPath "$PSScriptRoot/obj/project.assets.json" -Raw | ConvertFrom-Json
$runtime = Get-Content -LiteralPath "$destination/NovaSkinStudio.runtimeconfig.json" -Raw | ConvertFrom-Json
foreach ($framework in $runtime.runtimeOptions.includedFrameworks) {
    $package = $framework.name.ToLowerInvariant() + '.runtime.win-x64/' + $framework.version
    $directory = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object { Join-Path $_ $package } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $directory) { throw "Missing runtime pack $package" }
    $notices = Join-Path "$destination/share/licenses" $framework.name
    New-Item -ItemType Directory -Path $notices -Force | Out-Null
    Get-ChildItem -LiteralPath $directory -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.TXT)?$' } |
        Copy-Item -Destination $notices -Force
    if (-not (Get-ChildItem -LiteralPath $notices -Filter 'LICENSE*')) { throw "Missing license for $package" }
}
