using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.Configurators.Items.Weapons;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Controllers.Rest;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;
using Qqyx3RExpansion.Counterspells;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Qqyx3RExpansion;

/// <summary>Native spell-slot conversion entries, not item-granted castable spells.</summary>
internal static class RunestaffOfPower {
    private const string Prefix = "aee3af7417854e9c8825d181bd";
    internal const string ItemGuid = Prefix + "000001";
    private const string EnchantGuid = Prefix + "000002";
    private const string StrikeGuid = Prefix + "000003";
    private const string BuffGuid = Prefix + "000004";
    private static readonly Dictionary<BlueprintAbility, Entry> Entries = new();
    private static BlueprintBuff StrikeBuff;
    private static bool Ready;
    internal sealed class Entry {
        internal int Level, Key;
        internal BlueprintAbility Ability;
        internal bool Strike => Key == 0;
    }
    private static readonly (string Source, int Ring, int Key)[] Spells = {
        ("4ac47ddb9fa1eaf43a1b6809980cfbd2",1,1),
        ("450af0402422b0b4980d9c2175869612",1,2),
        ("e1f28a1864b14e87a8f855e2b2aa03f5",2,3),
        ("2d81362af43aeac4387a3d4fced489c3",3,4),
        ("d2cff9243a7ee804cb6d5be47af30c73",3,5),
        ("e7c530f8137630f4d9d7ee1aa7b1edc0",5,6),
        ("41e8a952da7a5c247b3ec1c2dbb73018",5,7),
        ("975070e0beb8426cb7e0eb4c3416caf6",5,8),
        (CounterspellContent.GreaterDispelMagicTargetGuid,6,9),
        (CounterspellContent.GreaterDispelMagicAreaGuid,6,9),
    };

    internal static void Configure() {
        if (Ready) return;
        var donor = BlueprintTool.Get<BlueprintItemWeapon>("a2aad194f9a067f408752bce24965dd6");
        var icon = IconLoader.Load("Items/runestaff_of_power.png") ?? donor.Icon;
        var title = PsionClass.L("Runestaff.Name", "Runestaff of Power", "力量之符文法杖");
        var desc = PsionClass.L("Runestaff.Description", 
            "+2 quarterstaff. While held, grants a +2 luck bonus to AC and all saving throws. Convert an available prepared spell or spontaneous spell slot of the indicated or higher level into each of the following spells once per rest: magic missile, ray of enfeeblement (1st); wraithstrike (2nd); fireball, lightning bolt (3rd); cone of cold, hold monster, draconic might (5th); greater dispel magic (3.5, target or area; 6th). As a swift action, convert a 1st-level slot into Power Strike: until your next turn, attacks made with this staff double only its base weapon damage before reduction, including normal weapon bonuses, not precision damage and separate damage riders. Caster level of item: 12.",
            "+2 木棍。持有时 AC 与全部豁免获得 +2 幸运加值。可将已准备的法术或自发法术位转化为指定环阶或更低的法杖法术；每种每次休息限一次：魔法飞弹、衰弱射线（1环）；鬼击术（2环）；火球术、闪电束（3环）；寒冰锥、怪物定身术、龙之力量（5环）；高等解除魔法（3R，目标或区域，共享次数，6环）。以迅捷动作消耗一个1环法术位，至自身下轮开始前，使用该柄法杖的近战攻击，武器本体伤害在减伤前翻倍（包含基础骰和力调等本体加值；不包含精准伤害及独立附伤）。物品施法者等级：12。");
        StrikeBuff = BuffConfigurator.New("QqyxRunestaffPowerStrikeBuff", BuffGuid)
            .SetDisplayName(PsionClass.L("Runestaff.Strike.Name","Power Strike","力量打击"))
            .SetDescription(desc).SetIcon(icon).Configure();
        var strike = AbilityConfigurator.New("QqyxRunestaffPowerStrike", StrikeGuid)
            .SetDisplayName(PsionClass.L("Runestaff.Strike.CastName","Runestaff: Power Strike","符文法杖：力量打击"))
            .SetDescription(desc).SetIcon(icon).SetType(AbilityType.Spell)
            .SetRange(AbilityRange.Personal).SetCanTargetSelf(true).SetActionType(UnitCommand.CommandType.Swift)
            .AddComponent(new RunestaffRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = new ActionList { Actions = new GameAction[] { new RunestaffArmStrike() } } })
            .OnConfigure(bp => bp.m_AutoUseIsForbidden = true).Configure();
        Entries[strike] = new Entry { Level = 1, Key = 0, Ability = strike };
        for (int i=0; i<Spells.Length; i++) {
            var row = Spells[i];
            var original = BlueprintTool.Get<BlueprintAbility>(row.Source);
            if (original == null) throw new InvalidOperationException("Missing runestaff spell " + row.Source);
            var ability = AbilityConfigurator.New("QqyxRunestaffSpell" + i, Prefix + (100+i).ToString("D6"))
                .CopyFrom(original.ToReference<BlueprintAbilityReference>(), c => c is not SpellListComponent && c is not AbilityVariants)
                .AddComponent(new RunestaffRestriction())
                .OnConfigure(bp => {
                    bp.m_Parent = null;
                    bp.m_AutoUseIsForbidden = true;
                    bp.AvailableMetamagic = (Metamagic)0;
                }).Configure();
            Entries[ability] = new Entry { Level = row.Ring, Key = row.Key, Ability = ability };
        }
        var enchant = WeaponEnchantmentConfigurator.New("QqyxRunestaffPowerEnchantment", EnchantGuid)
            .AddComponent(new AddStatBonusEquipment { Stat=StatType.AC, Descriptor=ModifierDescriptor.Luck, Value=2 })
            .AddComponent(new AddStatBonusEquipment { Stat=StatType.SaveFortitude, Descriptor=ModifierDescriptor.Luck, Value=2 })
            .AddComponent(new AddStatBonusEquipment { Stat=StatType.SaveReflex, Descriptor=ModifierDescriptor.Luck, Value=2 })
            .AddComponent(new AddStatBonusEquipment { Stat=StatType.SaveWill, Descriptor=ModifierDescriptor.Luck, Value=2 }).Configure();
        ItemWeaponConfigurator.New("QqyxRunestaffOfPower", ItemGuid)
            .CopyFrom(donor.ToReference<BlueprintItemWeaponReference>(), c => true)
            .SetDisplayNameText(title).SetDescriptionText(desc).SetIcon(icon).SetCost(59300)
            .OnConfigure(bp => {
                bp.CasterLevel = 12;
                bp.m_Enchantments = donor.m_Enchantments.Concat(new [] { enchant.ToReference<BlueprintWeaponEnchantmentReference>() }).ToArray();
            }).Configure();
        SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>("a8c181f20ae888b4aa7227c2903207e4"))
            .AddComponent(new LootItemsPackFixed { name="$Vendor$Woljif$RunestaffOfPower", m_Item=new LootItem { m_Type=LootItemType.Item, m_Item=BlueprintTool.GetRef<BlueprintItemReference>(ItemGuid) }, m_Count=1 }).Configure();
        Ready = true;
    }

    internal static ItemEntityWeapon Held(UnitEntityData unit) {
        if (unit == null || unit.Descriptor.State.HasCondition(UnitCondition.MagicItemsForbidden)) return null;
        var a = unit.Body.PrimaryHand.MaybeWeapon;
        var b = unit.Body.SecondaryHand.MaybeWeapon;
        return IsStaff(a) ? a : IsStaff(b) ? b : null;
    }
    private static bool IsStaff(ItemEntityWeapon item) => item?.Blueprint.AssetGuid.ToString() == ItemGuid;
    private static bool SpellSource(AbilityData source) =>
        source?.Spellbook is { } book && !book.Blueprint.IsAlchemist && source.Blueprint.Type == AbilityType.Spell
        && source.ConvertedFrom == null && source.SpellLevel > 0
        && PsionicAbilityAdapter.Mark(source) == null;
    private static bool Matches(Entry e, AbilityData source) => SpellSource(source) && (e.Strike ? source.SpellLevel == 1 : source.SpellLevel >= e.Level);
    internal static bool Allowed(AbilityData a) {
        return a != null && Ready && Entries.TryGetValue(a.Blueprint,out var entry)
            && Matches(entry,a.ConvertedFrom) && Held(a.Caster.Unit) != null
            && a.ConvertedFrom.Spellbook.CanSpend(a.ConvertedFrom) && a.ConvertedFrom.IsAvailable && (entry.Strike || a.Caster.Unit.Get<RunestaffUsePart>()?.Used(entry.Key) != true);
    }
    internal static void Arm(UnitEntityData unit) {
        var staff = Held(unit);
        if (staff == null) return;
        unit.Parts.Ensure<RunestaffUsePart>().ArmedWeapon = staff.UniqueId;
        unit.Buffs.GetBuff(StrikeBuff)?.Remove();
        unit.Buffs.AddBuff(StrikeBuff,unit,NineSwords.WhiteRaven.IsTb ? (TimeSpan?)null : TimeSpan.FromSeconds(6));
    }
    internal static void Disarm(UnitEntityData unit) { if (unit != null && StrikeBuff != null) unit.Buffs.GetBuff(StrikeBuff)?.Remove(); }
    [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.GetSpontaneousConversionSpells), new[] { typeof(AbilityData) })]
    private static class ConvertNative {
        static IEnumerable<BlueprintAbility> Append(IEnumerable<BlueprintAbility> original, AbilityData source) {
            if (original != null) foreach(var bp in original) yield return bp;
            if(!Ready || !SpellSource(source) || Held(source.Caster.Unit)==null) yield break;
            foreach(var e in Entries.Values) if(Matches(e,source)) yield return e.Ability;
        }
        static void Postfix(AbilityData spell, ref IEnumerable<BlueprintAbility> __result) => __result = Append(__result, spell);
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetConversions))]
    private static class NormalizeConversions {
        static IEnumerable<AbilityData> Normalize(IEnumerable<AbilityData> items) {
            if(items == null) yield break;
            foreach(var item in items) {
                if (Entries.TryGetValue(item.Blueprint,out var e)) {
                    if (!Matches(e,item.ConvertedFrom)) continue; // do not expose nested Fervor/SpellFool conversions
                    item.MetamagicData = null;
                    item.MagicHackData = null;
                    item.OverrideSpellLevel = e.Level;
                }
                yield return item;
            }
        }
        static void Postfix(ref IEnumerable<AbilityData> __result) => __result=Normalize(__result);
    }
    // Late check prevents queued casts from executing after weapon removal or daily depletion.
    [HarmonyPatch(typeof(RuleCastSpell),nameof(RuleCastSpell.OnTrigger))]
    private static class LastCheck {
        static bool Prefix(RuleCastSpell __instance) {
            if (!Entries.ContainsKey(__instance.Spell.Blueprint) || Allowed(__instance.Spell)) return true;
            __instance.ForceFail = true;
            return false;
        }
    }
    // Consume the selected source via native Spellbook.Spend, not a free resource or the
    // target spell blueprint. Native effects that preserve a casting slot do not waive
    // the staff's exchange cost. The two Greater Dispel variants both charge key 9.
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.SpendFromSpellbook))]
    private static class SpendExchange {
        static bool Prefix(AbilityData __instance) {
            if (!Entries.TryGetValue(__instance.Blueprint,out var e)) return true;
            if (!Allowed(__instance)) return false;
            var source=__instance.ConvertedFrom;
            if(source.Spellbook.Spend(source,false) && !e.Strike)
                __instance.Caster.Unit.Parts.Ensure<RunestaffUsePart>().Consume(e.Key);
            return false;
        }
    }
    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.GetAvailableForCastCount))]
    private static class DailyCount {
        static void Postfix(AbilityData __instance,ref int __result) {
            if (!Entries.TryGetValue(__instance.Blueprint,out var e)) return;
            var source=__instance.ConvertedFrom;
            if (!Matches(e,source) || Held(__instance.Caster.Unit)==null || !source.Spellbook.CanSpend(source)
                || (!e.Strike && __instance.Caster.Unit.Get<RunestaffUsePart>()?.Used(e.Key)==true)) {
                __result=0;
                return;
            }
            if(!e.Strike && __result!=0) __result=1;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateDamage),"CalculateDamageValue")]
    private static class WeaponDouble {
        static void Prefix(RuleCalculateDamage __instance, BaseDamage damage, ref int? __state) {
            if (!Ready || damage == null || damage.Precision || !ReferenceEquals(damage,__instance.DamageBundle.WeaponDamage)
                || __instance.DamageBundle.Weapon is not {} staff || !IsStaff(staff) || !staff.Blueprint.IsMelee) return;
            var attack = __instance.ParentRule.AttackRoll?.RuleAttackWithWeapon ?? __instance.ParentRule.Reason?.Rule as RuleAttackWithWeapon;
            if (attack?.Weapon != staff || attack.AttackRoll?.IsHit != true || Held(attack.Initiator)!=staff) return;
            var user=attack.Initiator;
            var part = user.Get<RunestaffUsePart>();
            if(part?.ArmedWeapon != staff.UniqueId || user.Buffs.GetBuff(StrikeBuff) is not { Active:true, IsSuppressed:false }) return;
            __state=damage.BonusPercent;
            damage.BonusPercent=100+2*damage.BonusPercent;
        }
        static Exception Finalizer(BaseDamage damage,int? __state,Exception __exception) {
            if (__state.HasValue) damage.BonusPercent=__state.Value;
            return __exception;
        }
    }
}

public sealed class RunestaffRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) => RunestaffOfPower.Allowed(ability);
    public string GetAbilityRestrictionUIText() => PsionClass.Text("Hold the runestaff and expend an available spell slot; each granted spell can be cast only once per rest.","需要持有符文法杖并消耗可用法术位；每种法杖法术每次休息限一次。");
}
public sealed class RunestaffArmStrike : ContextAction {
    public override string GetCaption() => "Arm runestaff for power strike";
    public override void RunAction() => RunestaffOfPower.Arm(Context.MaybeCaster);
}
public sealed class RunestaffUsePart : UnitPart,IUnitRestHandler,IUnitPartSurviveRespec,ITurnBasedModeHandler,IUnitCombatHandler,ITurnBasedModeEnabledHandler {
    [JsonProperty] private HashSet<int> used=new();
    [JsonProperty] internal string ArmedWeapon;
    internal bool Used(int key) => used.Contains(key);
    internal void Consume(int key) => used.Add(key);
    public void HandleUnitRest(UnitEntityData unit) { if(unit==Owner) {used.Clear();ClearStrike();} }
    private void ClearStrike() { ArmedWeapon=null;RunestaffOfPower.Disarm(Owner); }
    public void HandleTurnStarted(UnitEntityData unit) { if(unit==Owner && ArmedWeapon!=null) ClearStrike(); }
    public void HandleUnitLeaveCombat(UnitEntityData unit) { if(unit==Owner && ArmedWeapon!=null) ClearStrike(); }
    public void HandleUnitJoinCombat(UnitEntityData unit) {}
    public void HandleSurpriseRoundStarted() {}
    public void HandleRoundStarted(int round) {}
    public void HandleUnitControlChanged(UnitEntityData unit) {}
    public void HandleUnitNotSurprised(UnitEntityData unit,RuleSkillCheck perceptionCheck) {}
    public void HandleTurnBasedModeStateChanged(bool enabled) { if(!enabled && ArmedWeapon!=null) ClearStrike(); }
    public void UpdateMandatoryTurnBasedModeState() {}
    public bool ShouldSurviveRespec => used.Count>0;
    public void CopyAfterRespec(UnitEntityData toUnit) {
        if(toUnit==null) return;
        var target=toUnit.Parts.Ensure<RunestaffUsePart>();
        target.used.UnionWith(used);
    }
}
