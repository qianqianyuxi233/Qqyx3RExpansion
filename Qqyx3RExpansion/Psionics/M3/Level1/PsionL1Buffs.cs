using System.Reflection;
using System.Reflection.Emit;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UI.Common;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL1Buffs {
    internal const string Defense = "defensive-precognition";
    internal const string DefenseBp = "31d4a867d30e4ec7b57b17064bb4c993";
    internal const string DefenseStandard = "4238f0eabdfc4edc8d8ad55b99ee94f3";
    internal const string DefenseSwift = "4524986c1850416eb9b55c3bc931d5f5";
    internal const string DefenseBuff = "189fecdd1a024c89a10bb2e92387254c";
    internal const string DismissDefense = "dd85c86be6cc4a64b482f39e070b3ef0";
    internal const string Thicken = "thicken-skin";
    internal const string ThickenBp = "689d4ed402744b1194ad50c69918bc98";
    internal const string ThickenStandard = "09f7290332104f4390d328a622216b98";
    internal const string ThickenSwift = "b3bf5dd202d24720b630c845cbbf47aa";
    internal const string ThickenBuff = "e5c904dbb0584f07875fe284f26e4b28";

    internal static bool Ready { get; private set; }

    internal static void Configure() {
        if (Ready) return;
        Register(Defense);
        Register(Thicken);

        var defense = PsionPowers.RequireIcon("icon_defensive_precognition.png");
        var thicken = PsionPowers.RequireIcon("icon_thicken_skin.png");
        MakeBuff(Defense, DefenseBuff, "Defensive Precognition", "防御预知", defense,
            new AddContextStatBonus { Stat = StatType.AC, Descriptor = ModifierDescriptor.Insight, Value = Rank() },
            new QqyxPrecognitionSavingThrow());
        MakeBuff(Thicken, ThickenBuff, "Thicken Skin", "皮肤增厚", thicken,
            new AddContextStatBonus { Stat = StatType.AC, Descriptor = ModifierDescriptor.NaturalArmorEnhancement, Value = Rank() });

        MakePair(Defense, DefenseBp, DefenseStandard, DefenseSwift, "Defensive Precognition", "防御预知",
            "Gain +1 insight to AC and all saves for 1 minute per ML. These bonuses do not apply when denied Dexterity to AC. Dismissible.",
            "持续每显能等级 1 分钟，AC 和全部豁免获得 +1 洞察加值。失去 AC 的敏捷加值时，这些洞察加值失效。可主动解消。", defense);
        MakePair(Thicken, ThickenBp, ThickenStandard, ThickenSwift, "Thicken Skin", "皮肤增厚",
            "Gain +1 natural armor enhancement to AC for 10 minutes per ML. Does not stack with Barkskin or other natural armor enhancement bonuses.",
            "持续每显能等级 10 分钟，AC 获得 +1 天生护甲增强加值。与树肤术及同类增强不叠加。", thicken);

        Ability("dismiss-defensive-precognition", DismissDefense, "Dismiss Defensive Precognition", "解消防御预知",
            "End your Defensive Precognition. This standard action costs 0 PP.",
            "以标准动作结束自己的防御预知，不消耗灵能点。", defense)
            .SetType(AbilityType.Special)
            .SetActionType(UnitCommand.CommandType.Standard)
            .AddComponent(new QqyxPrecognitionDismissRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions = List(new ContextActionRemoveBuff {
                m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(DefenseBuff), OnlyFromCaster = true,
            }) }).Configure();

        Ready = true;
    }

    private static void Register(string powerId) =>
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(powerId, 1, false, true,
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, powerId);
                return extra >= 0 && extra % 3 == 0;
            }));

    private static ContextValue Rank() => new() { ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus };
    private static ActionList List(GameAction action) => new() { Actions = new[] { action } };

    private static AbilityConfigurator Ability(string key, string guid, string en, string zh, string enDesc, string zhDesc, Sprite icon) =>
        AbilityConfigurator.New("QqyxPsionL1." + key, guid)
            .SetDisplayName(PsionClass.L("L1." + key + ".Name", en, zh))
            .SetDescription(PsionLearning.Description(key, enDesc, zhDesc))
            .SetIcon(icon)
            .SetType(AbilityType.SpellLike)
            .SetRange(AbilityRange.Personal)
            .SetCanTargetSelf(true)
            .OnConfigure(bp => { bp.SpellResistance = false; bp.m_AutoUseIsForbidden = true; });

    private static void MakePair(string id, string parent, string standard, string swift,
        string en, string zh, string enDesc, string zhDesc, Sprite icon) {
        const string augmentEn = " Each additional 3 PP increases the bonus by 1.";
        const string augmentZh = "每额外投入 3 PP，加值提高 1。";
        Ability(id, parent, en, zh, enDesc + augmentEn + " Independently, choose Swift for 6 PP more.",
            zhDesc + augmentZh + "另可独立投入 6 PP，改为迅捷动作。", icon)
            .AddComponent(new AbilityVariants { m_Variants = new[] {
                BlueprintTool.GetRef<BlueprintAbilityReference>(standard),
                BlueprintTool.GetRef<BlueprintAbilityReference>(swift),
            } }).Configure();

        Variant(id, parent, standard, false, en, zh, enDesc + augmentEn, zhDesc + augmentZh, icon);
        Variant(id, parent, swift, true, en, zh, enDesc + augmentEn, zhDesc + augmentZh, icon);
    }

    private static void Variant(string id, string parent, string guid, bool swift, string en, string zh,
        string enDesc, string zhDesc, Sprite icon) {
        string key = id + (swift ? ".swift" : ".standard");
        Ability(key, guid, en + (swift ? " — Swift" : " — Standard"), zh + (swift ? "·迅捷" : "·标准"),
            (swift ? "Swift action (adds 6 PP before magnitude augmentation). " : "Standard action. ") + enDesc,
            (swift ? "迅捷动作（在加值增幅外另计 6 PP）。" : "标准动作。") + zhDesc, icon)
            .SetActionType(swift ? UnitCommand.CommandType.Swift : UnitCommand.CommandType.Standard)
            .OnConfigure(bp => bp.m_Parent = BlueprintTool.GetRef<BlueprintAbilityReference>(parent))
            .AddComponent(new PsionicAbilityComponent {
                SourceId = PsionClass.Source, PowerId = id, Dynamic = true, FixedExtraPoints = swift ? 6 : 0,
            })
            .AddComponent(new AbilityEffectRunAction { Actions = List(new QqyxApplyL1DefensiveBuff()) })
            .Configure();
    }

    private static void MakeBuff(string key, string guid, string en, string zh, Sprite icon,
        params BlueprintComponent[] components) {
        var builder = BuffConfigurator.New("QqyxPsionL1Buff." + key, guid)
            .SetDisplayName(PsionClass.L("L1." + key + ".Name", en, zh))
            .SetIcon(icon).OnConfigure(bp => bp.Stacking = StackingType.Replace);
        foreach (var component in components) builder.AddComponent(component);
        builder.Configure();
    }
}

public sealed class QqyxApplyL1DefensiveBuff : ContextAction {
    public override string GetCaption() => "Apply manifested defense";
    public override void RunAction() {
        var context = Context?.SourceAbilityContext;
        if (context == null || !PsionicHarmonyPatches.TryGetPlan(context, out var plan)) return;
        string buff;
        int seconds;
        if (plan.Power.Id == PsionL1Buffs.Defense) {
            buff = PsionL1Buffs.DefenseBuff;
            seconds = 60;
        } else if (plan.Power.Id == PsionL1Buffs.Thicken) {
            buff = PsionL1Buffs.ThickenBuff;
            seconds = 600;
        } else return;

        int timing = PsionicAbilityAdapter.Mark(context.Ability)?.FixedExtraPoints ?? 0;
        int magnitude = plan.Cost - plan.Power.BaseCost - timing;
        if (magnitude < 0 || magnitude % 3 != 0) return;
        Context[AbilitySharedValue.StatBonus] = 1 + magnitude / 3;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff = BlueprintTool.GetRef<BlueprintBuffReference>(buff),
            UseDurationSeconds = true,
            DurationSeconds = seconds * plan.Source.ManifesterLevel,
        }, plan.Power).RunAction();
    }
}

public sealed class QqyxPrecognitionDismissRestriction : BlueprintComponent, IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(Kingmaker.UnitLogic.Abilities.AbilityData ability) =>
        ability?.Caster?.Unit.Buffs.GetBuff(BlueprintTool.Get<BlueprintBuff>(PsionL1Buffs.DefenseBuff)) != null;
    public string GetAbilityRestrictionUIText() => PsionClass.Text("No active Defensive Precognition.", "当前没有防御预知。");
}

/// <summary>Saves are rolled by the defender. Use the native attacker-relative flat-footed check if there is a hostile source.</summary>
public sealed class QqyxPrecognitionSavingThrow : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleSavingThrow>, IRulebookHandler<RuleSavingThrow>, ISubscriber, IInitiatorRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleSavingThrow evt) {
        var state = Owner.State;
        if (state.IsHelpless || state.HasCondition(UnitCondition.LoseDexterityToAC)
            || state.HasCondition(UnitCondition.Paralyzed) || state.HasCondition(UnitCondition.Stunned)
            || (Owner.IsInCombat && !Owner.CombatState.CanActInCombat)) return;

        var attacker = evt.Reason.Caster ?? evt.Reason.Context?.MaybeCaster;
        if (attacker != null && attacker != Owner && Owner.IsEnemy(attacker)
            && Rulebook.Trigger(new RuleCheckTargetFlatFooted(attacker, Owner)).IsFlatFooted) return;

        int bonus = Fact.MaybeContext?[AbilitySharedValue.StatBonus] ?? 0;
        if (bonus > 0) evt.AddModifier(bonus, Fact, ModifierDescriptor.Insight);
    }
    public void OnEventDidTrigger(RuleSavingThrow evt) { }
}

/// <summary>Native flat-footed AC has a separate filtered calculation; exclude this source alone,
/// leaving the engine's insight stacking/replacement and every other source intact.</summary>
[HarmonyPatch]
internal static class QqyxPrecognitionFlatFootedArmor {
    private static readonly FieldInfo Flat = AccessTools.Field(typeof(ModifiableValueArmorClass), "FilterAllowedForFlatFooted");
    private static readonly FieldInfo FlatTouch = AccessTools.Field(typeof(ModifiableValueArmorClass), "FilterAllowedForFlatFootedTouch");
    private static readonly MethodInfo FlatGetter = AccessTools.Method(typeof(QqyxPrecognitionFlatFootedArmor), nameof(GetFlat));
    private static readonly MethodInfo FlatTouchGetter = AccessTools.Method(typeof(QqyxPrecognitionFlatFootedArmor), nameof(GetFlatTouch));
    private static readonly BlueprintGuid DefenseGuid = BlueprintGuid.Parse(PsionL1Buffs.DefenseBuff);
    private static readonly Lazy<Func<ModifiableValue.Modifier, bool>> WrappedFlat = new(() => Wrap(Flat));
    private static readonly Lazy<Func<ModifiableValue.Modifier, bool>> WrappedFlatTouch = new(() => Wrap(FlatTouch));

    private static IEnumerable<MethodBase> TargetMethods() {
        if (Flat == null || FlatTouch == null || Flat.FieldType != typeof(Func<ModifiableValue.Modifier, bool>)
            || FlatTouch.FieldType != Flat.FieldType || FlatGetter == null || FlatTouchGetter == null) {
            Main.Log?.Error("[Psionics] Defensive Precognition: native flat-footed AC filters unavailable.");
            yield break;
        }
        var armor = AccessTools.Method(typeof(ModifiableValueArmorClass), "OnUpdate");
        var breakdown = AccessTools.Method(typeof(StatModifiersBreakdown), "GetDisplayArmorModifiers");
        var iterator = breakdown == null ? null : AccessTools.EnumeratorMoveNext(breakdown);
        if (armor != null) yield return armor;
        if (iterator != null) yield return iterator;
    }

    private static Func<ModifiableValue.Modifier, bool> GetFlat() => WrappedFlat.Value;
    private static Func<ModifiableValue.Modifier, bool> GetFlatTouch() => WrappedFlatTouch.Value;

    private static Func<ModifiableValue.Modifier, bool> Wrap(FieldInfo field) {
        var native = (Func<ModifiableValue.Modifier, bool>)field.GetValue(null);
        return modifier => (modifier.ModDescriptor != ModifierDescriptor.Insight
            || modifier.Source?.Blueprint?.AssetGuid != DefenseGuid) && native(modifier);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        foreach (var instruction in instructions) {
            if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, Flat)) {
                instruction.opcode = OpCodes.Call;
                instruction.operand = FlatGetter;
            } else if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, FlatTouch)) {
                instruction.opcode = OpCodes.Call;
                instruction.operand = FlatTouchGetter;
            }
            yield return instruction;
        }
    }
}
