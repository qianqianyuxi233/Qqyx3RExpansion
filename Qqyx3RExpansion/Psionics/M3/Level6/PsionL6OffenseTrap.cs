using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers;
using Kingmaker.RuleSystem;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Offense {
    internal static readonly PsionLearning.Power TrapPower=new(Trap,Prefix+"0008","Energy Trap","能量陷阱",6,11,1);
    internal static readonly BlueprintAbilityAreaEffect[] Traps=new BlueprintAbilityAreaEffect[4];
    internal const string TrapStun=Prefix+"0019", TrapNausea=Prefix+"0020";
    internal static bool TrapReady=>Traps.All(x=>x!=null);

    static partial void ConfigureSpecial() {
        ConfigureTrap();
        ConfigureFuseSpecial();
    }
    static partial void ConfigureFuseSpecial();

    private static void ConfigureTrap() {
        var icon=Icon(Trap);
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Trap,11,true,false,
            (int extra,out PsionicEffect effect)=>{effect=new(5+extra,1,0,extra/2,Trap);return extra>=0;}));
        PsionL4Attack.Condition("L6.Trap.Stun",TrapStun,"Energy Trap: Stunned","能量陷阱：震慑",icon,UnitCondition.Stunned);
        PsionL4Attack.Condition("L6.Trap.Nausea",TrapNausea,"Energy Trap: Nauseated","能量陷阱：恶心",icon,UnitCondition.Nauseated);
        const string en="A medium-range 20-ft burst deals 5d6; half on a successful save. The field lasts 1 round/ML. Each extra PP adds 1d6 to the burst only, and every 2 PP add +1 DC.";
        const string zh="中距 20 英尺爆发造成 5d6，豁免成功减半；余场每 ML 持续 1 轮。每额外投入 1 PP，只给初爆增加 1d6；每额外 2 PP，DC +1。";
        var ids=Enumerable.Range(11,4).Select(i=>Prefix+i.ToString("D4")).ToArray();
        PsionL4Attack.Ability(Trap,TrapPower.Guid,TrapPower.En,TrapPower.Zh,en,zh,icon,AbilityRange.Medium,true)
            .SetCanTargetPoint(true)
            .AddComponent(new AbilityVariants { m_Variants=ids.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray() }).Configure();
        for(int i=0;i<Energy.Length;i++) {
            var e=Energy[i];
            var fx=BlueprintTool.Get<BlueprintAbilityAreaEffect>(i==0?"d46313be45054b248a1f1656ddb38614":"6df1ac314d4e6e9418e34470b79f90d8");
            Traps[i]=AbilityAreaEffectConfigurator.New("QqyxPsionL6.TrapArea."+e.En,Prefix+(15+i).ToString("D4"))
                .OnConfigure(bp=>{
                    bp.Shape=AreaEffectShape.Cylinder; bp.Size=20.Feet(); bp.Fx=fx.Fx;
                    bp.AffectEnemies=true; bp.AffectDead=false; bp.SpellResistance=true;
                    bp.m_TickRoundAfterSpawn=false; bp.m_SkipTickRoundAfterSpawnRealtime=true;
                }).AddComponent(new PsionL6TrapArea { Kind=e.Kind }).Configure();
            var (detailEn,detailZh)=e.Kind switch {
                PsionEnergy.Cold=>("Cold burst: +1 damage per die, Fortitude half. While moving on the ice, Mobility DC 20 or DC 25 when charging avoids falling prone.",
                    "寒冷初爆每骰 +1，强韧减半。冰面移动需通过机动 DC 20；冲锋时 DC 为 25，失败会倒地。"),
                PsionEnergy.Electricity=>("Electricity: +2 DC and penetration. The lingering field stuns creatures using confirmed metal equipment for 1 round unless they pass Fortitude.",
                    "电击 DC 与穿抗 +2。余场内使用金属装备的生物若强韧失败，则震慑 1 轮。"),
                PsionEnergy.Fire=>("Fire burst: +1 damage per die. The field inflicts 1d6 nonlethal damage per round; it cannot kill through this damage.",
                    "火焰初爆每骰 +1。余场每轮造成 1d6 非致命伤害，不能靠这部分伤害杀死目标。"),
                _=>("Sonic burst: -1 damage per die. The field nauseates for 1 round unless the target passes Fortitude.",
                    "音波初爆每骰 −1。余场内强韧失败则恶心 1 轮。"),
            };
            PsionL4Attack.Ability(Trap+"."+e.En,ids[i],"Energy Trap: "+e.En,"能量陷阱："+e.Zh,
                en+" "+detailEn,zh+detailZh,icon,AbilityRange.Medium,true)
                .SetCanTargetPoint(true).SetSpellDescriptor(e.Descriptor)
                .SetLocalizedSavingThrow(PsionClass.L("L6.Trap.Save."+e.En,
                    i==0?"Fortitude half (initial)":"Reflex half (initial)",i==0?"强韧减半（初爆）":"反射减半（初爆）"))
                .OnConfigure(bp=>bp.m_Parent=BlueprintTool.GetRef<BlueprintAbilityReference>(TrapPower.Guid))
                .AddComponent(PsionL4Attack.Mark(Trap,e.Kind))
                .AddComponent(PsionL4Attack.Run(new PsionL6TrapSpawn{Index=i})).Configure();
        }
    }

    internal static bool Metal(UnitEntityData u) {
        // No 'metal' material on every mundane game item. Use explicit special-metal
        // flags plus native armor/weapon type identities that denote metal construction.
        if (u.Body.Armor.MaybeArmor?.Blueprint?.Type?.name is
            "ChainshirtType" or "ChainShirtType" or "ChainmailType" or "ChainMailType" or
            "BreastplateType" or "HalfplateType" or "HalfPlateType" or "FullplateType" or "FullPlateType" or "ScalemailType" or "ScaleMailType") return true;
        foreach(var item in new[]{u.Body.PrimaryHand.MaybeWeapon,u.Body.SecondaryHand.MaybeWeapon}) {
            var bp=item?.Blueprint;
            if (bp==null || bp.IsNatural || bp.IsUnarmed) continue;
            if (bp.DamageType.Physical.Material!=0) return true;
            if (bp.Category is WeaponCategory.Longsword or WeaponCategory.Shortsword or WeaponCategory.Greatsword
                or WeaponCategory.Rapier or WeaponCategory.Dagger or WeaponCategory.Scimitar or WeaponCategory.Falchion
                or WeaponCategory.Greataxe or WeaponCategory.Battleaxe or WeaponCategory.Handaxe) return true;
        }
        return false;
    }
}
public sealed class PsionL6TrapSpawn:ContextAction {
    public int Index;
    public override string GetCaption()=> "Create a persistent energy trap and resolve the initial burst";
    public override void RunAction() {
        if (Context?.SourceAbilityContext is not {} cast || cast.MaybeCaster is not {} caster
            || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan) || plan.Power.Id!=PsionL6Offense.Trap
            || !PsionL6Offense.ValidTarget(plan,caster,Target)) return;
        var point=Target.Point;
        PsionM4Bolster.Stamp(Context,plan.Bolstered);
        var area=AreaEffectsController.Spawn(Context,PsionL6Offense.Traps[Index],new TargetWrapper(point),
            TimeSpan.FromSeconds(6d*plan.Source.ManifesterLevel));
        if(area==null) return;
        var ctx=area.Context;
        var kind=PsionL6Offense.Energy[Index].Kind;
        int dice=5+plan.Cost-11;
        int bonus=kind switch {PsionEnergy.Cold or PsionEnergy.Fire=>dice,PsionEnergy.Sonic=>-dice,_=>0};
        foreach(var unit in Kingmaker.Designers.GameHelper.GetTargetsAround(point,20.Feet(),true,false).ToArray()) {
            if(!PsionL6TrapArea.Valid(ctx,area,unit) || !area.TryOvercomeSpellResistance(unit)) continue;
            var save=ctx.TriggerRule(new RuleSavingThrow(unit,
                kind==PsionEnergy.Cold?SavingThrowType.Fortitude:SavingThrowType.Reflex,ctx.Params.DC){Reason=ctx});
            using(ContextData<SavingThrowData>.Request().Setup(save))
            using(ctx.GetDataScope(unit))
                PsionL4Attack.Deal(PsionL4Attack.EnergyType(kind),dice,DiceType.D6,bonus+PsionM4Bolster.Flat(ctx,plan.Bolstered,dice),true,true,ctx);
        }
    }
}
public sealed class PsionL6TrapArea:AbilityAreaEffectLogic {
    public PsionEnergy Kind;
    internal static bool Valid(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit) =>
        ctx?.MaybeCaster!=null && unit is {IsInGame:true,Suppressed:false} && !unit.State.IsDead && unit.View!=null
        && !LineOfSightGeometry.Instance.HasObstacle(area.Position+Vector3.up*.3f,unit.EyePosition,0f);
    public override void OnUnitEnter(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit) {
        if (Kind!=PsionEnergy.Cold) Residue(ctx,area,unit);
        else if (unit.View?.IsMoving()==true) Residue(ctx,area,unit);
    }
    public override void OnUnitMove(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit) {
        if(Kind==PsionEnergy.Cold) Residue(ctx,area,unit);
    }
    public override void OnRound(MechanicsContext ctx,AreaEffectEntityData area) {
        if(Kind==PsionEnergy.Cold)return;
        foreach(var unit in area.InGameUnitsInside.ToArray()) Residue(ctx,area,unit);
    }
    private void Residue(MechanicsContext ctx,AreaEffectEntityData area,UnitEntityData unit) {
        if(!Valid(ctx,area,unit) || !area.TryOvercomeSpellResistance(unit)
            || Kind==PsionEnergy.Cold && (unit.State.Features.Flying || unit.View.IsMoving()==false)
            || Kind==PsionEnergy.Electricity && !PsionL6Offense.Metal(unit)
            || !unit.Ensure<PsionEnergyWallGate>().TryMark(area.UniqueId,PsionL3EnergyFields.RoundSlot())) return;
        switch(Kind) {
            case PsionEnergy.Cold:
                int dc=unit.Commands.Standard is UnitUseAbility { IsRunning:true } use
                    && use.Ability.Blueprint.GetComponent<AbilityCustomCharge>()!=null?25:20;
                if(!unit.State.HasConditionImmunity(UnitCondition.Prone) &&
                    !ctx.TriggerRule(new RuleSkillCheck(unit,StatType.SkillMobility,dc){Reason=ctx}).Success)
                    unit.State.Prone.ShouldBeActive=true;
                break;
            case PsionEnergy.Fire:
                if(PsionL4Attack.Living(unit))
                    unit.Parts.Ensure<PsionL6FireSubdual>().Add(ctx.TriggerRule(new RuleRollDice(ctx.MaybeCaster,new DiceFormula(1,DiceType.D6))).Result+PsionM4Bolster.Flat(ctx,PsionM4Bolster.Saved(ctx),1));
                break;
            default:
                if(ctx.TriggerRule(new RuleSavingThrow(unit,SavingThrowType.Fortitude,ctx.Params.DC){Reason=ctx}).IsPassed) return;
                using(ctx.GetDataScope(unit))
                    PsionL4Attack.ApplyTimed(Kind==PsionEnergy.Electricity?PsionL6Offense.TrapStun:PsionL6Offense.TrapNausea,6);
                break;
        }
    }
}

// The stock life controller reads the nonlethal stat, but normally routes an NPC
// past the threshold to Dead. This part owns only the fire field's additions.
public sealed class PsionL6FireSubdual:UnitPart,IUnitLifeStateChanged {
    private static readonly HashSet<PsionL6FireSubdual> Active=new();
    [JsonProperty] internal int Amount;
    [JsonProperty] private TimeSpan nextHeal;
    public override void OnPostLoad() { if(Amount>0) Active.Add(this); }
    internal void Add(int points) {
        if(points<=0 || Owner?.State.IsDead!=false)return;
        if(Amount==0)nextHeal=Game.Instance.TimeController.GameTime+TimeSpan.FromHours(1);
        points=(int)Math.Min(points,(long)int.MaxValue-Owner.Stats.DamageNonLethal.BaseValue);
        if(points<=0)return;
        Amount+=points;
        Owner.Stats.DamageNonLethal.BaseValue+=points;
        Active.Add(this);
        UnitLifeController.ForceTickOnUnit(Owner);
    }
    private void Recover(int points) {
        points=Math.Min(points,Amount);
        if(points<=0)return;
        Amount-=points;
        Owner.Stats.DamageNonLethal.BaseValue=Math.Max(0,Owner.Stats.DamageNonLethal.BaseValue-points);
        if(Amount<=0)Active.Remove(this);
    }
    public void HandleUnitLifeStateChanged(UnitEntityData unit,UnitLifeState prev) {
        if(unit==Owner && unit.State.IsDead)Recover(Amount);
    }

    [HarmonyPatch(typeof(Game),nameof(Game.Tick))]
    private static class TimeRecovery {
        private static void Prefix(Game __instance) {
            if(Active.Count==0 || __instance.IsLoadingSave || __instance.CurrentlyLoadedArea==null)return;
            var now=__instance.TimeController.GameTime;
            foreach(var debt in Active.ToArray()) {
                if(debt.Owner==null || debt.Owner.IsDisposed || debt.Amount<=0){Active.Remove(debt);continue;}
                if(now<debt.nextHeal)continue;
                long hours=1+(now-debt.nextHeal).Ticks/TimeSpan.TicksPerHour;
                debt.nextHeal+=TimeSpan.FromHours(hours);
                debt.Recover((int)Math.Min(debt.Amount,hours*Math.Max(1,debt.Owner.Descriptor.Progression.CharacterLevel)));
            }
        }
    }
    // Use the native post-resistance value, not the lethal-damage cap.
    internal static int MagicalRecoveryPoints(RuleHealDamage rule,bool ran) =>
        ran && !rule.IsFake && !rule.Interrupted ? Math.Max(0,rule.ValueWithoutReduction) : 0;
    [HarmonyPatch(typeof(RuleHealDamage),nameof(RuleHealDamage.OnTrigger))]
    private static class MagicalRecovery {
        private static void Postfix(RuleHealDamage __instance, bool __runOriginal) {
            int points=MagicalRecoveryPoints(__instance,__runOriginal);
            if(points>0) __instance.Target?.Get<PsionL6FireSubdual>()?.Recover(points);
        }
    }
    private static bool OwnThreshold(UnitEntityData unit) =>
        unit?.Get<PsionL6FireSubdual>() is { Amount:>0 } && !unit.State.IsDead && unit.HPLeft>0
        && !unit.State.MarkedForDeath && !unit.State.ForceKill && !unit.State.HasCondition(UnitCondition.Petrified)
        && (unit.Get<UnitPartNegativeLevels>()?.Count??0)<Math.Max(1,unit.Descriptor.Progression.CharacterLevel);
    [HarmonyPatch(typeof(UnitLifeController),nameof(UnitLifeController.ForceTickOnUnit))]
    private static class NeverKillFromSubdual {
        private static bool Prefix(UnitEntityData unit) {
            if(!OwnThreshold(unit) || unit.DamageNonLethal<unit.HPLeft)return true;
            // Nonlethal alone does not deal lethal damage, even to ordinary NPCs.
            UnitLifeController.SetLifeState(unit,unit.DamageNonLethal>unit.HPLeft
                ?UnitLifeState.Unconscious:UnitLifeState.Conscious);
            return false;
        }
    }
    [HarmonyPatch(typeof(UnitState),nameof(UnitState.HasCondition))]
    private static class StaggerAtEqualDamage {
        private static void Postfix(UnitState __instance,UnitCondition condition,ref bool __result) {
            var unit=__instance.Owner?.Unit;
            if(!__result && condition==UnitCondition.Staggered && OwnThreshold(unit) && unit.DamageNonLethal==unit.HPLeft)
                __result=true;
        }
    }
}

