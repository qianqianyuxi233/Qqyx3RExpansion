using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.Units;
using Kingmaker.Controllers.Combat;
using Kingmaker.Blueprints.Classes.Spells;
using System.Runtime.CompilerServices;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using ThreeR.Crystals;

namespace Qqyx3RExpansion.Crystals;

public enum CrystalFamily { Assault, Drinking, Frenzy, Screening, Arrows, Protection, Fiendslayer, Truedeath, Demolition, Phoenix }

/// <summary>Static definition metadata carried by the real generated enchantment.</summary>
public sealed class CrystalEffectMarker : BlueprintComponent {
    public CrystalFamily Family;
    public DamageEnergyType Energy;
    public int Tier;
}

internal static class CrystalMechanics {
    private const string Prefix="ddd7639a11e04718862a31163b";
    private static BlueprintBuff acidDebuff,coldDebuff,dazzleDebuff,fireDebuff;
    private static BlueprintUnitFactReference construct;
    private static bool ready;
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,object> ProcessedHits = new();
    private static readonly ConditionalWeakTable<RuleHealDamage,object> CrystalHeals = new();

    internal static void Configure() {
        if(ready)return;
        construct=BlueprintTool.GetRef<BlueprintUnitFactReference>("fd389783027d63343b4a5634bd81645f");
        acidDebuff=Debuff("Acid","Acid Assault","强酸袭击",1,new AddStatBonus{Stat=StatType.AC,Value=-1,Descriptor=ModifierDescriptor.UntypedStackable});
        coldDebuff=Debuff("Cold","Cold Assault","寒冷袭击",2,new AddStatBonus{Stat=StatType.Speed,Value=-10,Descriptor=ModifierDescriptor.UntypedStackable});
        dazzleDebuff=Debuff("Electricity","Electric Assault","电击袭击",3,new AddCondition{Condition=UnitCondition.Dazzled});
        fireDebuff=Debuff("Fire","Fire Assault","火焰袭击",4,new CrystalBurnOnce());
        ready=true;
    }
    private static BlueprintBuff Debuff(string key,string en,string zh,int index,BlueprintComponent component) =>
        BuffConfigurator.New("QqyxCrystal"+key+"Debuff",Prefix+index.ToString("D6"))
          .SetDisplayName(PsionClass.L("Crystal."+key+".Debuff.Name",en,zh))
          .SetDescription(PsionClass.L("Crystal."+key+".Debuff.Desc","Effect of greater energy assault crystal.","高级能量袭击晶体的附加效果。"))
          .SetIcon(IconLoader.Load("Items/crystal_assault_"+key.ToLowerInvariant()+"_3.png"))
          .OnConfigure(bp=>bp.Stacking=StackingType.Replace)
          .AddComponent(component).Configure();

    internal static bool Living(UnitEntityData unit) => unit!=null && !unit.Descriptor.IsUndead && !unit.Descriptor.HasFact(construct.Get());
    internal static bool Frenzied(UnitEntityData unit) => Living(unit) && unit.HPLeft>0 && (long)unit.HPLeft*2<unit.MaxHP;
    internal static int TierBonus(int tier) => tier switch {1=>1,2=>3,3=>5,_=>0};
    internal static int ScreeningPenalty(int tier) => tier switch{1=>2,2=>5,3=>10,_=>0};
    internal static int ArrowBonus(int tier) => tier is 2 or 3 ? 5 : tier==1 ? 2 : 0;

    internal static IEnumerable<(ItemEnchantment Fact,CrystalEffectMarker Marker)> Effects(ItemEntity item, CrystalFamily family) {
        if(item==null) yield break;
        // The shield's armour component is not an independent player-selected host.
        IEnumerable<ItemEnchantment> enchantments=item.Enchantments;
        if(item is ItemEntityShield shield && shield.ArmorComponent!=null)
            enchantments=enchantments.Concat(shield.ArmorComponent.Enchantments).Distinct();
        foreach(var fact in enchantments) {
            if(fact.Active && fact.Blueprint.GetComponent<CrystalEffectMarker>() is {} mark &&
                mark.Family==family && CrystalApi.TryResolve(fact,out _)) yield return (fact,mark);
        }
    }
    internal static IEnumerable<(ItemEnchantment Fact,CrystalEffectMarker Marker)> ArmorEffects(UnitEntityData unit,CrystalFamily family) =>
        Effects(unit?.Body.Armor.MaybeArmor,family);
    internal static IEnumerable<(ItemEnchantment Fact,CrystalEffectMarker Marker)> ShieldEffects(UnitEntityData unit,CrystalFamily family) {
        if(unit==null)yield break;
        var a=unit.Body.PrimaryHand.MaybeShield;var b=unit.Body.SecondaryHand.MaybeShield;
        foreach(var e in Effects(a,family))yield return e;
        if(!ReferenceEquals(a,b)) foreach(var e in Effects(b,family))yield return e;
    }

    // At this stage all primary/rider DamageDescription entries from native weapon
    // enchantments already exist. A same-element effect ON THIS WEAPON is not stacked.
    [HarmonyPatch(typeof(RuleCalculateWeaponStats),nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class AssaultDice {
        static void Postfix(RuleCalculateWeaponStats __instance) {
            if(!ready||__instance.Weapon==null||Rulebook.CurrentContext?.LastEvent<RuleAttackWithWeapon>()?.SkipMainDamage==true)return;
            foreach(var e in Effects(__instance.Weapon,CrystalFamily.Assault)) {
                var element=e.Marker.Energy;
                bool same=__instance.DamageDescription.Any(d=>d.TypeDescription.Type==DamageType.Energy &&
                    d.TypeDescription.Energy==element &&
                    (ReferenceEquals(d,__instance.DamageDescription.FirstOrDefault()) ||
                     d.SourceFact is ItemEnchantment existing && ReferenceEquals(existing.Owner,__instance.Weapon)));
                if(same)continue;
                __instance.DamageDescription.Add(new DamageDescription {
                    TypeDescription=new DamageTypeDescription { Type=DamageType.Energy,Energy=element },
                    Dice=e.Marker.Tier==1?DiceFormula.Zero:new DiceFormula(1,DiceType.D6),
                    SourceFact=e.Fact,
                    Bonus=e.Marker.Tier==1?1:0
                });
            }
        }
    }
    // One event per actual hit; a weapon-based proc/spell or detached rider cannot
    // masquerade as a weapon attack. The pool spends actual restored hit points.
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class HitEffects {
        static void Postfix(RuleDealDamage __instance) {
            if(!ready||__instance.IsFake||__instance.Result<=0)return;
            var weapon=__instance.DamageBundle.Weapon;
            var attack=__instance.AttackRoll?.RuleAttackWithWeapon ?? __instance.Reason?.Rule as RuleAttackWithWeapon;
            if(weapon==null||attack?.Weapon!=weapon||attack.SkipMainDamage||attack.AttackRoll?.IsHit!=true||attack.Initiator!=__instance.Initiator||attack.Target!=__instance.Target)return;
            if(!ReferenceEquals(attack.AttackRoll,__instance.AttackRoll) && __instance.Reason?.Rule!=attack)return;
            if(ProcessedHits.TryGetValue(attack,out _))return;
            ProcessedHits.Add(attack,new object());
            if(Living(__instance.Target)) {
                foreach(var e in Effects(weapon,CrystalFamily.Drinking)) {
                    if(!CrystalApi.TryResolve(e.Fact,out var link))continue;
                    int requested=Math.Min(Math.Min(TierBonus(e.Marker.Tier),link.Remaining),attack.Initiator.Damage);
                    if(requested<=0)continue;
                    var heal=new RuleHealDamage(attack.Initiator,attack.Initiator,requested);
                    CrystalHeals.Add(heal,new object());
                    Rulebook.Trigger(heal);
                    // Real healing can be reduced by native prevention/modifiers.
                    if(heal.Value>0) link.TrySpend(Math.Min(requested,heal.Value));
                }
            }
            if(__instance.Target.State.IsDead)return;
            CrystalWaveTwo.Mark(attack);
            foreach(var e in Effects(weapon,CrystalFamily.Assault)) {
                if(e.Marker.Tier!=3)continue;
                var bp=e.Marker.Energy switch {
                    DamageEnergyType.Acid=>acidDebuff,
                    DamageEnergyType.Cold=>coldDebuff,
                    DamageEnergyType.Electricity=>dazzleDebuff,
                    DamageEnergyType.Fire=>fireDebuff,
                    _=>null
                };
                if(bp==null)continue;
                var target=attack.Target;
                if(bp==fireDebuff) {
                    // First hit schedules a single burn; later hits do not reset
                    // the deadline or give a second copy.
                    if(target.Buffs.GetBuff(bp)!=null)continue;
                    target.Buffs.AddBuff(bp,attack.Initiator,
                        NineSwords.WhiteRaven.IsTb?(TimeSpan?)null:TimeSpan.FromSeconds(7));
                } else target.Buffs.AddBuff(bp,attack.Initiator,TimeSpan.FromSeconds(6));
            }
        }
    }
    [HarmonyPatch(typeof(RuleHealDamage),nameof(RuleHealDamage.OnTrigger))]
    private static class LimitHealing {
        static void Prefix(RuleHealDamage __instance) {
            if(!CrystalHeals.TryGetValue(__instance,out _))return;
            __instance.ClearModifiers();
            __instance.AdditionalBonus.Clear();
            __instance.Empower.CopySources(__instance.Empower,false);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateWeaponStats),nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class FrenzyDamage {
        static void Prefix(RuleCalculateWeaponStats __instance) {
            if(!ready||__instance.Weapon==null||!Frenzied(__instance.Initiator)||__instance.Weapon.Blueprint.Category is WeaponCategory.Touch or WeaponCategory.Ray or WeaponCategory.KineticBlast)return;
            foreach(var e in ArmorEffects(__instance.Initiator,CrystalFamily.Frenzy))
                __instance.AddDamageModifier(TierBonus(e.Marker.Tier),e.Fact,ModifierDescriptor.Morale);
        }
    }
    [HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
    private static class FrenzyFear {
        static void Prefix(RuleSavingThrow __instance) {
            if(!ready||!Frenzied(__instance.Initiator)||
               __instance.Reason.Context?.SpellDescriptor.HasAnyFlag(SpellDescriptor.Fear)!=true)return;
            foreach(var e in ArmorEffects(__instance.Initiator,CrystalFamily.Frenzy))
                __instance.AddModifier(TierBonus(e.Marker.Tier),e.Fact,ModifierDescriptor.Morale);
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class ScreenTouch {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(!ready||__instance.Initiator==null)return;
            var roll=Rulebook.CurrentContext?.LastEvent<RuleAttackRoll>();
            if(roll==null||roll.Initiator!=__instance.Initiator||roll.Target!=__instance.Target||
               roll.Weapon!=__instance.Weapon||!roll.AttackType.IsTouch())return;
            bool incorporeal = __instance.Initiator.Descriptor.Facts.List.Any(f=>f.Active &&
              (f.Blueprint.AssetGuid.ToString()=="c4a7f98d743bc784c9d4cf2105852c39" || f.Blueprint.GetComponent<AddIncorporealDamageDivisor>()!=null));
            if(!incorporeal)return;
            foreach(var e in ArmorEffects(__instance.Target,CrystalFamily.Screening))
                __instance.AddModifier(-ScreeningPenalty(e.Marker.Tier),e.Fact,ModifierDescriptor.UntypedStackable);
        }
    }
    // Only lend the native flag during the native projectile decision. This
    // avoids drifting retain counts on repeated equip/unequip or old save load,
    // and lets the vanilla once-per-round deflection clock remain authoritative.
    [HarmonyPatch(typeof(UnitCombatState),"CannotBeDeflected")]
    private static class ArrowProjectile {
        static void Prefix(UnitCombatState __instance,ref bool __state) {
            if(!ready||__instance.Unit==null||__instance.Unit.State.Features.DeflectArrows)return;
            if(!ShieldEffects(__instance.Unit,CrystalFamily.Arrows).Any(e=>e.Marker.Tier==3))return;
            __instance.Unit.State.Features.DeflectArrows.Retain();
            __state=true;
        }
        static Exception Finalizer(UnitCombatState __instance,bool __state,Exception __exception) {
            if(__state)__instance.Unit.State.Features.DeflectArrows.Release();
            return __exception;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAC),nameof(RuleCalculateAC.OnTrigger))]
    private static class RangedAC {
        static void Prefix(RuleCalculateAC __instance) {
            if(!ready||!__instance.AttackType.IsRanged()||__instance.AttackType.IsTouch())return;
            var e=ShieldEffects(__instance.Target,CrystalFamily.Arrows).OrderByDescending(x=>x.Marker.Tier).FirstOrDefault();
            if(e.Fact!=null)__instance.AddModifier(ArrowBonus(e.Marker.Tier),e.Fact,ModifierDescriptor.UntypedStackable);
        }
    }
}

/// <summary>Native DR integrates the pool as one nonstacking resistance source, spending only when it actually prevents damage.</summary>
public sealed class CrystalEnergyResistance : AddDamageResistanceEnergy {
    public int Capacity;
    public override bool ShouldBeRemoved(ComponentRuntime runtime) => false;
    public override bool Bypassed(ComponentRuntime runtime, BaseDamage damage, ItemEntityWeapon weapon) => damage.IgnoreReduction || Rulebook.CurrentContext?.LastEvent<RuleCalculateDamage>()?.ParentRule.IgnoreDamageReduction==true || base.Bypassed(runtime,damage,weapon);
    public override int CalculateRemainingPool(ComponentRuntime runtime) {
        // AddUnitFactEquipment creates an ordinary hidden feature with SourceItem
        // assigned; use the live shield enchantment to avoid a stale ledger.
        var unit=runtime.Owner;
        foreach(var e in CrystalMechanics.ShieldEffects(unit,CrystalFamily.Protection))
            if(e.Marker.Energy==Type && ReferenceEquals(runtime.Fact.SourceItem,e.Fact.Owner) &&
               CrystalApi.TryResolve(e.Fact,out var link)) return Math.Min(Capacity,link.Remaining);
        return 0;
    }
    public override void OnSpendPool(ComponentRuntime runtime,int damage) {
        var rule=Rulebook.CurrentContext?.LastEvent<RuleCalculateDamage>();
        if(damage<=0||rule==null||rule.ParentRule.IsFake)return;
        var unit=runtime.Owner;
        foreach(var e in CrystalMechanics.ShieldEffects(unit,CrystalFamily.Protection))
            if(e.Marker.Energy==Type && ReferenceEquals(runtime.Fact.SourceItem,e.Fact.Owner) &&
                CrystalApi.TryResolve(e.Fact,out var link)) {link.TrySpend(Math.Min(Math.Min(damage,Value.Calculate(runtime.Fact.MaybeContext)),link.Remaining));return;}
    }
}
/// <summary>Fire's one deferred 1d6 tick, including correct TB target turn and cleanup on RT switch.</summary>
public sealed class CrystalBurnOnce : UnitFactComponentDelegate, ITickEachRound, ITurnBasedModeHandler,
    IUnitCombatHandler, ITurnBasedModeEnabledHandler {
    private void Burn() {
        if(Fact is not Buff buff)return;
        var caster=buff.Context?.MaybeCaster;
        if(caster!=null&&!Owner.State.IsDead&&!buff.IsSuppressed) {
            var damage=new EnergyDamage(new DiceFormula(1,DiceType.D6),0,DamageEnergyType.Fire){SourceFact=Fact};
            var rule=new RuleDealDamage(caster,Owner,new DamageBundle(damage));
            Rulebook.Trigger(rule);
        }
        buff.Remove();
    }
    public void OnNewRound() {if(!NineSwords.WhiteRaven.IsTb)Burn();}
    public void HandleTurnStarted(UnitEntityData unit) {if(unit==Owner)Burn();}
    public void HandleUnitJoinCombat(UnitEntityData unit){}
    public void HandleUnitLeaveCombat(UnitEntityData unit){if(unit==Owner && Fact is Buff b)b.Remove();}
    public void HandleSurpriseRoundStarted(){}
    public void HandleRoundStarted(int round){}
    public void HandleUnitControlChanged(UnitEntityData unit){}
    public void HandleUnitNotSurprised(UnitEntityData unit,RuleSkillCheck perceptionCheck){}
    public void HandleTurnBasedModeStateChanged(bool enabled){if(!enabled&&Fact is Buff b&&b.IsPermanent)b.Remove();}
    public void UpdateMandatoryTurnBasedModeState(){}
}
