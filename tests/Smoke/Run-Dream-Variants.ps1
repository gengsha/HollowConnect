param(
    [Parameter(Mandatory)][string]$Prefix,
    [Parameter(Mandatory)][string]$PayloadPath,
    [ValidateSet('Dream_01_False_Knight','Dream_02_Mage_Lord','Dream_03_Infected_Knight','Dream_04_White_Defender','Dream_Mighty_Zote')]
    [string[]]$Scenes=@('Dream_01_False_Knight','Dream_02_Mage_Lord','Dream_03_Infected_Knight','Dream_04_White_Defender','Dream_Mighty_Zote'),
    [switch]$DamageCheck,
    [switch]$LifecycleCheck,
    [switch]$RepeatChampion,
    [switch]$LostKinTransfer,
    [ValidateSet('roar','paired','wake','transfer','phase2')][string]$Audit
)
$ErrorActionPreference='Stop'
if($RepeatChampion){$LifecycleCheck=$true}
if($LostKinTransfer -and ($Scenes.Count -ne 1 -or $Scenes[0] -ne 'Dream_03_Infected_Knight')) {
    throw 'Lost Kin transfer requires Dream_03_Infected_Knight only.'
}
if(($DamageCheck -or $LifecycleCheck) -and ($Scenes.Count -ne 1 -or $Scenes[0] -ne 'Dream_01_False_Knight')) {
    throw 'Damage and lifecycle checks are scoped to Failed Champion.'
}
if($Audit){
    $Audit=$Audit.ToLowerInvariant()
    $allowed=@('Dream_02_Mage_Lord')
    if($Audit -ne 'phase2'){$allowed+='Dream_04_White_Defender'}
    if($Audit -in 'transfer','wake'){$allowed+='Dream_Mighty_Zote'}
    if($Scenes.Count -ne 1 -or $Scenes[0] -cnotin $allowed -or $DamageCheck -or $LifecycleCheck -or $LostKinTransfer){
        throw "Audit $Audit requires a single scene ($($allowed -join ', ')) and no other scenario switches."
    }
}
# Build Smoke once before calling this runner. Schema observations do not
# certify native entry, all boss phases, victory returns or personal rewards.
$taskKeys=@('HOLLOWCONNECT_DREAM_VARIANT_SCHEMA','HOLLOWCONNECT_DREAM_VARIANT_SCENE','HOLLOWCONNECT_DREAM_VARIANT_DAMAGE','HOLLOWCONNECT_CHAMPION_LIFECYCLE','HOLLOWCONNECT_CHAMPION_REPEAT','HOLLOWCONNECT_LOST_KIN_LIFECYCLE')
if($Audit){$taskKeys+=@('HOLLOWCONNECT_DREAM_SETTLEMENT','HOLLOWCONNECT_DREAM_AUDIT','HOLLOWCONNECT_DREAM_ASSERT')}
$taskOriginal=@{}
foreach($taskKey in $taskKeys){$taskOriginal[$taskKey]=[Environment]::GetEnvironmentVariable($taskKey)}
try {
    $env:HOLLOWCONNECT_DREAM_VARIANT_SCHEMA='1'
    $env:HOLLOWCONNECT_DREAM_VARIANT_DAMAGE=$(if($DamageCheck -or $LifecycleCheck){'1'}else{'0'})
    $env:HOLLOWCONNECT_CHAMPION_LIFECYCLE=$(if($LifecycleCheck){'1'}else{'0'})
    $env:HOLLOWCONNECT_CHAMPION_REPEAT=$(if($RepeatChampion){'1'}else{'0'})
    if($LostKinTransfer){$env:HOLLOWCONNECT_LOST_KIN_LIFECYCLE='transfer'}
    if($Audit){
        $env:HOLLOWCONNECT_DREAM_SETTLEMENT='unclaimed'
        $env:HOLLOWCONNECT_DREAM_AUDIT=$Audit
        $env:HOLLOWCONNECT_DREAM_ASSERT='1'
    }
    foreach($taskScene in $Scenes) {
        $env:HOLLOWCONNECT_DREAM_VARIANT_SCENE=$taskScene
        $taskSuffix=$taskScene.ToLowerInvariant().Replace('_','-')
        if($Audit){$taskSuffix+='-'+$Audit}
        & (Join-Path $PSScriptRoot 'Run-Dream-Warriors.ps1') -Prefix ($Prefix+'-'+$taskSuffix) -PayloadPath $PayloadPath -Cases guest -Scenes $taskScene -Summoner host -GuestHistory 0
        if($Audit){
            $path=Join-Path $PSScriptRoot "../../.test-results/$Prefix-$taskSuffix-guest"
            $result=Get-Content -LiteralPath (Join-Path $path 'result.json') -Raw | ConvertFrom-Json
            if($result.outcome -ne 'passed' -or !$result.strictLogs){throw "Dream audit failed: $path"}
            foreach($role in 'host','guest'){
                if(!(Select-String -LiteralPath (Join-Path $path "$role.log") -SimpleMatch "FINAL PASS dream audit observations $Audit $taskScene" -Quiet)){
                    throw "Missing $role audit result: $path"
                }
            }
        }
    }
} finally {
    foreach($taskKey in $taskKeys){[Environment]::SetEnvironmentVariable($taskKey,$taskOriginal[$taskKey])}
}
