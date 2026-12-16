# Run only in the final test phase. Outputs stay under a new directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Plugin,
    [string]$EngineDir = "$env:ProgramFiles/Epic Games/UE_5.8",
    [string]$OutputRoot = "C:/UnrealTest/GitORegression"
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$pluginFile = Get-Item -LiteralPath $Plugin
if ($pluginFile.Name -ne 'GitBlueprintMerge.uplugin') { throw 'Select the staged GitBlueprintMerge.uplugin' }
$source = $pluginFile.Directory.FullName
$root = Join-Path $OutputRoot ("client-" + [guid]::NewGuid().ToString('N').Substring(0,12))
$client = Join-Path $root 'Client'
$package = Join-Path $client 'UnrealPlugins/5.8/GitBlueprintMerge'
New-Item -ItemType Directory -Path $client -ErrorAction Stop | Out-Null
# The isolated data directory prevents the test client from using the installed plugin.
New-Item -ItemType Directory -Path "$client/data" | Out-Null
& dotnet build "$project/src/SourceGit.csproj" -c Release -p:DisableAOT=true -o $client
if ($LASTEXITCODE -ne 0) { throw 'GitO build failed' }
# Replace only the bundled copy in this newly created client. Never alter AppData or publish.
if (Test-Path -LiteralPath $package) {
    Rename-Item -LiteralPath $package -NewName 'OriginalBundle'
}
New-Item -ItemType Directory -Path "$package/Binaries/Win64" | Out-Null
$hashes = foreach ($part in @('GitBlueprintMerge.uplugin','LICENSE','Binaries/Win64/UnrealEditor.modules','Binaries/Win64/UnrealEditor-GitBlueprintMerge.dll')) {
    Copy-Item -LiteralPath "$source/$part" -Destination "$package/$part"
    $hash = (Get-FileHash -LiteralPath "$package/$part").Hash
    if ($hash -ne (Get-FileHash -LiteralPath "$source/$part").Hash) { throw "Package copy mismatch: $part" }
    [pscustomobject]@{ RelativePath=$part; SHA256=$hash }
}
$hashes | Export-Csv "$root/package.csv" -NoTypeInformation
& dotnet run --project "$project/tests/UnrealMergeRegression" -c Release
if ($LASTEXITCODE -ne 0) { throw 'GitO regression failed' }
& python "$PSScriptRoot/regression.py" --engine $EngineDir --output $root --plugin "$package/GitBlueprintMerge.uplugin"
if ($LASTEXITCODE -ne 0) { throw "UE regression failed. Evidence under $root" }
Write-Output "Automated phase completed under $root. Interactive editor checks are still pending."
$run = @(Get-ChildItem -LiteralPath $root -Directory -Filter "run-*")
if ($run.Count -ne 1) { throw 'Expected one isolated regression run.' }
& python "$PSScriptRoot/acceptance.py" $run[0].FullName
if ($LASTEXITCODE -notin @(0,2)) { throw 'Release evidence could not be prepared' }
Write-Output "Live review form: $($run[0].FullName)/Evidence/acceptance.json"
$global:LASTEXITCODE = 0
