using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Controllers.Units;
using Kingmaker.Controllers.Combat;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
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
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Crystals;
internal static class CrystalWaveTwo {
    internal const string Undead="734a29b693e9ec346ba2951b27987e33",Construct="fd389783027d63343b4a5634bd81645f",Outsider="9054d3988d491d944ac144e27b6bc318";
    private static BlueprintUnitFactReference construct,outsider;
    internal static BlueprintBuff Burden,Anchor;
    internal static readonly BlueprintBuff[] Brands=new BlueprintBuff[3];
    internal static void Configure(){
        if(Burden!=null)return;
        outsider=BlueprintTool.GetRef<BlueprintUnitFactReference>(Outsider);
        construct=BlueprintTool.GetRef<BlueprintUnitFactReference>(Construct);
        var native=BlueprintTool.Get<BlueprintBuff>("e68d6527396a4383b4600f56fe7aa201").GetComponent<ForbidSpecificSpellsCast>();
        Anchor=Make(5,"FiendAnchor","Fiendslayer: Anchored","魔裔杀手：次元锚","Stops dimensional travel as dimensional anchor.","如同次元锚一般阻止传送。","fiendslayer_3",new ForbidSpecificSpellsCast{m_Spells=native.m_Spells.ToArray(),UseSpellDescriptor=native.UseSpellDescriptor,SpellDescriptor=native.SpellDescriptor,OnForbiddenCastAttempt=new ActionList()},StackingType.Replace);
        for(int i=0;i<3;i++)Brands[i]=Make(6+i,"PhoenixBrand"+(i+1),"Phoenix Ash","凤凰灰烬","Burns once on the attacker's next turn.","在攻击者下次回合开始时造成一次火焰伤害。","phoenix_"+(i+1),new PhoenixBurn{Amount=CrystalMechanics.TierBonus(i+1)},StackingType.Stack);
        Burden=Make(9,"FiendBurden","Fiendslayer: Negative Level","魔裔杀手：负向等级","One negative level while wielding the weapon. Restoration does not remove it.","持用武器期间获得1个负向等级，复原术不能移除。","fiendslayer_1",new FiendBoundNegativeLevel(),StackingType.Stack);
    }
    private static BlueprintBuff Make(int index,string key,string en,string zh,string desc,string zhDesc,string icon,BlueprintComponent component,StackingType stacking)=>
        BuffConfigurator.New("QqyxCrystal"+key,"ddd7639a11e04718862a31163b"+index.ToString("D6"))
        .SetDisplayName(PsionClass.L("Crystal."+key+".Name",en,zh))
        .SetDescription(PsionClass.L("Crystal."+key+".Description",desc,zhDesc))
        .SetIcon(IconLoader.Load("Items/crystal_"+icon+".png")).OnConfigure(b=>b.Stacking=stacking).AddComponent(component).Configure();
    internal static bool Evil(UnitEntityData u)=>u!=null && u.Descriptor.Alignment.ValueRaw.HasComponent(AlignmentComponent.Evil);
    internal static bool Matches(UnitEntityData unit,CrystalFamily family)=>unit!=null && family switch {
        CrystalFamily.Fiendslayer=>Evil(unit)&&unit.Descriptor.HasFact(outsider.Get()),
        CrystalFamily.Truedeath=>unit.Descriptor.IsUndead,
        CrystalFamily.Demolition=>unit.Descriptor.HasFact(construct.Get()),_=>false};
    private static RuleAttackWithWeapon Direct(RuleDealDamage evt) {
        var a=evt?.AttackRoll?.RuleAttackWithWeapon??evt?.Reason?.Rule as RuleAttackWithWeapon;
        return a!=null&&!a.SkipMainDamage && a.Weapon==evt.DamageBundle.Weapon && a.Target==evt.Target && a.Initiator==evt.Initiator && (evt.Reason?.Rule==a || a.AttackRoll==evt.AttackRoll) ? a:null;
    }
    internal static void Mark(RuleAttackWithWeapon attack){
        var ef=CrystalMechanics.Effects(attack.Weapon,CrystalFamily.Phoenix).FirstOrDefault();
        if(ef.Fact==null || !attack.Initiator.IsEnemy(attack.Target))return;
        var brand=Brands[ef.Marker.Tier-1];
        foreach(var old in attack.Target.Buffs.Enumerable.ToArray()){
            int idx=Array.IndexOf(Brands,old.Blueprint);
            if(idx<0||old.Context?.MaybeCaster!=attack.Initiator)continue;
            if(idx+1>=ef.Marker.Tier)return;
            old.Remove();
        }
        var b=attack.Target.Buffs.AddBuff(brand,attack.Initiator,(TimeSpan?)null);
        if(b!=null)b.IsNotDispelable=true;
    }
    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    internal static class CreatureDamage {
        internal static void Postfix(RulePrepareDamage __instance) {
            var a=Direct(__instance.ParentRule);
            if(a==null||a.AttackRoll?.IsHit!=true||__instance.DamageBundle.WeaponDamage is not {} primary)return;
            foreach(var f in a.Weapon.Enchantments){
                var m=f.Blueprint.GetComponent<CrystalEffectMarker>();
                if(!f.Active || m==null || !Matches(a.Target,m.Family)|| !ThreeR.Crystals.CrystalApi.TryResolve(f,out _))continue;
                var bonus=primary.CreateTypeDescription().GetDamageDescriptor(new DiceFormula(1,DiceType.D6),0).CreateDamage();
                bonus.SourceFact=f;bonus.CriticalModifier=null;bonus.Reality=primary.Reality;__instance.Add(bonus);break;
            }
        }
    }
    // Qualify the physical damage copy only during vanilla DR evaluation (no change to
    // regeneration, alignment, material, other holders, or AND/OR semantics).
    [HarmonyPatch(typeof(AddDamageResistancePhysical),nameof(AddDamageResistancePhysical.Hit))]
    internal static class CrystalDR {
        internal static void Prefix(AddDamageResistancePhysical __instance,AddDamageResistanceBase.ComponentRuntime runtime,ref BaseDamage d,ItemEntityWeapon weapon){
            if(weapon==null||d is not PhysicalDamage phys||(!__instance.BypassedByAlignment&&!__instance.BypassedByMaterial))return;
            var evt=Rulebook.CurrentContext?.LastEvent<RuleCalculateDamage>();
            if(evt==null||Direct(evt.ParentRule)?.Weapon!=weapon)return;
            if(!ReferenceEquals(d,evt.DamageBundle.WeaponDamage)&&!d.Precision&& d.SourceFact is not ItemEnchantment)return;
            bool good=__instance.BypassedByAlignment&&CrystalMechanics.Effects(weapon,CrystalFamily.Fiendslayer).Any(e=>e.Marker.Tier>=2);
            bool metal=__instance.BypassedByMaterial&& Matches(runtime.Owner,CrystalFamily.Demolition)&& CrystalMechanics.Effects(weapon,CrystalFamily.Demolition).Any(e=>e.Marker.Tier>=2);
            if(!good&&!metal)return;
            var copy=(PhysicalDamage)phys.Copy();copy.Reality=phys.Reality;copy.AddAlignment(phys.AlignmentsMask);
            if(good)copy.AddAlignment(DamageAlignment.Good);
            if(metal)copy.AddMaterial(PhysicalDamageMaterial.Adamantite);
            d=copy;
        }
    }
    internal static bool Bypass(EntityFact original,UnitEntityData target,ItemEntityWeapon weapon){
        if(weapon==null ||target==null||original==null)return false;
        // Only a type-granted immunity (an independent spell, item or Fortification is never skipped).
        for(int n=0;n<12&&original!=null;n++,original=original.SourceFact){
            var id=original.Blueprint.AssetGuid.ToString();
            var family=id==Undead?CrystalFamily.Truedeath:id==Construct?CrystalFamily.Demolition:(CrystalFamily)(-1);
            if((int)family>=0 && Matches(target,family) && CrystalMechanics.Effects(weapon,family).Any(e=>e.Marker.Tier==3))return true;
        }
        return false;
    }
    [HarmonyPatch]
    internal static class TypeImmunity {
        static IEnumerable<MethodBase> TargetMethods(){
            foreach(var type in new[]{typeof(AddImmunityToCriticalHits),typeof(AddImmunityToPrecisionDamage)})
                foreach(var eventType in new[]{typeof(RuleAttackRoll),typeof(RuleCalculateDamage)})
                    yield return AccessTools.Method(type,"OnEventAboutToTrigger",new[]{eventType});
        }
        static bool Prefix(UnitFactComponentDelegate __instance,object __0) {
            if(__0 is RuleAttackRoll roll)return !Bypass(__instance.Fact,roll.Target,roll.Weapon);
            if(__0 is RuleCalculateDamage d && Direct(d.ParentRule) is {} a)return !Bypass(__instance.Fact,d.Target,a.Weapon);
            return true;
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeaponResolve),nameof(RuleAttackWithWeaponResolve.OnTrigger))]
    internal static class AnchorOnCrit{
        internal static void Postfix(RuleAttackWithWeaponResolve __instance){
            var a=__instance.AttackWithWeapon;
            if(a?.AttackRoll?.IsHit!=true||!a.AttackRoll.IsCriticalConfirmed||a.AttackRoll.ImmuneToCriticalHit||a.SkipMainDamage||a.Target.State.IsDead ||__instance.Damage?.IsFake==true)return;
            if(CrystalMechanics.Effects(a.Weapon,CrystalFamily.Fiendslayer).Any(x=>x.Marker.Tier==3) && Matches(a.Target,CrystalFamily.Fiendslayer))
                a.Target.Buffs.AddBuff(Anchor,a.Initiator,TimeSpan.FromSeconds(6));
        }
    }
}
public sealed class FiendBoundNegativeLevel:NegativeLevelComponent {
    public override void OnActivate(){((IApplyNegativeLevel)this).Apply(1);}
    public override void OnRemoved(){}
    public override void OnApplyPostLoadFixes(){}
}
public sealed class FiendBearer:ItemEnchantmentComponentDelegate<ItemEntity,AddUnitFactEquipmentData>,IAlignmentChangeHandler {
    public override void OnActivate(){Refresh();}
    public override void OnDeactivate(){Remove();}
    public override void OnApplyPostLoadFixes(){if(Fact.Active)Refresh();}
    public void HandleAlignmentChange(UnitEntityData unit,Alignment newAlignment,Alignment prevAlignment){if(Fact.Active&&Owner.Wielder==unit)Refresh();}
    private void Remove(){if(Data.AddedFact is Buff b)b.Remove();Data.AddedFact=null;}
    private void Refresh(){
        var u=Owner.Wielder;
        if(!CrystalWaveTwo.Evil(u)){Remove();return;}
        if(Data.AddedFact is Buff existing && existing.Owner==u && !existing.IsDisposed)return;
        Remove(); var b=u.Buffs.AddBuff(CrystalWaveTwo.Burden,u,(TimeSpan?)null);
        if(b==null)return;b.SetSourceItem(Owner);b.IsNotDispelable=true;Data.AddedFact=b;
    }
}
public sealed class PhoenixBurn:UnitFactComponentDelegate,ITickEachRound,ITurnBasedModeHandler,IUnitCombatHandler,ITurnBasedModeEnabledHandler{
    public int Amount;
    private void Burn(){
        if(Fact is not Buff b)return;var caster=b.Context?.MaybeCaster;
        var target=Owner; int amount=Amount; bool active=!b.IsSuppressed; b.Remove();
        if(active&&caster!=null&&target!=null&&!target.State.IsDead){
            var dmg=new EnergyDamage(DiceFormula.Zero,amount,DamageEnergyType.Fire);
            Rulebook.Trigger(new RuleDealDamage(caster,target,new DamageBundle(dmg)));
        }
    }
    public void OnNewRound(){if(!NineSwords.WhiteRaven.IsTb)Burn();}
    public void HandleTurnStarted(UnitEntityData u){if(u==Fact.MaybeContext?.MaybeCaster)Burn();}
    public void HandleUnitLeaveCombat(UnitEntityData u){if(u==Owner||u==Fact.MaybeContext?.MaybeCaster)((Buff)Fact).Remove();}
    public void HandleUnitJoinCombat(UnitEntityData u){}
    public void HandleSurpriseRoundStarted(){}
    public void HandleRoundStarted(int r){}
    public void HandleUnitControlChanged(UnitEntityData u){}
    public void HandleUnitNotSurprised(UnitEntityData u,RuleSkillCheck r){}
    public void HandleTurnBasedModeStateChanged(bool enabled){}
    public void UpdateMandatoryTurnBasedModeState(){}
}


