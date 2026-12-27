# Package a release or candidate with its scoped validation records.
param([ValidateSet('Legacy','Unity6')][string]$GameVersion,
    [ValidateSet('0.3.2','0.3.3','0.3.4','0.3.5')][string]$ReleaseVersion = '0.3.3',
    [ValidatePattern('^\d+\.\d+\.\d+-rc[1-9][0-9]*$')][string]$CandidateVersion,
    [switch]$VerifyOnly,[switch]$RebuildChecksums,[switch]$SteamModule,[switch]$UserRequestedRelease)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/PackageTools.ps1"
. "$PSScriptRoot/PackageDocumentation.ps1"
$version=if($CandidateVersion){$CandidateVersion}else{$ReleaseVersion}
$taskChannel=if($CandidateVersion){'prerelease'}else{'release'}
$taskRc2=$CandidateVersion -eq '0.3.2-rc2'
$taskRc1=$CandidateVersion -eq '0.3.4-rc1'
$taskFinal=!$CandidateVersion
$task033=$version -eq '0.3.3'
$task034=$version -eq '0.3.4'
$task035=$version -eq '0.3.5'
$task036rc1=$CandidateVersion -eq '0.3.6-rc1'
$taskSampled=$task035 -or $task036rc1
$taskCheckArtifacts=$task033 -or $task034 -or $taskSampled
$taskRequiredCore=if($task036rc1){383}elseif($task035){375}elseif($task034){365}elseif($task033){10}elseif($taskFinal){355}elseif($taskRc2){353}elseif($taskRc1){17}elseif($CandidateVersion){13}else{15}
$taskRequiredCases=if($task036rc1){
    if($GameVersion -eq 'Legacy'){'both','bosses','arenas','neither'}
}elseif($task035){
    if($GameVersion -eq 'Legacy'){
        'tyrant-roar','white-paired','grey-wake','kin-transfer','champion-control',
        'wave-city','enemy-range','shade-soul','resources','final-rescue-013','final-death-story-013',
        'final-join-013','final-grimm-guest-013','connection-menu','steam-native'
    }
}elseif($task034){
    'final-native-host-013','final-native-guest-013','final-lifecycle-host-013','final-lifecycle-guest-013',
    'final-boss-013','final-boss-late-013','final-grimm-host-013','final-grimm-guest-013','final-rescue-013',
    'final-death-story-013','final-full-013','final-join-013','connection-menu','steam-native','shade-soul'
}elseif($task033){
    'moving-dream','live-language'
    if($GameVersion -eq 'Legacy'){'menu-pointer'}
}elseif($taskFinal){
    if($GameVersion -eq 'Unity6'){@('tp-retry','chat','camera-p4','camera-p5','status','skin-atlas')}
    else{@('status-linked','skin-ck')}
}elseif($taskRc2){@('f8-return','f8-travel','f8-landing','final-native-host-013','final-native-guest-013','final-lifecycle-host-013','final-lifecycle-guest-013','final-boss-013','final-boss-late-013','final-grimm-host-013','final-grimm-guest-013','final-rescue-013','final-death-story-013','final-full-013','final-join-013','fk-missed-wake','shade-soul-wake')
}elseif($taskRc1){if($GameVersion -eq 'Unity6'){@('connection-menu','steam-native','mawlek-late')}else{@()}}
elseif($CandidateVersion){@('green-host','garden05','garden10','shade-soul')}
else{@('menus','blackwave-host','blackwave-guest','defender')}
$taskRequiredFullMatrix=$taskRc2 -or ($task034 -and $GameVersion -eq 'Unity6')
$taskProfileRetestOmitted=($task034 -and $GameVersion -eq 'Legacy') -or ($taskSampled -and $GameVersion -eq 'Unity6')
$taskOverallFullMatrix=if($task034){$false}else{$taskRequiredFullMatrix}
$taskOverallRetestOmitted=$task034 -or $taskSampled
if($task034 -and $taskProfileRetestOmitted){$taskRequiredCases=@('connection-menu','steam-native','shade-soul')}
$taskValidationScope=if($task035){'375 managed and 19 installer checks. 15 sampled Legacy dual-client cases with the Steam module (single account). Unity6 build and archive verification only.'}elseif($task034){'Core and installer checks; five directed runtime checks per profile. Unity6 room matrix has one authorized exception; Legacy matrix omitted by user request. Native Steam uses one account only.'}elseif($taskFinal){'Core, installer and scoped dual-client checks. See the release validation record for each profile.'}elseif($taskRc2){'353 core checks, the 12-case room matrix, three teammate-warp checks and two boss-wake checks per profile'}elseif($taskRc1){'17 directly related core checks; three scoped Unity6 dual-client cases. Legacy is build/core-only because no Legacy isolated game copies are present.'}elseif($CandidateVersion){'related core and four native encounter rooms per profile'}else{'related core, installer, menus and two native blackwave routes per profile'}
if($task036rc1){
    $taskValidationScope='383 managed and 19 installer checks. Four Legacy dual-client encounter sharing combinations. Unity6 build and archive verification only. No live Steam session.'
}
if(!$SteamModule -or !$UserRequestedRelease){throw "$version delivery requires the requested release mode and tested Steam module."}
$taskName="HollowConnect-$version"+$(if($GameVersion -eq 'Unity6'){'-unity6'})
$package=Join-Path $root "dist/$taskName"
$taskEvidencePath="docs/evidence/development-validation-$version.json"
$taskAuthPath="docs/evidence/release-authorization-$version.json"
$taskEvidence=Get-Content "$root/$taskEvidencePath" -Raw | ConvertFrom-Json
$taskAuth=Get-Content "$root/$taskAuthPath" -Raw | ConvertFrom-Json
$taskProfile=$taskEvidence.profiles | Where-Object profile -eq $GameVersion
$taskWaived=@()
if($task034 -and $GameVersion -eq 'Unity6'){
    $taskWaived=@($taskProfile.waivedRuns | Where-Object {$_})
    if($taskWaived.Count -gt 1){throw 'Only one specific Unity6 release exception is authorized'}
}
$taskRuns=@($taskProfile.runs)+$taskWaived
if($taskSampled){
    $sampleSize=if($task036rc1){4}else{15}
    $taskRequiredCases=@($taskRequiredCases | Where-Object {$_})
    if($taskEvidence.status -ne 'passed-sampled' -or $taskAuth.sampleSize -ne $sampleSize -or
        $taskEvidence.probeSha256 -notmatch '^[a-f0-9]{64}$' -or
        @(Compare-Object @('Legacy','Unity6') @($taskEvidence.profiles.profile)).Count -or
        @(Compare-Object @('Legacy','Unity6') @($taskAuth.profiles.profile)).Count -or
        @($taskEvidence.profiles | ForEach-Object { $_.runs }).Count -ne $sampleSize -or
        $taskProfile.fullMatrixRerun -ne $false -or $taskProfile.retestOmitted -ne $taskProfileRetestOmitted -or
        @($taskProfile.waivedRuns | Where-Object {$_}).Count){throw "Incorrect $version validation scope"}
}
if($task034 -and ($taskProfile.fullMatrixRerun -ne $taskRequiredFullMatrix -or $taskProfile.retestOmitted -ne $taskProfileRetestOmitted)){throw 'Wrong per-profile validation scope'}
if($task034 -and $taskProfileRetestOmitted -and $taskAuth.scopeChangeRequest -cne 'unity过直接发布吧,别墨迹了'){throw 'Missing explicit Legacy matrix omission request'}
if($taskEvidence.version -ne $version -or $taskEvidence.core.passed -ne $taskRequiredCore -or $taskEvidence.core.failed -ne 0 -or
    @($taskProfile).Count -ne 1 -or $taskRuns.Count -ne $taskRequiredCases.Count -or
    $taskEvidence.fullMatrixRerun -ne $taskOverallFullMatrix -or $taskEvidence.retestOmitted -ne $taskOverallRetestOmitted -or
    $taskAuth.version -ne $version -or $taskAuth.releaseChannel -ne $taskChannel -or !$taskAuth.userRequest -or
    $taskAuth.fullMatrixRerun -ne $taskOverallFullMatrix -or $taskAuth.retestOmitted -ne $taskOverallRetestOmitted){throw 'Incomplete scoped release evidence'}
if($taskRc2 -or $taskRc1 -or $task036rc1 -or $taskFinal){
    $taskBlockerPath="docs/evidence/runtime-blockers-$version.json"
    if($taskAuth.action -ne 'publish-github-release' -or !$taskAuth.blockerLedgerSha256 -or
        $taskAuth.blockerLedgerSha256 -ne (Get-FileHash "$root/$taskBlockerPath").Hash){throw 'Release authorization does not bind the current issue ledger'}
    if(@($taskAuth.profiles).Count -ne 2){throw 'Release authorization must bind both game profiles'}
    foreach($taskAuthProfile in $taskAuth.profiles){
        $taskEvidenceProfile=$taskEvidence.profiles | Where-Object profile -eq $taskAuthProfile.profile
        if(@($taskEvidenceProfile).Count -ne 1 -or @($taskAuthProfile.binaries).Count -ne @($taskEvidenceProfile.production).Count){throw 'Release authorization profile scope differs'}
        foreach($taskBinary in $taskEvidenceProfile.production){
            if(@($taskAuthProfile.binaries | Where-Object {$_.name -eq $taskBinary.name -and $_.sha256 -eq $taskBinary.sha256}).Count -ne 1){throw 'Release authorization hashes differ from final validation'}
        }
    }
}
$taskOutput=if($GameVersion -eq 'Unity6'){'bin/Unity6/Release/net472'}else{'bin/Release/net472'}
function Get-CurrentBinary([string]$Name){
    $taskProject=if($Name.StartsWith('HollowConnect.Steam.')){'HollowConnect.Steam'}else{'HollowConnect'}
    Join-Path $root "src/$taskProject/$taskOutput/$Name"
}
if($taskCheckArtifacts){
    if($taskEvidence.installer.passed -ne 19 -or $taskEvidence.installer.failed -ne 0){throw 'Incomplete installer validation'}
    $taskInstallerDirectory="$root/src/HollowConnect.Installer/bin/Release/net472"
    $taskInstallerInputs=@('Install.ps1','Uninstall.ps1','GamePath.ps1','一键安装.exe','一键安装.exe.config')
    if(@(Compare-Object $taskInstallerInputs @($taskEvidence.installer.files.name)).Count){throw 'Wrong installer input inventory'}
    foreach($taskInstallerFile in $taskEvidence.installer.files){
        $taskInputDirectory=if($taskInstallerFile.name -like '*.ps1'){$PSScriptRoot}else{$taskInstallerDirectory}
        if((Get-FileHash -LiteralPath "$taskInputDirectory/$($taskInstallerFile.name)").Hash -ne $taskInstallerFile.sha256){throw 'Installer differs from validated inputs'}
    }
    $taskProductionNames=@('HKMP.dll','HollowConnect.dll','HollowConnect.Core.dll','HollowConnect.Steam.dll','BouncyCastle.Cryptography.dll')
    if(@(Compare-Object $taskProductionNames @($taskProfile.production.name)).Count){throw 'Wrong production binary inventory'}
}
foreach($taskBinary in $taskProfile.production){
    if((Get-FileHash (Get-CurrentBinary $taskBinary.name)).Hash -ne $taskBinary.sha256){throw 'Production differs from final scoped tests'}
}
if(@($taskRequiredCases).Count -ne $taskRuns.Count -or (@($taskRequiredCases).Count -gt 0 -and @(Compare-Object @($taskRequiredCases) @($taskRuns.case)).Count)){throw 'Wrong runtime case list'}
foreach($taskRun in $taskRuns){
    $taskRunDir=Join-Path $root ".test-results/$($taskRun.run)"
    if($task035 -and ($taskRun.run -cnotmatch ('^v035-legacy-[a-z0-9]+-'+[regex]::Escape($taskRun.case)+'$') -or
        $taskRun.probeSha256 -ne $taskEvidence.probeSha256 -or !$taskRun.strictLogs)){throw 'Wrong sampled case, probe or strict status'}
    if($task036rc1 -and ($taskRun.run -cnotmatch ('^def1227-'+[regex]::Escape($taskRun.case)+'-rc036[a-z0-9]+$') -or
        $taskRun.mode -ne 'progress' -or $taskRun.options.ENCOUNTER_PROGRESS -cne $taskRun.case -or
        $taskRun.probeSha256 -ne $taskEvidence.probeSha256 -or !$taskRun.strictLogs -or !$taskRun.restored)){
        throw 'Expected an isolated 0.3.6-rc1 encounter test with the release probe'
    }
    $taskWaivedRun=$taskRun -in $taskWaived
    if(($task034 -and $taskRun.run -notmatch '^v034-(legacy|unity6)-[a-z0-9-]+$') -or (!$taskWaivedRun -and $taskRun.status -ne 'passed')){throw 'Failed or invalid selected runtime case'}
    if($taskWaivedRun){
        $taskFailure='arena trigger starts native boss AI battle=Start enemies=1 boss=Dormant'
        $taskException=$taskAuth.releaseException
        if($taskRun.status -ne 'failed' -or $taskRun.case -ne 'final-boss-late-013' -or $taskRun.run -notmatch '^v034-unity6-[a-z0-9]+-final-boss-late-013$' -or
            $taskException.profile -ne $GameVersion -or $taskException.case -ne $taskRun.case -or $taskException.run -ne $taskRun.run -or
            $taskException.userRequest -cne '直接算过,继续' -or !(Test-Path -LiteralPath "$taskRunDir/host.failed" -PathType Leaf) -or
            !(Select-String -LiteralPath "$taskRunDir/host.log" -SimpleMatch "FAIL $taskFailure" -Quiet)){throw 'Invalid authorized release exception'}
    }else{
        & "$root/tests/Smoke/Assert-ProbeLogs.ps1" -RunPath $taskRunDir -RequireRuntimeFiles
    }
    if($task034 -or $taskSampled){
        $gameDeps=Get-Content -LiteralPath "$taskRunDir/game-dependencies.json" -Raw | ConvertFrom-Json
        foreach($role in 'host','guest'){
            if(@($gameDeps | Where-Object {$_.role -eq $role -and $_.file -eq 'hollow_knight_Data/Managed/Assembly-CSharp.dll' -and $_.sha256 -eq $taskProfile.apiAssemblySha256}).Count -ne 1){throw 'Wrong dual-client game dependencies'}
        }
        $taskArtifactNames=@('binaries.json','game-dependencies.json','host.log','guest.log','host-unity.log','guest-unity.log')
        if($taskWaivedRun){$taskArtifactNames+=@('host.failed')}
        if(@(Compare-Object $taskArtifactNames @($taskRun.artifacts.name)).Count){throw 'Wrong dual-client evidence inventory'}
    }
    if($taskCheckArtifacts){
        foreach($taskArtifact in $taskRun.artifacts){
            if((Get-FileHash -LiteralPath "$taskRunDir/$($taskArtifact.name)").Hash -ne $taskArtifact.sha256){throw "Runtime evidence differs for $($taskRun.run)"}
        }
    }
    $taskBinaries=Get-Content "$taskRunDir/binaries.json" -Raw | ConvertFrom-Json
    if($taskFinal -or $task036rc1){
        $requiredRuntimeNames=@('HKMP.dll','HollowConnect.dll','HollowConnect.Core.dll')
        if($GameVersion -eq 'Unity6' -or $task034 -or $taskSampled){$requiredRuntimeNames+='HollowConnect.Steam.dll'}
        if(@(Compare-Object $requiredRuntimeNames @($taskBinaries.name)).Count){throw 'Runtime binary inventory differs'}
    }
    foreach($taskBinary in $taskBinaries){if(@($taskProfile.production | Where-Object {$_.name -eq $taskBinary.name -and $_.sha256 -eq $taskBinary.sha256}).Count -ne 1){throw 'Runtime hashes differ'}}
    if($taskWaivedRun){continue}
    foreach($taskRole in 'host','guest'){
        $pass=if($task036rc1){"FINAL PASS encounter progress $($taskRun.case)"}else{'FINAL PASS'}
        if(!(Test-Path "$taskRunDir/$taskRole.done") -or (Test-Path "$taskRunDir/$taskRole.failed") -or !(Select-String -LiteralPath "$taskRunDir/$taskRole.log" -SimpleMatch $pass -Quiet)){throw 'Incomplete endpoints'}
    }
}
if($task034){
    $taskSingleNames=@('menu-layout','name-font')
    if(@($taskProfile.singleClientRuns).Count -ne 2 -or @(Compare-Object $taskSingleNames @($taskProfile.singleClientRuns.case)).Count){throw 'Wrong single-client case list'}
    foreach($taskSingle in $taskProfile.singleClientRuns){
        if($taskSingle.status -ne 'passed' -or $taskSingle.run -notmatch '^v034-(legacy|unity6)-(menu-layout|name-font)-[a-z0-9]+$'){throw 'Missing selected single-client result'}
        $singleDir=Join-Path $root ".analysis/release-0.3.4/$($taskSingle.run)"
        if(!(Test-Path -LiteralPath "$singleDir/host.done") -or (Test-Path -LiteralPath "$singleDir/host.failed") -or (Get-Content -LiteralPath "$singleDir/status.txt") -ne 'passed'){throw 'Incomplete single-client result'}
        $singleGame=Get-Content -LiteralPath "$singleDir/profile.json" -Raw | ConvertFrom-Json
        if($singleGame.profile -ne $GameVersion -or $singleGame.apiSha256 -ne $taskProfile.apiAssemblySha256){throw 'Wrong single-client game dependencies'}
        $singleBinaries=Get-Content -LiteralPath "$singleDir/binaries.json" -Raw | ConvertFrom-Json
        foreach($name in 'HKMP.dll','HollowConnect.dll','HollowConnect.Core.dll','BouncyCastle.Cryptography.dll'){
            $expected=$taskProfile.production | Where-Object name -eq $name
            if(@($singleBinaries | Where-Object {$_.name -eq $name -and $_.sha256 -eq $expected.sha256}).Count -ne 1){throw 'Single-client production hashes differ'}
        }
        $singleArtifactNames=@('binaries.json','profile.json','host.log','host-unity.log')
        if(@(Compare-Object $singleArtifactNames @($taskSingle.artifacts.name)).Count){throw 'Wrong single-client evidence inventory'}
        foreach($taskArtifact in $taskSingle.artifacts){
            if((Get-FileHash -LiteralPath "$singleDir/$($taskArtifact.name)").Hash -ne $taskArtifact.sha256){throw 'Single-client evidence differs'}
        }
        & "$root/tests/Smoke/Assert-ProbeLogs.ps1" -RunPath $singleDir
    }
}
if($task034 -or $taskSampled){
    foreach($taskModule in 'HollowConnect.dll','HollowConnect.Steam.dll'){
        if(((Get-Item -LiteralPath (Get-CurrentBinary $taskModule)).VersionInfo.ProductVersion -split '\+',2)[0] -ne $version){throw 'Release module product version differs'}
    }
}
$taskFiles=@('HKMP.dll','HKMP.pdb','HollowConnect.dll','HollowConnect.pdb','HollowConnect.Core.dll','HollowConnect.Core.pdb','BouncyCastle.Cryptography.dll','HollowConnect.Steam.dll','HollowConnect.Steam.pdb')
$taskApiName=if($GameVersion -eq 'Unity6'){'moddingapi.unity6.468f579.windows.zip'}else{'moddingapi.v77.windows.zip'}
$taskCache=Join-Path $root 'vendor/unity6-api/468f579f25e63da2188f39fe5ece15c25d2854d7'
$taskSources=@(
    foreach($taskPath in 'src','tests','scripts','README.md','LICENSE','HKMP-LICENSE','THIRD-PARTY.md','Directory.Build.props','Directory.Build.targets','.gitignore'){Get-HollowSourceFiles "$root/$taskPath"}
    Get-HollowDocumentationFiles -Root $root -Version $version -Audience Repository -AuthorizationPath $taskAuthPath
)
if(!$VerifyOnly){
    foreach($taskDestination in $package,"$root/dist/$taskName-windows.zip","$root/dist/$taskName-source.zip"){
        if(Test-Path -LiteralPath $taskDestination){throw "Preserve an existing delivery: $taskDestination"}
    }
    New-Item -ItemType Directory -Path "$package/payload/HKMP","$package/dependencies" -Force | Out-Null
    foreach($taskFile in $taskFiles){Copy-Item (Get-CurrentBinary $taskFile) "$package/payload/HKMP/$taskFile"}
    if($GameVersion -eq 'Unity6'){
        $taskApiRecord=Get-Content "$taskCache/build.json" -Raw | ConvertFrom-Json
        foreach($taskFile in $taskApiRecord.files){if((Get-FileHash "$taskCache/payload/$($taskFile.name)").Hash -ne $taskFile.sha256){throw 'Unity6 API cache differs'}}
        Write-HollowArchive -Destination "$package/dependencies/$taskApiName" -BasePath "$taskCache/payload" -Files @(Get-ChildItem "$taskCache/payload" -File)
        Copy-Item "$taskCache/build.json" "$package/dependencies/api-build.json"
    }else{Copy-Item "$root/vendor/$taskApiName" "$package/dependencies/$taskApiName"}
    foreach($taskFile in 'Install.ps1','Uninstall.ps1','GamePath.ps1','安装说明.txt'){Copy-Item "$PSScriptRoot/$taskFile" $package}
    if($taskFinal -or $task036rc1){
        $instructions=Get-Content -LiteralPath "$package/安装说明.txt" -Raw
        $instructions=$instructions -replace '(?m)^HollowConnect .+$',"HollowConnect $version / HKMP 3.0.0-hc13"
        $instructions=$instructions -replace '(?m)^网络标识：.+$',"网络标识：$version。所有玩家均需升级至同一模组版本。"
        $instructions=$instructions -replace '(?m)^本包适用游戏 .+$',"适用游戏：$($taskProfile.gameVersion)"
        $instructions=$instructions -replace '(?m)^本版执行.+$',"本版验证范围见 docs\UPDATE-$version.md。"
        if($task035){$instructions=$instructions.Replace('UPDATE-0.2.9.md',"UPDATE-$version.md")}
        Set-Content -LiteralPath "$package/安装说明.txt" -Value $instructions -Encoding utf8 -NoNewline
    }
    foreach($taskFile in '一键安装.exe','一键安装.exe.config'){Copy-Item "$root/src/HollowConnect.Installer/bin/Release/net472/$taskFile" $package}
    Copy-Item "$package/一键安装.exe" "$package/HollowConnectInstaller.exe"
    Copy-Item "$package/一键安装.exe.config" "$package/HollowConnectInstaller.exe.config"
    foreach($taskFile in 'README.md','HKMP-LICENSE','LICENSE','THIRD-PARTY.md'){Copy-Item "$root/$taskFile" $package}
    Copy-HollowPackageDocumentation -Root $root -Destination $package -Version $version -AuthorizationPath $taskAuthPath
    $revision=if($task036rc1){"v$version"}else{'master'}
    Update-HollowPackageMarkdownLinks -Root $root -Package $package -Revision $revision
    $manifest=[ordered]@{
        version=$version;displayVersion="$version ($GameVersion)";gameProfile=$GameVersion;releaseChannel=$taskChannel;userRequestedRelease=$true;
        validationScope=$taskValidationScope;fullMatrixRerun=$taskRequiredFullMatrix;retestOmitted=$taskProfileRetestOmitted;
        gameVersion=$taskProfile.gameVersion;optionalModules=@('Steam');
        vanillaAssemblySha256=$taskProfile.vanillaAssemblySha256;apiAssemblySha256=$taskProfile.apiAssemblySha256;
        apiArchive=$taskApiName;apiZipSha256=(Get-FileHash "$package/dependencies/$taskApiName").Hash;
        runtimeValidationSource=$taskEvidencePath;runtimeValidationSha256=(Get-FileHash "$root/$taskEvidencePath").Hash;
        releaseAuthorizationSource=$taskAuthPath;releaseAuthorizationSha256=(Get-FileHash "$root/$taskAuthPath").Hash;
        knownIssues=@($taskEvidence.knownIssues);files=@($taskFiles | ForEach-Object {@{name=$_;sha256=(Get-FileHash "$package/payload/HKMP/$_").Hash}})
    }
    $manifest | ConvertTo-Json -Depth 15 | Set-Content "$package/manifest.json" -Encoding utf8
    Write-HollowArchive -Destination "$root/dist/$taskName-windows.zip" -BasePath $package -Files @(Get-HollowSourceFiles $package)

    Write-HollowArchive -Destination "$root/dist/$taskName-source.zip" -BasePath $root -Files $taskSources
    Update-HollowChecksums -Directory "$root/dist" -ChangedArchives "$taskName-windows.zip","$taskName-source.zip" -Rebuild:$RebuildChecksums
}
$manifest=Get-Content "$package/manifest.json" -Raw | ConvertFrom-Json
if($manifest.version -ne $version -or $manifest.gameProfile -ne $GameVersion -or $manifest.releaseChannel -ne $taskChannel -or
    $manifest.fullMatrixRerun -ne $taskRequiredFullMatrix -or $manifest.retestOmitted -ne $taskProfileRetestOmitted -or $manifest.runtimeValidationSha256 -ne (Get-FileHash "$root/$taskEvidencePath").Hash -or
    $manifest.releaseAuthorizationSha256 -ne (Get-FileHash "$root/$taskAuthPath").Hash){throw 'Wrong package identity/evidence'}
if(@(Compare-Object $taskFiles @($manifest.files.name)).Count -or @(Compare-Object $taskFiles @(Get-ChildItem "$package/payload/HKMP" -File | ForEach-Object Name)).Count){throw 'Wrong payload selection'}
foreach($taskFile in $manifest.files){if((Get-FileHash "$package/payload/HKMP/$($taskFile.name)").Hash -ne $taskFile.sha256 -or (Get-FileHash (Get-CurrentBinary $taskFile.name)).Hash -ne $taskFile.sha256){throw 'Stale production payload'}}
if((Get-FileHash "$package/dependencies/$taskApiName").Hash -ne $manifest.apiZipSha256){throw 'API ZIP differs'}
$taskApiZip=[IO.Compression.ZipFile]::OpenRead("$package/dependencies/$taskApiName")
try{
    $taskAssembly=$taskApiZip.Entries | Where-Object FullName -eq 'Assembly-CSharp.dll'
    $taskStream=$taskAssembly.Open();$taskHasher=[Security.Cryptography.SHA256]::Create()
    try{$taskApiHash=[BitConverter]::ToString($taskHasher.ComputeHash($taskStream)).Replace('-','')}finally{$taskStream.Dispose();$taskHasher.Dispose()}
    if($taskApiHash -ne $taskProfile.apiAssemblySha256){throw 'Wrong profile API'}
}finally{$taskApiZip.Dispose()}
if($taskCheckArtifacts){
    foreach($taskInstallerFile in $taskEvidence.installer.files){
        if((Get-FileHash -LiteralPath "$package/$($taskInstallerFile.name)").Hash -ne $taskInstallerFile.sha256){throw 'Packaged installer differs from validated inputs'}
    }
    foreach($taskSuffix in '.exe','.exe.config'){
        if((Get-FileHash -LiteralPath "$package/HollowConnectInstaller$taskSuffix").Hash -ne
            (Get-FileHash -LiteralPath "$package/一键安装$taskSuffix").Hash){throw 'Installer aliases differ'}
    }
    foreach($taskRecord in $taskEvidencePath,$taskAuthPath,$taskBlockerPath){
        if((Get-FileHash -LiteralPath "$package/$taskRecord").Hash -ne (Get-FileHash -LiteralPath "$root/$taskRecord").Hash){throw 'Packaged evidence differs'}
    }
}
foreach($taskKind in 'windows','source'){
    $taskZip=[IO.Compression.ZipFile]::OpenRead("$root/dist/$taskName-$taskKind.zip")
    try{
        $taskEntries=@($taskZip.Entries | Where-Object Name)
        foreach($taskEntry in $taskEntries){
            $taskRelative=$taskEntry.FullName
            if($taskRelative -match '(^|/)(vendor|bin|obj|\.analysis|\.test-results)/|HollowConnect\.(Smoke|SteamProbe)\.dll|user\d+.*\.dat$|\.draft$' -or ($taskKind -eq 'source' -and $taskRelative -match '\.(dll|exe|pdb)$')){throw "Private/test/build file: $taskRelative"}
            $taskBase=if($taskKind -eq 'windows'){$package}else{$root}
            $taskStream=$taskEntry.Open();$taskHasher=[Security.Cryptography.SHA256]::Create()
            try{$taskHash=[BitConverter]::ToString($taskHasher.ComputeHash($taskStream)).Replace('-','')}finally{$taskStream.Dispose();$taskHasher.Dispose()}
            if($taskHash -ne (Get-FileHash "$taskBase/$taskRelative").Hash){throw "Stale ZIP entry: $taskRelative"}
        }
        if($taskKind -eq 'source' -and $taskCheckArtifacts){
            $taskExpectedSources=@($taskSources.FullName | ForEach-Object {$_.Substring($root.Length+1).Replace('\','/')})
            if(@(Compare-Object $taskExpectedSources @($taskEntries.FullName)).Count){throw 'Source ZIP file list differs from release sources'}
        }
        if($taskKind -eq 'windows'){
            if(@(Compare-Object @((Get-HollowSourceFiles $package).FullName | ForEach-Object {$_.Substring($package.Length+1).Replace('\','/')} ) @($taskEntries.FullName)).Count){throw 'ZIP file list differs from package'}
        }
    }finally{$taskZip.Dispose()}
    $taskHash=(Get-FileHash "$root/dist/$taskName-$taskKind.zip").Hash.ToLowerInvariant()
    if(!(Get-Content "$root/dist/SHA256SUMS.txt" | Where-Object {$_ -eq "$taskHash  $taskName-$taskKind.zip"})){throw 'Checksum index differs'}
}
Write-Output "PASS $GameVersion $($version): scoped runtime evidence, payload/API, both ZIPs and checksums verified."
