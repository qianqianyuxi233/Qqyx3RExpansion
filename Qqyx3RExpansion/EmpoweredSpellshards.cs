using System;
using System.Linq;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion;

internal static class EmpoweredSpellshards {
    private const string WoljifShop = "a8c181f20ae888b4aa7227c2903207e4";
    private static readonly string[] ItemIds = {
        "9f712d93ffde4a71bdf260afda2aec01", "9f712d93ffde4a71bdf260afda2aec02", "9f712d93ffde4a71bdf260afda2aec03"
    };
    private static readonly string[] ToggleIds = {
        "9f712d93ffde4a71bdf260afda2aec11", "9f712d93ffde4a71bdf260afda2aec12", "9f712d93ffde4a71bdf260afda2aec13"
    };
    private static readonly string[] BuffIds = {
        "9f712d93ffde4a71bdf260afda2aec21", "9f712d93ffde4a71bdf260afda2aec22", "9f712d93ffde4a71bdf260afda2aec23"
    };
    private static readonly int[] Costs = {1500,3000,6000};
    internal static int RingOf(BlueprintItem item) => item == null ? 0 : Array.IndexOf(ItemIds,item.AssetGuid.ToString())+1;

    internal static void Configure() {
        var shop=SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(WoljifShop));
        for(int i=0;i<3;i++) {
            int rank=i+1;
            var name=PsionClass.L("EmpoweredSpellshard."+rank+".Name","Empowered Spellshard ("+rank+")","强效法力碎片（"+"一二三"[i]+"环）");
            var desc=PsionClass.L("EmpoweredSpellshard."+rank+".Description",
                "While wearing this shard, you may toggle its power as a free action. Your spells of exactly level "+rank+" that support Empower Spell receive its effect without spending a higher-level slot. Each shard has 3 charges, restored on rest. Already-empowered spells, spell-like and supernatural abilities, and psionic powers do not spend charges.",
                "佩戴此碎片时，可以自由动作开启或关闭其力量。开启后，施展可以强效的"+ "一二三"[i]+"环法术时，自动获得法术强效效果，不提高所消耗法术位的环阶。每枚碎片拥有3次独立充能，休息后恢复。已经强效的法术、类法术、超自然能力和灵能不会消耗充能。");
            var icon=IconLoader.Load("Items/empowered_spellshard_"+rank+".png") ?? BlueprintTool.Get<BlueprintFeature>("a1de1e4f92195b442adb946f0e2b9d4e").Icon;
            var buff=BuffConfigurator.New("QqyxEmpoweredSpellshardBuff"+rank,BuffIds[i]).SetDisplayName(name).SetDescription(desc).SetIcon(icon).Configure();
            ActivatableAbilityConfigurator.New("QqyxEmpoweredSpellshardToggle"+rank,ToggleIds[i])
                .SetDisplayName(name).SetDescription(desc).SetIcon(icon).SetBuff(buff.ToReference<BlueprintBuffReference>())
                .SetActivationType(AbilityActivationType.Immediately).SetActivateWithUnitCommand(UnitCommand.CommandType.Free)
                .SetGroup(ActivatableAbilityGroup.None).SetIsOnByDefault(false).SetDeactivateIfCombatEnded(false)
                .AddComponent(new ActivatableAbilityResourceLogic{ name="$QqyxEmpoweredSpellshard$Charges", SpendType=ActivatableAbilityResourceLogic.ResourceSpendType.None })
                .OnConfigure(bp=>bp.DeactivateImmediately=true).Configure();
            ItemEquipmentNeckConfigurator.New("QqyxEmpoweredSpellshardItem"+rank,ItemIds[i])
                .SetDisplayNameText(name).SetDescriptionText(desc).SetIcon(icon).SetCost(Costs[i]).SetWeight(0f)
                .SetActivatableAbility(BlueprintTool.GetRef<BlueprintActivatableAbilityReference>(ToggleIds[i]))
                .SetSpendCharges(true).SetCharges(3).SetRestoreChargesOnRest(true).Configure();
            shop.AddComponent(new LootItemsPackFixed {
                name="$Vendor$Woljif$QqyxEmpoweredSpellshard"+rank,
                m_Item=new LootItem{m_Type=LootItemType.Item,m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemIds[i])},m_Count=3
            });
        }
        shop.Configure();
    }

    // Match the effective level of the spell, not the (possibly metamagic-increased)
    // slot used. The game's AbilityParams already incorporates Heighten and removes
    // ordinary metamagic increases. Eligibility follows its native Empower flag.
    internal static bool Qualifies(int rank,int level,AbilityType type,Metamagic available,Metamagic active,bool power,bool itemCast,bool sticky) =>
        rank>=1 && rank<=3 && rank==level && type==AbilityType.Spell && !power && !itemCast && !sticky &&
        (available&Metamagic.Empower)!=0 && (active&Metamagic.Empower)==0;

    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    internal static class ActualCast {
        // Apply at the real cast, after the native RuleCastSpell has calculated its
        // per-cast parameters and other rules have added their own metamagic. Preview,
        // queueing, target selection and canceled commands don't enter this path.
        [HarmonyPrefix,HarmonyPriority(Priority.Last)]
        private static void Prefix(RuleCastSpell __instance,RulebookEventContext context,out ItemEntity __state) {
            __state=null;
            var spell=__instance.Spell;
            var parameters=__instance.Context?.Params;
            if(spell==null || parameters==null || __instance.IsCutscene || __instance.ForceFail) return;
            if(__instance.IsDuplicateSpellApplied) {
                // A duplicate of a spell already empowered by its original casting
                // keeps that effect but is never a second purchased activation.
                var parent=context?.EventStack.OfType<RuleCastSpell>().LastOrDefault(r=>!ReferenceEquals(r,__instance)&&ReferenceEquals(r.Spell,spell));
                if(parent?.Success==true && parent.Context.Params.HasMetamagic(Metamagic.Empower))
                    parameters.Metamagic|=Metamagic.Empower;
                return;
            }
            var unit=__instance.Initiator;
            var item=unit?.Body?.Neck?.MaybeItem;
            var toggle=item?.ActivatableAbility;
            int rank=RingOf(item?.Blueprint);
            if(rank==0 || item.Charges<=0 || toggle?.IsOn!=true ||
                !ReferenceEquals(toggle.SourceItem,item) ||
                !Qualifies(rank,parameters.SpellLevel,spell.Blueprint.Type,spell.Blueprint.AvailableMetamagic,parameters.Metamagic,
                    PsionicAbilityAdapter.Mark(spell)!=null,spell.SourceItem!=null,spell.StickyTouch!=null)) return;
            // Native per-item charge state is serialized, unaffected by equip/unequip
            // and replenished by normal rest. Reserve before execution so a nested
            // genuine cast cannot re-use the last charge.
            if(!item.SpendCharges(unit.Descriptor)) return;
            __state=item;
            parameters.Metamagic |= Metamagic.Empower;
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(RuleCastSpell __instance,ItemEntity __state,Exception __exception) {
            if(__state==null) return __exception;
            // A failure before execution doesn't receive the effect; refund just
            // this reservation. Successful actual casts consume exactly one charge.
            if(!__instance.Success) {
                __state.Charges=Math.Min(3,__state.Charges+1);
                __instance.Context.Params.Metamagic&=~Metamagic.Empower;
            } else if(__state.Charges<=0) {
                __state.ActivatableAbility?.TurnOffImmediately();
            }
            return __exception;
        }
    }
}

