# Build an internal portable test archive exclusively from the tested binaries.
# This never runs an installer and never copies test repositories or user data.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$CliEvidence,
    [string]$OutputRoot = "$PSScriptRoot/../../artifacts",
    [string]$DotNetPack = "$HOME/.nuget/packages/microsoft.netcore.app.runtime.win-x64/10.0.16"
)
$ErrorActionPreference = 'Stop'
$runPath = (Resolve-Path -LiteralPath $Run).Path
$client = Join-Path (Split-Path $runPath) 'Client'
$ev = Join-Path $runPath 'Evidence'
$name = 'GitO-1.0.1-preview.1-win-x64'
$folder = [IO.Path]::GetFullPath((Join-Path $OutputRoot $name))
$archive = "$folder.zip"
if ((Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath $folder)) {
    throw 'Use a fresh output directory. Existing builds are never replaced.'
}
function Get-PreviewDigest([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
$report = Get-Content -LiteralPath "$ev/summary.json" -Raw | ConvertFrom-Json
$checks = Get-Content -LiteralPath $CliEvidence -Raw | ConvertFrom-Json
if ($report.client_file -ne 'GitO.exe' -or $report.version -ne '0.2.0' -or $report.build_id -ne '55116800' -or
    $report.commands.Count -ne 67 -or $checks.status -ne 'pass' -or $checks.checks.Count -lt 8 -or
    $checks.cli -ne (Get-PreviewDigest "$client/gito-cli.exe")) {
    throw 'This preview needs the tested NativeAOT client, UE 5.8 plugin and CLI.'
}
& python "$PSScriptRoot/acceptance.py" $runPath
if ($LASTEXITCODE -notin @(0,2)) { throw 'Evidence mismatch' }
$release = Get-Content -LiteralPath "$ev/release.json" -Raw | ConvertFrom-Json
# Only the internal preview excludes native -diff writes and production-project certification.
if ($release.status -eq 'blocked' -or @($release.pending | Where-Object { $_ -notin @('native','dependencies','install') }).Count) {
    throw 'Missing required preview evidence'
}
$bundle = 'UnrealPlugins/5.8/GitBlueprintMerge'
$files = @('GitO.exe','gito-cli.exe','av_libglesv2.dll','libHarfBuzzSharp.dll','libonigwrap.dll','libSkiaSharp.dll',
    'DataGrid-LICENSE.md','THIRD-PARTY-LICENSES.md','LICENSE',"$bundle/GitBlueprintMerge.uplugin","$bundle/LICENSE",
    "$bundle/Binaries/Win64/UnrealEditor.modules","$bundle/Binaries/Win64/UnrealEditor-GitBlueprintMerge.dll")
New-Item -ItemType Directory -Path "$folder/$bundle/Binaries/Win64" | Out-Null
foreach ($file in $files) {
    Copy-Item -LiteralPath "$client/$file" -Destination "$folder/$file"
    if ((Get-PreviewDigest "$client/$file") -ne (Get-PreviewDigest "$folder/$file")) { throw "Copy failed for $file" }
}
foreach ($file in @('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT')) {
    Copy-Item -LiteralPath "$DotNetPack/$file" -Destination "$folder/DOTNET-$file"
}
Copy-Item -LiteralPath "$PSScriptRoot/../TEAM_PREVIEW.md" -Destination "$folder/README-TR.md"
Copy-Item -LiteralPath "$PSScriptRoot/../CLI_AGENT.md" -Destination "$folder/CLI_AGENT.md"
[ordered]@{
    product='GitO'; version='1.0.1-preview.1'; channel='internal-test'; platform='win-x64'
    engine='5.8'; buildId=$report.build_id; plugin=$report.version; protocol=2; cliSchema=1
    clientSha256=$report.client_sha256; pluginSha256=$report.sha256; cliSha256=$checks.cli
    cases=$report.cases.Count; commands=$report.commands.Count; cliChecks=$checks.checks
    nativeMerge=$false; productionCertified=$false
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$folder/build.json" -Encoding utf8
$entries = Get-ChildItem -LiteralPath $folder -File -Recurse | Sort-Object FullName | ForEach-Object {
    (Get-PreviewDigest $_.FullName) + '  ' + [IO.Path]::GetRelativePath($folder,$_.FullName).Replace('\','/')
}
$entries | Set-Content -LiteralPath "$folder/SHA256SUMS.txt" -Encoding ascii
[IO.Compression.ZipFile]::CreateFromDirectory($folder,$archive,[IO.Compression.CompressionLevel]::Optimal,$true)
((Get-PreviewDigest $archive) + "  $name.zip") | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Write-Output $archive
$global:LASTEXITCODE = 0
