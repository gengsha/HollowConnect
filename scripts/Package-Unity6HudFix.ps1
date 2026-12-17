param([switch]$RebuildChecksums)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/PackageTools.ps1"
$version = '0.3.3-unity6-fix'
$dist = Join-Path $root 'dist'
$inputZip = Join-Path $dist 'HollowConnect-0.3.3-unity6-windows.zip'
$legacyZip = Join-Path $dist 'HollowConnect-0.3.3-windows.zip'
$name = "HollowConnect-$version"
$outputZip = Join-Path $dist "$name-windows.zip"
$checksums = Join-Path $dist "$name-SHA256SUMS.txt"
$recordName = "docs/evidence/validation-$version.json"
$recordPath = Join-Path $root $recordName
$notesName = "docs/UPDATE-$version.md"
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ((Test-Path -LiteralPath $outputZip) -or (Test-Path -LiteralPath $checksums)) { throw 'Preserve the existing Unity6 hotfix delivery.' }
if ($record.version -ne $version -or $record.gameProfile -ne 'Unity6' -or @($record.runs).Count -ne 2 -or
    (Get-FileHash -LiteralPath $inputZip).Hash -ne $record.baseZipSha256 -or
    (Get-FileHash -LiteralPath $legacyZip).Hash -ne $record.baseLegacyZipSha256) { throw 'Wrong release inputs for the Unity6 HUD hotfix.' }
foreach ($run in $record.runs) {
    if ($run.run -notmatch '^hud-12620-fix[a-z0-9]+$' -or $run.status -ne 'passed') { throw 'Missing successful HUD evidence.' }
    $runPath = Join-Path $root ".test-results/$($run.run)"
    & "$root/tests/Smoke/Assert-ProbeLogs.ps1" -RunPath $runPath -RequireRuntimeFiles
    foreach ($file in $run.evidence) {
        if ((Get-FileHash -LiteralPath "$runPath/$($file.name)").Hash -ne $file.sha256) { throw 'HUD evidence hashes differ.' }
    }
    foreach ($binary in $run.binaries) {
        if (@($record.files | Where-Object { $_.name -eq $binary.name -and $_.sha256 -eq $binary.sha256 }).Count -ne 1) {
            throw 'Hotfix payload differs from the Unity6 game checks.'
        }
    }
}
$stage = Join-Path $dist ('.' + $name + '-' + [Guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $inputZip -DestinationPath $stage
$manifestPath = Join-Path $stage 'manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.gameProfile -ne 'Unity6' -or $manifest.version -ne '0.3.3') { throw 'Wrong base manifest.' }
foreach ($file in 'HKMP.dll','HKMP.pdb') {
    Copy-Item -LiteralPath "$root/src/HollowConnect/bin/Unity6/Release/net472/$file" -Destination "$stage/payload/HKMP/$file" -Force
}
$payload = @(Get-ChildItem -LiteralPath "$stage/payload/HKMP" -File)
if (@(Compare-Object @($manifest.files.name) @($record.files.name)).Count -or
    @(Compare-Object @($record.files.name) @($payload.Name)).Count) { throw 'Wrong hotfix payload inventory.' }
foreach ($file in $record.files) {
    if ((Get-FileHash -LiteralPath "$stage/payload/HKMP/$($file.name)").Hash -ne $file.sha256) { throw "Wrong payload hash for $($file.name)." }
}
if ((Get-FileHash -LiteralPath "$stage/dependencies/$($manifest.apiArchive)").Hash -ne $manifest.apiZipSha256) { throw 'API archive checksum mismatch.' }
$manifest.version = $version
$manifest.displayVersion = $version
$manifest.networkVersion = $record.networkVersion
$manifest.releaseChannel = 'hotfix'
$manifest.baseVersion = $record.baseVersion
$manifest.validationScope = 'Unity6 offline HUD and dual-client skin compatibility'
$manifest.runtimeValidationSource = $recordName
$manifest.runtimeValidationSha256 = (Get-FileHash -LiteralPath $recordPath).Hash
$manifest.Remove('releaseAuthorizationSource')
$manifest.Remove('releaseAuthorizationSha256')
$manifest.files = $record.files
$manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Copy-Item -LiteralPath $recordPath -Destination "$stage/$recordName"
Copy-Item -LiteralPath "$root/$notesName" -Destination "$stage/$notesName"
$instructions = Get-Content -LiteralPath "$stage/安装说明.txt" -Raw
$instructions = $instructions -replace '(?m)^HollowConnect .+$',"HollowConnect $version / HKMP 3.0.0-hc13"
$instructions = $instructions -replace '(?m)^网络标识：.+$',"网络标识：$($record.networkVersion)。Unity6 可从 0.3.3 直接更新。"
$instructions = $instructions -replace '(?m)^本版验证范围见 .+$',"本版验证范围见 docs\UPDATE-$version.md。"
Set-Content -LiteralPath "$stage/安装说明.txt" -Value $instructions -Encoding utf8
$files = @(Get-HollowSourceFiles -Path $stage)
if (@($files | Where-Object Name -Match '(?:Smoke|SteamProbe)\.dll$|^user\d+.*\.dat$').Count) { throw 'Unexpected game or test files.' }
Write-HollowArchive -Destination $outputZip -BasePath $stage -Files $files
Update-HollowChecksums -Directory $dist -ChangedArchives (Split-Path -Leaf $outputZip) -Rebuild:$RebuildChecksums
$hash = (Get-FileHash -LiteralPath $outputZip).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($checksums, "$hash  $(Split-Path -Leaf $outputZip)`n", [Text.Encoding]::ASCII)
Write-Output $outputZip
