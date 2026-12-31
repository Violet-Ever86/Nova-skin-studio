# Run after the native install step, from an x64 MSVC development shell.
param(
    [switch]$SingleFile,
    [string]$OutputRoot = (Join-Path $PSScriptRoot '../out'),
    [string]$StudioStage = (Join-Path $PSScriptRoot '../out/stage')
)
$ErrorActionPreference = 'Stop'
$destination = [IO.Path]::GetFullPath((Join-Path $OutputRoot 'Studio'))
$StudioStage = (Resolve-Path -LiteralPath $StudioStage).Path
if (-not $env:VCToolsRedistDir) { throw 'Run in the MSVC x64 developer shell.' }
$crt = Get-Item -Path (Join-Path $env:VCToolsRedistDir 'x64/Microsoft.VC*.CRT') | Select-Object -First 1
if (-not $crt) { throw 'The x64 Visual C++ Redistributable files are missing.' }
dotnet publish "$PSScriptRoot/NovaSkinStudio.csproj" -c Release -r win-x64 --self-contained true -o $destination -p:DebugType=None "-p:StudioStage=$StudioStage"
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

if ($SingleFile) {
    $single = Join-Path $OutputRoot 'SingleFile'
    dotnet publish "$PSScriptRoot/NovaSkinStudio.csproj" -c Release -r win-x64 --self-contained true -o $single `
        -p:DebugType=None "-p:StudioStage=$StudioStage" "-p:StudioPortable=$destination" `
        -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true
    if ($LASTEXITCODE -ne 0) { throw 'Single-file publish failed.' }

    $lite = Join-Path $OutputRoot 'Lite'
    dotnet publish "$PSScriptRoot/NovaSkinStudio.csproj" -c Release -r win-x64 --self-contained false -o $lite `
        -p:DebugType=None "-p:StudioStage=$StudioStage" "-p:StudioPortable=$destination" `
        -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true
    if ($LASTEXITCODE -ne 0) { throw 'Lite publish failed.' }

    # The bootstrapper must start before .NET Desktop is available.
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $payload = Join-Path $lite 'NovaSkinStudio.exe'
    $launcher = Join-Path $lite 'NovaSkinStudio-Lite.exe'
    $targetVersion = dotnet msbuild "$PSScriptRoot/NovaSkinStudio.csproj" -getProperty:Version -nologo
    if ($LASTEXITCODE -or !$targetVersion) { throw 'Cannot read Studio version.' }
    if ((Get-Item -LiteralPath $payload).VersionInfo.ProductVersion -ne $targetVersion) { throw 'Unexpected Studio version' }
    $versionSource = Join-Path $destination '../LauncherVersion.cs'
    @(
        "[assembly: System.Reflection.AssemblyFileVersion(`"$($targetVersion.Split('-')[0])`")]"
        "[assembly: System.Reflection.AssemblyInformationalVersion(`"$targetVersion`")]"
    ) | Set-Content -LiteralPath $versionSource -Encoding utf8
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
        "/win32icon:$PSScriptRoot\icons\studio.ico" `
        /reference:System.IO.Compression.FileSystem.dll "/resource:$payload,Studio.exe" `
        "/out:$launcher" $versionSource "$PSScriptRoot\launcher\Program.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Lite launcher build failed.' }
}
