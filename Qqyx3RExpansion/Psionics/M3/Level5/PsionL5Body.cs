using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Abilities.Components.TargetCheckers;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Body {
    internal const string Body = "crystal-body", Revive = "psionic-revivify";
    internal const string BodyBuff = PsionL5.Prefix+"5104";
    internal const string DyingBuff = PsionL5.Prefix+"5105";
    internal const string RaiseDead = "a0fc99f0933d01643b2b8fe570caa4c5";
    internal const SpellDescriptor Immune = SpellDescriptor.Blindness | SpellDescriptor.Disease | SpellDescriptor.Poison |
        SpellDescriptor.Stun | SpellDescriptor.Sleep | SpellDescriptor.Paralysis;

    internal static void Configure() {
        var body = PsionL5.Powers.Single(x=>x.Id==Body);
        var revive = PsionL5.Powers.Single(x=>x.Id==Revive);
        PsionL5.Buff(Body, BodyBuff).AddComponent(new AddDamageResistancePhysical {
            Value=5, BypassedByMaterial=true, Material=PhysicalDamageMaterial.Adamantite,
        }).AddComponent(new AddEnergyDamageImmunity { EnergyType=DamageEnergyType.Electricity })
            .AddComponent(new BuffDescriptorImmunity { Descriptor=Immune })
            .AddComponent(new AddImmunityToCriticalHits())
            .AddComponent(new AddImmunityToAbilityScoreDamage { Drain=false, StatTypes=Array.Empty<StatType>() })
            .Configure();
        PsionL5.Buff(PsionL5.Crush,DyingBuff).AddComponent(new QqyxL5DyingCondition()).Configure();
        foreach(var power in new[]{body,revive})
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(power.Id,power.Cost,false,power.Id==Body,
                (int extra,out PsionicEffect effect)=> {
                    effect=new PsionicEffect(0,0,0,0,power.Id); return extra==0;
                }));
        PsionL4Attack.Ability(Body,body.Guid,body.En,body.Zh,
            "For 1 round per ML: DR 5/adamantine, immunity to electricity and the listed disabling effects, critical hits and ability damage. Acid, cold and sonic deal half damage. Unarmed strikes deal slashing damage.",
            "每 ML 持续 1 轮。获得伤害减免 5/精金，免疫电击、目盲、疾病、毒素、震慑、睡眠、麻痹、重击和属性伤害；强酸、寒冷和音波半伤。徒手打击改为挥砍伤害。",
            PsionL5.Icon(Body),AbilityRange.Personal,false).SetCanTargetSelf(true)
            .AddComponent(PsionL4Attack.Mark(Body)).AddComponent(PsionL4Attack.Run(new QqyxL5BodyAction())).Configure();
        var material=BlueprintTool.Get<BlueprintAbility>(RaiseDead).MaterialComponent;
        if(material?.Item==null || material.Count!=1) throw new InvalidOperationException("Native Raise Dead diamond reference changed.");
        PsionL4Attack.Ability(Revive,revive.Guid,revive.En,revive.Zh,
            "Touch a companion who died within the last round. They return at −1 HP without losing levels. Consumes one diamond.",
            "接触一轮内死亡的队友，使其恢复至稳定的 −1 HP；不损失等级。消耗一颗钻石。",
            PsionL5.Icon(Revive),AbilityRange.Touch,true).SetCanTargetFriends(true)
            .OnConfigure(bp=>{
                bp.IgnoreSpellResistanceForAlly=true;
                bp.MaterialComponent=new BlueprintAbility.MaterialComponentData { m_Item=material.m_Item, Count=material.Count };
            }).AddComponent(new QqyxL5RecentDeath())
            .AddComponent(PsionL4Attack.Mark(Revive)).AddComponent(PsionL4Attack.Run(new QqyxL5BodyAction())).Configure();
    }
    internal static bool Recent(UnitEntityData caster, UnitEntityData unit) {
        if(caster==null || unit==null || unit==caster || !unit.IsPlayerFaction || !unit.IsInCompanionRoster()
            || !caster.IsAlly(unit) || !unit.State.IsDead || unit.State.HasCondition(UnitCondition.Petrified)) return false;
        var age=Game.Instance.TimeController.GameTime-unit.State.DeathTime;
        return age>=TimeSpan.Zero && age<=TimeSpan.FromSeconds(6);
    }

    internal static void Dying(UnitEntityData unit, MechanicsContext context) {
        if(unit.State.IsDead || unit.HPLeft < -1 || unit.Stats.Constitution.ModifiedValue <= 1
            || unit.State.Features.Infallible) return;
        if(unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(DyingBuff))==null)
            unit.Descriptor.AddBuff(BlueprintTool.Get<BlueprintBuff>(DyingBuff),context);
        unit.Descriptor.Damage=unit.Stats.HitPoints+1;
        UnitLifeController.ForceTickOnUnit(unit);
    }

    [HarmonyPatch(typeof(RuleCalculateWeaponStats),nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class CrystalHands {
        private static void Postfix(RuleCalculateWeaponStats __instance) {
            var unit=__instance.Initiator;
            if(__instance.Weapon?.Blueprint.Category!=WeaponCategory.UnarmedStrike ||
                !PsionL4Buffs.Has(unit,BodyBuff) || __instance.DamageDescription.Count==0)return;
            var main=__instance.DamageDescription[0];
            main.TypeDescription.Physical.Form=PhysicalDamageForm.Slashing;
            var die=unit.State.Size switch {Size.Tiny=>DiceType.D3,Size.Small=>DiceType.D4,Size.Large=>DiceType.D8,_=>DiceType.D6};
            main.SetDice(new ModifiableDiceFormula(new DiceFormula(1,die)));
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.CanTarget),typeof(TargetWrapper))]
    private static class CannotDrink {
        private static void Postfix(AbilityData __instance,ref bool __result) {
            if(__result && __instance.SourceItemUsableBlueprint?.Type==Kingmaker.Blueprints.Items.Equipment.UsableItemType.Potion &&
                PsionL4Buffs.Has(__instance.Caster?.Unit,BodyBuff))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitLifeController), "TryUseFerocity")]
    private static class SuppressFerocityWhileDying {
        private static bool Prefix(UnitDescriptor unit,ref bool __result) {
            if(!PsionL4Buffs.Has(unit?.Unit,DyingBuff)) return true;
            __result=false; return false;
        }
    }
}

public sealed class QqyxL5RecentDeath : BlueprintComponent,IAbilityTargetRestriction,ICanTargetDeadUnits {
    public bool IsTargetRestrictionPassed(UnitEntityData caster, TargetWrapper t)=>PsionL5Body.Recent(caster,t?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper t)=>
        PsionClass.Text("Select a companion who died in the last round.","请选择一轮内死亡的队友。");
}

public sealed class QqyxL5BodyAction : ContextAction {
    public override string GetCaption()=> "Resolve crystal body or immediate psionic revival";
    public override void RunAction() {
        if(Context?.SourceAbilityContext is not { } source || source.MaybeCaster is not { } caster
            || !PsionicHarmonyPatches.TryGetPlan(source,out var plan)) return;
        if(plan.Power.Id==PsionL5Body.Body) {
            PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
                m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionL5Body.BodyBuff),
                UseDurationSeconds=true,DurationSeconds=6*plan.Source.ManifesterLevel,
            },plan.Power).RunAction();
        } else if(plan.Power.Id==PsionL5Body.Revive && Target?.Unit is { } unit && PsionL5Body.Recent(caster,unit)) {
            unit.Descriptor.Damage=Math.Max(0,unit.Stats.HitPoints-1);
            unit.Descriptor.Resurrect(caster,0f,false);
            PsionL5Body.Dying(unit,Context);
        }
    }
}

public sealed class QqyxL5DyingCondition : UnitFactComponentDelegate, ITickEachRound,IUnitSubscriber,Kingmaker.PubSubSystem.ISubscriber {
    public override void OnTurnOn()=>Owner.State.Features.AllowDyingCondition.Retain();
    public override void OnTurnOff()=>Owner.State.Features.AllowDyingCondition.Release();
    public void OnNewRound() {
        if(Owner.State.IsDead || Owner.HPLeft>=0) Owner.RemoveFact(Fact);
    }
}
