using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Bardic3R;

internal static class BardicCacophony {
    internal const string SpellId = "35bd5000fdb946d781799e41aa836e10";
    internal const string AreaId = "35bd5000fdb946d781799e41aa836e11";
    internal const string BuffId = "35bd5000fdb946d781799e41aa836e12";
    private static BlueprintBuff field;
    internal static void Configure() {
        var title=LocalizationTool.CreateString("Bardic3R.Cacophony.Name","刺耳喧嚣");
        var desc=LocalizationTool.CreateString("Bardic3R.Cacophony.Desc",
            "你在指定地点制造半径 40 尺的刺耳喧嚣，持续每施法者等级 1 轮，不分敌友。未免疫音波的生物受到的音波伤害增加 50%。受影响的生物施法时必须通过专注检定，DC 为本法术的 DC 加上正在施展的法术环阶。无豁免，法术抗力有效。");
        var icon=IconLoader.Load("bard_cacophony.png");
        field=BuffConfigurator.New("Qqyx3R.CacophonyBuff",BuffId)
            .SetDisplayName(title).SetDescription(desc).SetIcon(icon)
            .AddComponent(new AddEnergyVulnerability { name="$Cacophony$Sonic", Type=DamageEnergyType.Sonic })
            .Configure();
        AbilityAreaEffectConfigurator.New("Qqyx3R.CacophonyArea",AreaId)
            .AddComponent(new AbilityAreaEffectBuff {
                name="$Cacophony$Buff", m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(BuffId),
                Condition=new ConditionsChecker { Operation=Operation.And, Conditions=Array.Empty<Condition>() },
            })
            .OnConfigure(b => { b.Size=new Feet(40); b.Shape=AreaEffectShape.Cylinder; b.AffectEnemies=true; b.SpellResistance=true; b.Fx=new Kingmaker.ResourceLinks.PrefabLink(); })
            .Configure();
        AbilityConfigurator.New("Qqyx3R.CreakingCacophony",SpellId)
            .SetDisplayName(title).SetDescription(desc).SetIcon(icon)
            .SetType(AbilityType.Spell).SetActionType(UnitCommand.CommandType.Standard)
            .SetRange(AbilityRange.Medium).SetCanTargetPoint(true).SetSpellResistance(true)
            .AddComponent(new AbilityAoERadius { name="CacophonyPreview", m_Radius=new Feet(40), m_TargetType=TargetType.Any })
            .AddComponent(new SpellComponent { name="$Cacophony$School", School=SpellSchool.Illusion })
            .AddComponent(new SpellDescriptorComponent { name="$Cacophony$Descriptor", Descriptor=SpellDescriptor.Sonic })
            .AddComponent(new ContextRankConfig {
                name="$Cacophony$Duration", m_Type=AbilityRankType.Default,
                m_BaseValueType=ContextRankBaseValueType.CasterLevel, m_Progression=ContextRankProgression.AsIs,
            })
            .AddComponent(new AbilityEffectRunAction {
                name="$Cacophony$Spawn", SavingThrowType=SavingThrowType.Unknown,
                Actions=new ActionList { Actions=new GameAction[] {
                    new ContextActionSpawnAreaEffect {
                        name="$Cacophony$Area", m_AreaEffect=BlueprintTool.GetRef<BlueprintAbilityAreaEffectReference>(AreaId),
                        DurationValue=new ContextDurationValue {
                            Rate=DurationRate.Rounds, DiceType=DiceType.Zero,
                            DiceCountValue=new ContextValue { ValueType=ContextValueType.Simple, Value=0 },
                            BonusValue=new ContextValue { ValueType=ContextValueType.Rank, ValueRank=AbilityRankType.Default },
                            m_IsExtendable=true,
                        },
                    },
                }},
            })
            .AddToSpellList(3,BlueprintTool.GetRef<BlueprintSpellListReference>("25a5013493bdcf74bb2424532214d0c8"))
            .AddToSpellList(3,BlueprintTool.GetRef<BlueprintSpellListReference>("bad8638d40639d04fa2f80a1cac67d6b"))
            .Configure();
    }

    [HarmonyPatch(typeof(UnitUseAbility),"MakeConcentrationCheckIfCastingIsDifficult")]
    private static class DifficultCasting {
        private static void Postfix(UnitUseAbility __instance) {
            if (field==null || __instance.Cutscene || __instance.ConcentrationCheckFailed ||
                __instance.Ability is not { Blueprint.Type:AbilityType.Spell } ability ||
                __instance.Executor is not { } caster) return;
            int dc=caster.Buffs.Enumerable.Where(b=>b.Blueprint==field && b.Active && !b.IsSuppressed)
                .Select(b=>b.Context?.Params?.DC ?? 0).DefaultIfEmpty(0).Max();
            if (dc>0 && !Rulebook.Trigger(new RuleCheckConcentration(caster,ability) {
                    CustomDC=dc+ability.CalculateParams().SpellLevel,
                }).Success)
                __instance.ConcentrationCheckFailed=true;
        }
    }
}
