using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Controllers;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.ElementsSystem;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Qqyx3RExpansion.Psionics;
using Newtonsoft.Json;
namespace Qqyx3RExpansion;

internal static class DivineSpellMaterials {
    [Flags] internal enum Effect {None=0,Strength=1,Fate=2,Protection=4,DoubleTime=8}
    private const string Base="ea090c752a314c3bbf3a54d1000000";
    private static string Id(int i)=>Base+i.ToString("x2");
    private static readonly string[] Names={"石化牛的角","命运游戏","鹏羽天之羽"};
    private static readonly string[] English={"Petrified Bull Horn","Game of Fate","Pegasus Feather"};
    private static readonly string[] Art={"petrified_bull_horn","fate_game","pegasus_feather"};
    private static readonly int[] Price={575,550,600};
    private static readonly string[] ItemIds={Id(1),Id(2),Id(3)};
    private static readonly string[] Desc={
        "自由动作启动。下一次提高力量的神术额外赋予目标+2无名力量，随原效果结束。成功施法才消耗一份。",
        "自由动作启动。下一次赋予攻击、伤害、豁免或其他检定加值的神术随机获得：45%施法者等级+1；45%持续时间翻倍；10%恢复本次消耗的一份法术。成功施法才消耗一份。",
        "自由动作启动。下一次赋予能量抗力或防御等级加值的神术，对符合的数值额外提高2点，不改变其加值类型。成功施法才消耗一份。"};
    private static readonly string[] DescEn={
        "Arm as a free action. Your next divine spell that grants Strength grants an additional +2 untyped Strength bonus for the original effect's duration. Consumed on successful cast.",
        "Arm as a free action. Your next divine spell that grants attack, damage, saving throw or check bonuses rolls once: 45% +1 caster level; 45% double duration; 10% restore one spell expended by this cast. Consumed on successful cast.",
        "Arm as a free action. Your next divine spell granting energy resistance or an Armor Class bonus increases the qualifying value by 2 without changing its type. Consumed on successful cast."};
    internal static void Configure(){
        var shop=SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>("a8c181f20ae888b4aa7227c2903207e4"));
        for(int i=0;i<3;i++){
            int n=i;
            var name=PsionClass.L("DivineMaterial."+i+".Name",English[i],Names[i]);
            var desc=PsionClass.L("DivineMaterial."+i+".Desc",DescEn[i],Desc[i]);
            var icon=IconLoader.Load("Items/"+Art[i]+".png")??BlueprintTool.Get<BlueprintFeature>("a1de1e4f92195b442adb946f0e2b9d4e").Icon;
            var buff=BuffConfigurator.New("QqyxMaterialArmed"+i,Id(16+i)).SetDisplayName(name).SetDescription(desc).SetIcon(icon).Configure();
            ActivatableAbilityConfigurator.New("QqyxMaterialToggle"+i,Id(8+i))
                .SetDisplayName(name).SetDescription(desc).SetIcon(icon).SetBuff(buff.ToReference<BlueprintBuffReference>())
                .SetActivationType(AbilityActivationType.Immediately).SetActivateWithUnitCommand(UnitCommand.CommandType.Free)
                .SetGroup(ActivatableAbilityGroup.None).SetIsOnByDefault(false).SetDeactivateIfCombatEnded(false)
                .AddComponent(new ActivatableAbilityResourceLogic{name="$Material$Charges",SpendType=ActivatableAbilityResourceLogic.ResourceSpendType.None})
                .OnConfigure(bp=>bp.DeactivateImmediately=true).Configure();
            ItemEquipmentUsableConfigurator.New("QqyxDivineMaterial"+i,Id(1+i)).SetType(UsableItemType.Other)
                .SetDisplayNameText(name).SetDescriptionText(desc).SetIcon(icon).SetCost(Price[i]).SetWeight(0f)
                .SetActivatableAbility(BlueprintTool.GetRef<BlueprintActivatableAbilityReference>(Id(8+i)))
                .SetSpendCharges(true).SetCharges(1).SetRestoreChargesOnRest(false).Configure();
            shop.AddComponent(new LootItemsPackFixed{name="$Vendor$Woljif$DivineMaterial"+i,m_Item=new LootItem{m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(Id(1+i))},m_Count=20});
        }
        shop.Configure();
    }
    // Follow effect-bearing action lists, child buffs, area effects and feature references.
    // Never traverse spell-list references or arbitrary loaded Unity objects.
    private static readonly BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static bool FateStat(StatType t)=> t==StatType.BaseAttackBonus||t==StatType.AdditionalAttackBonus||t==StatType.AdditionalDamage||
        t==StatType.AdditionalCMB||t==StatType.AdditionalCMD||t==StatType.SaveFortitude||t==StatType.SaveReflex||t==StatType.SaveWill||
        t==StatType.Initiative||t.ToString().StartsWith("Skill",StringComparison.Ordinal)||t.ToString().StartsWith("Check",StringComparison.Ordinal);
    private static Effect Stat(StatType t)=>t==StatType.Strength?Effect.Strength:t==StatType.AC?Effect.Protection:FateStat(t)?Effect.Fate:Effect.None;
    private static Effect Component(object o){
        if(o is AddStatBonus s)return s.Value>0?Stat(s.Stat):0;
        if(o is AddContextStatBonus cs)return cs.Value.IsValueSimple&&cs.Value.Value*cs.Multiplier<=0?0:Stat(cs.Stat);
        if(o is AddDamageResistanceEnergy)return Effect.Protection;
        if(o is Polymorph poly)return (poly.StrengthBonus>0?Effect.Strength:0)|(poly.NaturalArmor>0?Effect.Protection:0);
        // Native and third-party stat components with a declared Stat and positive constant
        // or context-derived bonus; no descriptions, spell names or spell IDs.
        var t=o.GetType();var stat=t.GetField("Stat",Fields);
        if(stat?.FieldType==typeof(StatType) && (t.Name.Contains("Bonus")||t.Name.Contains("Modifier"))){
            var val=t.GetField("Value",Fields);
            if(val?.FieldType==typeof(int)&&(int)val.GetValue(o)<=0)return 0;
            return Stat((StatType)stat.GetValue(o));
        }
        // Conditional attack/save/damage modifiers commonly provide no StatType field.
                string name=t.Name;
        if(o is Kingmaker.Designers.Mechanics.Buffs.ChangeUnitSize size&&size.SizeDelta>0)return Effect.Strength;
        if(o is BlueprintComponent&&(name.StartsWith("ACBonus",StringComparison.Ordinal)||name.StartsWith("ACContextBonus",StringComparison.Ordinal)||name.StartsWith("ArmorClassBonus",StringComparison.Ordinal)))return Effect.Protection;
        if(o is BlueprintComponent && (name.Contains("AttackBonus")||name.Contains("DamageBonus")||name.Contains("SavingThrowBonus")||
             name.Contains("SkillCheckBonus")||name.Contains("SkillBonus")) && !name.Contains("Penalty"))return Effect.Fate;
        return Effect.None;
    }
    internal static Effect Scan(BlueprintScriptableObject root){
        var visited=new HashSet<object>(RefEq.Instance);int budget=2048;
        Effect Walk(object o,int depth){
            if(o==null||depth>36||--budget<=0||!visited.Add(o))return 0;
            if(o is BlueprintScriptableObject bp)return (bp.ComponentsArray??Array.Empty<BlueprintComponent>()).Aggregate(Effect.None,(a,c)=>a|Walk(c,depth+1));
            if(o is BlueprintReferenceBase r){
                // Follow only effect references; reject spell lists, spells, units etc.
                var name=r.GetType().Name;
                if(name!="BlueprintBuffReference"&&name!="BlueprintFeatureReference"&&name!="BlueprintUnitFactReference"&&name!="BlueprintAbilityAreaEffectReference")return 0;
                try{return Walk(r.GetType().GetMethod("Get",Type.EmptyTypes)?.Invoke(r,null),depth+1);}catch{return 0;}
            }
            if(o is ActionList list)return Walk(list.Actions,depth+1);
            if(o is IEnumerable collection && !(o is string)){
                Effect f=0;foreach(var x in collection)f|=Walk(x,depth+1);return f;
            }
            if(!(o is BlueprintComponent)&&!(o is GameAction))return 0;
            Effect e=Component(o);
            var type=o.GetType();
            if(type.Name.Contains("Prerequisite")||type.Name.Contains("Restriction")||type.Name.StartsWith("AbilityTarget",StringComparison.Ordinal))return e;
            for(var t=type;t!=null&&t!=typeof(UnityEngine.ScriptableObject);t=t.BaseType){
                foreach(var f in t.GetFields(Fields|BindingFlags.DeclaredOnly)){
                    if(f.IsStatic||f.Name.Contains("Condition")||f.Name.Contains("Restriction")||f.Name.Contains("Check"))continue;
                    var ft=f.FieldType;
                    if(typeof(ActionList).IsAssignableFrom(ft)||typeof(GameAction).IsAssignableFrom(ft)||
                       typeof(BlueprintReferenceBase).IsAssignableFrom(ft)||ft.IsArray){
                        try{e|=Walk(f.GetValue(o),depth+1);}catch{}
                    }
                }
            }
            return e;
        }
        return Walk(root,0);
    }
    private sealed class RefEq:IEqualityComparer<object>{internal static readonly RefEq Instance=new();public new bool Equals(object a,object b)=>ReferenceEquals(a,b);public int GetHashCode(object a)=>RuntimeHelpers.GetHashCode(a);}
    private sealed class CastMark {internal Effect Bits;internal bool ExtraCL;internal readonly HashSet<string> HornTargets=new();}
    private static readonly ConditionalWeakTable<AbilityExecutionContext,CastMark> Marks=new();
    private static Effect Mark(MechanicsContext c)=>c?.SourceAbilityContext is AbilityExecutionContext a&&Marks.TryGetValue(a,out var m)?m.Bits:0;
    private static Effect Mark(Buff b){
        if(b==null)return 0;var f=Mark(b.Context);
        var part=b.Owner.Unit.Get<DivineMaterialBuffState>();
        if(part!=null&&part.Buffs.TryGetValue(b.UniqueId,out var saved))f|=(Effect)saved;
        return f;
    }
    private static void Remember(Buff b,Effect bits){
                if(b==null||bits==0)return;
        var records=b.Owner.Unit.Ensure<DivineMaterialBuffState>().Buffs;
        records.TryGetValue(b.UniqueId,out var old);records[b.UniqueId]=old|(int)bits;
    }
    private static bool Divine(AbilityData a){
        var b=a?.Spellbook?.Blueprint;
                if(b==null||b.IsArcane||b.IsAlchemist||PsionAzataPowers.IsPower(a))return false;
        return a.Caster.Progression.Classes.Any(c=>{
            if(c.Spellbook!=b)return false;
            var ar=c.Archetypes.LastOrDefault(x=>x.ChangeCasterType);
            return ar!=null?ar.IsDivineCaster&&!ar.IsArcaneCaster:c.CharacterClass.IsDivineCaster&&!c.CharacterClass.IsArcaneCaster;
        });
    }
    private static bool Armed(ItemEntityUsable item,RuleCastSpell rule)=>item!=null&&item.Count>0&&item.Charges>0&&item.IsSpendCharges&&
        item.Wielder==rule.Initiator&&item.Collection!=null&&item.ActivatableAbility is {IsOn:true,IsStarted:true} t&&ReferenceEquals(t.SourceItem,item);
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class Cast {
        [HarmonyPostfix,HarmonyPriority(Priority.Last)]
        static void Postfix(RuleCastSpell __instance){
            var a=__instance.Spell;
            if(!__instance.Success||__instance.Result==null||__instance.IsCutscene||__instance.IsDuplicateSpellApplied||
                __instance.Context.IsForced||__instance.Context.IsDuplicateSpellApplied||a.Blueprint.Type!=AbilityType.Spell||
                a.SourceItem!=null||a.StickyTouch!=null||!Divine(a)||Marks.TryGetValue(__instance.Context,out _))return;
            var armed=__instance.Initiator.Body.QuickSlots.Where(s=>s.HasItem&&ItemIds.Contains(s.Item.Blueprint.AssetGuid.ToString())&&Armed(s.Item,__instance)).Select(s=>s.Item).ToArray();
            if(armed.Length==0)return;
            var eligible=Scan(a.Blueprint);
            if(eligible==0)return;
            var mark=Marks.GetValue(__instance.Context,_=>new CastMark());
            Effect paid=0;
            foreach(var item in armed){
                int n=Array.IndexOf(ItemIds,item.Blueprint.AssetGuid.ToString());
                if(n<0)continue;
                var e=(Effect)(1<<n);
                if((eligible&e)==0||(paid&e)!=0||!Armed(item,__instance)||!item.SpendCharges(__instance.Initiator.Descriptor))continue;
                paid|=e;
                if(item.ActivatableAbility?.IsOn==true)item.ActivatableAbility.TurnOffImmediately();
                if(e!=Effect.Fate){mark.Bits|=e;continue;}
                int roll=UnityEngine.Random.Range(1,101);
                if(roll<=45){
                    mark.ExtraCL=true;
                    // The native execution-context constructor initializes every rank
                    // to the original CL. Spells without a ContextRankConfig (e.g.
                    // Bless) read these defaults directly. Update the CL-derived
                    // defaults before PrepareCast recalculates declared ranks.
                    var ctx=__instance.Context;
                    int originalCL=ctx.Params.CasterLevel;
                    ctx.Params.CasterLevel=originalCL+1;
                    for(int rank=0;rank<ctx.Ranks.Length;rank++)
                        if(ctx.Ranks[rank]==originalCL)ctx.Ranks[rank]=originalCL+1;
                }
                else if(roll<=90)mark.Bits|=Effect.DoubleTime;
                else if(activeCommand!=null&&activeCommand.Command.Executor==__instance.Initiator)activeCommand.Restore=true;
                else Main.Log?.Warning("[Divine material] Fate restoration has no native command to confirm slot expenditure.");
                Main.Log?.Log("[Divine material] Fate roll: "+roll);
            }
        }
    }
    // Original effect's positive actual stat modifiers are authoritative for the horn.
    [HarmonyPatch(typeof(BuffCollection),nameof(BuffCollection.AddBuff),new[]{typeof(BlueprintBuff),typeof(MechanicsContext),typeof(TimeSpan?)})]
    private static class BuffLanding {
                static void Prefix(BuffCollection __instance,MechanicsContext parentContext,ref TimeSpan? duration,out int __state){
            __state=__instance.Owner.Stats.Strength.ModifiedValue;
            if(!inheritDuration&&duration is TimeSpan t&&t>TimeSpan.Zero&&t.Ticks<=TimeSpan.MaxValue.Ticks/2&&(Mark(parentContext)&Effect.DoubleTime)!=0)duration=TimeSpan.FromTicks(t.Ticks*2);
        }
        static void Postfix(MechanicsContext parentContext,Buff __result,int __state){
            if(__result==null)return;
            var bits=Mark(parentContext);if(bits==0)return;
            // A Prolong/Ignore return of an older unrelated context must not be retagged.
            if(!ReferenceEquals(__result.Context.SourceAbilityContext,parentContext?.SourceAbilityContext))return;
            if((bits&Effect.Protection)!=0)Remember(__result,Effect.Protection);
            if((bits&Effect.Strength)==0)return;
            var strength=__result.Owner.Stats.Strength;
                        bool increased=strength.Modifiers.Any(m=>m.Source==__result&&m.ModValue>0);
            bool sizeIncrease=__result.Blueprint.GetComponent<Kingmaker.Designers.Mechanics.Buffs.ChangeUnitSize>()!=null&&strength.ModifiedValue>__state;
            if(!increased&&!sizeIncrease)return;
                        var saved=__result.Owner.Unit.Get<DivineMaterialBuffState>();
            if(saved!=null&&saved.Buffs.TryGetValue(__result.UniqueId,out var old)&&((Effect)old&Effect.Strength)!=0)return;
            var a=parentContext?.SourceAbilityContext;
            if(a==null||!Marks.TryGetValue(a,out var mark)||!mark.HornTargets.Add(__result.Owner.Unit.UniqueId))return;
            Remember(__result,Effect.Strength);
            __result.StoreModifier(strength.AddModifier(2,__result,ModifierDescriptor.UntypedStackable));
        }
    }
    [HarmonyPatch(typeof(ModifiableValue),nameof(ModifiableValue.AddModifier),new[]{typeof(int),typeof(EntityFactComponent),typeof(ModifierDescriptor)})]
    private static class ArmorComponent {
        static void Prefix(ModifiableValue __instance,EntityFactComponent source,ref int value){
            if(__instance.Type==StatType.AC&&value>0&&source?.Fact is Buff buff&&(Mark(buff)&Effect.Protection)!=0)value+=2;
        }
    }
    [HarmonyPatch(typeof(ModifiableValue),nameof(ModifiableValue.AddModifier),new[]{typeof(int),typeof(EntityFact),typeof(ModifierDescriptor)})]
    private static class ArmorFact {
        static void Prefix(ModifiableValue __instance,EntityFact sourceFact,ref int value){
            if(__instance.Type==StatType.AC&&value>0&&sourceFact is Buff buff&&(Mark(buff)&Effect.Protection)!=0)value+=2;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateAC),nameof(RuleCalculateAC.AddModifier),new[]{typeof(int),typeof(EntityFact),typeof(ModifierDescriptor)})]
    private static class ConditionalAC {
        static void Prefix(EntityFact source,ref int bonus){
            if(bonus>0&&source is Buff buff&&(Mark(buff)&Effect.Protection)!=0)bonus+=2;
        }
    }
    // Native PrepareCast recalculates ranks and sometimes regenerates calculation
    // parameters. Remove and reapply only our own +1 around root recalculation.
    [HarmonyPatch(typeof(MechanicsContext),nameof(MechanicsContext.RecalculateAbilityParams))]
    private static class CasterLevel {
        static void Prefix(MechanicsContext __instance,out bool __state){
            __state=__instance is AbilityExecutionContext c&&Marks.TryGetValue(c,out var m)&&m.ExtraCL;
            if(__state)__instance.Params.CasterLevel--;
        }
        static Exception Finalizer(MechanicsContext __instance,bool __state,Exception __exception){
            if(__state)__instance.Params.CasterLevel++;
            return __exception;
        }
    }
    [HarmonyPatch(typeof(AddDamageResistanceEnergy),"CalculateValue")]
    private static class Energy {
        static void Postfix(AddDamageResistanceBase.ComponentRuntime runtime,ref int __result){
            if(__result>0&&runtime.Fact is Buff buff&&(Mark(buff)&Effect.Protection)!=0)__result+=2;
        }
    }
    [HarmonyPatch(typeof(Buff),"OnRemove")] private static class Cleanup {
        static void Postfix(Buff __instance)=>__instance.Owner.Unit.Get<DivineMaterialBuffState>()?.Buffs.Remove(__instance.UniqueId);
    }
    [ThreadStatic] private static bool inheritDuration;
    [HarmonyPatch(typeof(ContextActionApplyBuff),nameof(ContextActionApplyBuff.RunAction))]
    private static class Duration {
        static void Prefix(ContextActionApplyBuff __instance,out bool __state){__state=inheritDuration;inheritDuration=__instance.SameDuration;}
        static Exception Finalizer(bool __state,Exception __exception){inheritDuration=__state;return __exception;}
    }
    [HarmonyPatch(typeof(AreaEffectsController),nameof(AreaEffectsController.Spawn),new[]{typeof(MechanicsContext),typeof(BlueprintAbilityAreaEffect),typeof(Kingmaker.Utility.TargetWrapper),typeof(TimeSpan?)})]
    private static class Area {
        static void Prefix(MechanicsContext parentContext,ref TimeSpan? duration){
            if(duration is TimeSpan t&&t>TimeSpan.Zero&&t.Ticks<=TimeSpan.MaxValue.Ticks/2&&(Mark(parentContext)&Effect.DoubleTime)!=0)duration=TimeSpan.FromTicks(t.Ticks*2);
        }
    }
    // Restore only a slot that THIS command changed from available to expended.
    private sealed class SpendFrame {
        internal SpendFrame Previous;internal UnitUseAbility Command;internal bool Restore;
        internal Spellbook Book;internal int Ring,Spontaneous;internal SpellSlot[] Available;
    }
    [ThreadStatic] private static SpendFrame activeCommand;
    [HarmonyPatch(typeof(UnitUseAbility),"OnAction")]
    private static class NativeSpend {
        static void Prefix(UnitUseAbility __instance,out SpendFrame __state){
            var ability=__instance.Ability;while(ability?.ConvertedFrom!=null)ability=ability.ConvertedFrom;
            var book=ability?.Spellbook;var f=new SpendFrame{Previous=activeCommand,Command=__instance,Book=book,Ring=ability?.SpellLevel??0};
            if(book!=null&&f.Ring>0&&f.Ring<=10&&__instance.Executor.Body.QuickSlots.Any(s=>s.HasItem&&s.Item.Blueprint.AssetGuid.ToString()==ItemIds[1]&&s.Item.ActivatableAbility?.IsOn==true)){
                if(book.Blueprint.Spontaneous)f.Spontaneous=book.GetSpontaneousSlots(f.Ring);
                else f.Available=book.GetMemorizedSpellSlots(f.Ring).Where(x=>x.Available&&x.SpellShell!=null).ToArray();
            }
            activeCommand=__state=f;
        }
        static Exception Finalizer(SpendFrame __state,Exception __exception){
            if(__state==null)return __exception;
            activeCommand=__state.Previous;
            if(__exception!=null||!__state.Restore||Illumian.SlotWords.IsExchange(__state.Command)||__state.Book==null||__state.Ring<=0||__state.Ring>10)return __exception;
            if(__state.Book.Blueprint.Spontaneous){
                if(__state.Book.GetSpontaneousSlots(__state.Ring)<__state.Spontaneous)__state.Book.RestoreSpontaneousSlots(__state.Ring,1);
            }else{
                var slot=__state.Available?.FirstOrDefault(x=>!x.Available);
                if(slot!=null)slot.Available=true;
            }
            return __exception;
        }
    }
}
[TypeId("ea090c752a314c3bbf3a54d100000020")]
public sealed class DivineMaterialBuffState:UnitPart {
    [JsonProperty] internal Dictionary<string,int> Buffs=new();
}
