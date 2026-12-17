param([Parameter(Mandatory)][string]$Dnlib)
$ErrorActionPreference='Stop'
Add-Type -LiteralPath $Dnlib
$dll=Join-Path $PSScriptRoot '..\..\Qqyx3RExpansion\bin\Release\Qqyx3RExpansion.dll'
$m=[dnlib.DotNet.ModuleDefMD]::Load((Resolve-Path -LiteralPath $dll).Path)
function Body([string]$Type,[string]$Method){
    $t=$m.GetTypes() | Where-Object {$_.Name.String -ceq $Type} | Select-Object -First 1
    if(!$t){throw "Missing type: $Type"}
    $f=$t.Methods | Where-Object {$_.Name.String -ceq $Method -and $_.HasBody}
    if(!$f){throw "Missing method: $Type.$Method"}
    ($f | ForEach-Object {$_.Body.Instructions | ForEach-Object {"$($_.OpCode) $($_.Operand)"}})-join "`n"
}
function RequireTokens([string]$IL,[string[]]$Tokens){
    foreach($t in $Tokens){if(!$IL.Contains($t)){throw "Missing compiled path: $t"}}
}
RequireTokens (Body Warblade Configure) @('SetSkillPoints','SetHitDie','SetClassSkills','SetFortitudeSave','SetReflexSave','SetWillSave','AddToLevelEntry','BarbarianUncannyDodge','ImprovedUncannyDodge','41c8486641f7d6d4283ca9dae4147a9f','ModifyProgression')
RequireTokens (Body WarbladeAptitude Postfix) @('PrerequisiteClassLevel::Not','get_OwnerBlueprint','HasFact','ClassLevel','get_CharacterClass','48ac8db94d5de7645906c7d0ad3bcfbd')
RequireTokens (Body WarbladeCombatBonuses OnEventAboutToTrigger) @('get_CanActInCombat','RuleSavingThrow::AddModifier','RuleCalculateCMD::AddModifier','get_IsAttackOfOpportunity','AddModifier')
RequireTokens (Body WarbladeArdor Postfix) @('get_AttackBonusRule','get_AllBonuses','::Intelligence')
'PASS compiled class registration, prerequisite scope and rule event entry points.'
