# Build into a fresh staging directory. Never modify the working editor or the shipped DLL.
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+$')]
    [string]$EngineVersion = '5.8',
    [string]$EngineDir,
    [string]$OutputRoot = (Join-Path $env:LOCALAPPDATA 'GitO/PluginBuilds')
)
$ErrorActionPreference = 'Stop'
if (!$EngineDir) {
    $manifest = Join-Path $env:ProgramData 'Epic/UnrealEngineLauncher/LauncherInstalled.dat'
    if (Test-Path -LiteralPath $manifest) {
        $EngineDir = (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).InstallationList |
            Where-Object { $_.AppName -eq "UE_$EngineVersion" } |
            Select-Object -First 1 -ExpandProperty InstallLocation
    }
    if (!$EngineDir) { $EngineDir = Join-Path $env:ProgramFiles "Epic Games/UE_$EngineVersion" }
}
$uat = Join-Path $EngineDir 'Engine/Build/BatchFiles/RunUAT.bat'
if (!(Test-Path -LiteralPath $uat -PathType Leaf)) { throw "RunUAT missing at $uat" }
$work = Join-Path $OutputRoot "$EngineVersion-$([guid]::NewGuid().ToString('N').Substring(0,10))"
$src = Join-Path $work 'GitBlueprintMerge'
$pkg = Join-Path $work 'Package'
$stage = Join-Path $work "UnrealPlugins/$EngineVersion/GitBlueprintMerge"
New-Item -ItemType Directory -Path $src -ErrorAction Stop | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/GitBlueprintMerge/Source" -Destination $src -Recurse
Copy-Item -LiteralPath "$PSScriptRoot/GitBlueprintMerge/GitBlueprintMerge.uplugin" -Destination $src
& $uat BuildPlugin "-Plugin=$src/GitBlueprintMerge.uplugin" "-Package=$pkg" -TargetPlatforms=Win64
if ($LASTEXITCODE -ne 0) { throw "BuildPlugin failed ($LASTEXITCODE). See $work" }
New-Item -ItemType Directory -Path "$stage/Binaries/Win64" | Out-Null
$modules = Get-Content -LiteralPath "$pkg/Binaries/Win64/UnrealEditor.modules" -Raw | ConvertFrom-Json
$engine = Get-Content -LiteralPath "$EngineDir/Engine/Binaries/Win64/UnrealEditor.modules" -Raw | ConvertFrom-Json
if (!$modules.BuildId -or $engine.BuildId -ne $modules.BuildId) { throw 'Unreal build ID mismatch' }
foreach ($part in @('GitBlueprintMerge.uplugin','Binaries/Win64/UnrealEditor.modules','Binaries/Win64/UnrealEditor-GitBlueprintMerge.dll')) {
    Copy-Item -LiteralPath "$pkg/$part" -Destination "$stage/$part"
}
# BuildPlugin rewrites the descriptor and drops custom fields. Restore only the
# capability declared by the source snapshot compiled for this staging folder.
$protocol = (Get-Content -LiteralPath "$src/GitBlueprintMerge.uplugin" -Raw | ConvertFrom-Json).GitOLevelProtocol
if ($protocol -eq 1) {
    $descriptor = Join-Path $stage 'GitBlueprintMerge.uplugin'
    $metadata = Get-Content -LiteralPath $descriptor -Raw | ConvertFrom-Json
    $metadata | Add-Member -NotePropertyName GitOLevelProtocol -NotePropertyValue $protocol -Force
    [IO.File]::WriteAllText($descriptor, ($metadata | ConvertTo-Json -Depth 10), [Text.UTF8Encoding]::new($false))
}
Copy-Item -LiteralPath "$PSScriptRoot/../LICENSE" -Destination $stage
Get-ChildItem -LiteralPath $stage -Recurse -File | Get-FileHash -Algorithm SHA256 |
    Export-Csv -Path "$work/hashes.csv" -NoTypeInformation
Write-Output "Staged plugin (not installed): $stage"
