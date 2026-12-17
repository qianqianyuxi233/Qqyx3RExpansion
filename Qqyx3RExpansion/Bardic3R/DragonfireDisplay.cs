#if QQYX_3R_112
using HarmonyLib;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UI.Common;
using Kingmaker.UI.MVVM._VM.Tooltip.Bricks;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UnitLogic;
using Kingmaker.Utility.UnitDescription;
using Owlcat.Runtime.UI.Tooltips;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class DragonfireDisplay {
    internal static string Summary(int dice,BardicDragonHeritage.Element element) {
        var label=element switch {
            BardicDragonHeritage.Element.Cold => ("cold","寒冷"),
            BardicDragonHeritage.Element.Electricity => ("electricity","电击"),
            BardicDragonHeritage.Element.Sonic => ("sonic","音波"),
            BardicDragonHeritage.Element.Acid => ("acid","强酸"),
            _ => ("fire","火焰"),
        };
        return PsionClass.Text($"Dragonfire Inspiration: +{dice}d6 {label.Item1} damage per weapon hit.",
            $"龙火鼓舞：武器每次命中额外造成 {dice}d6 {label.Item2}伤害。");
    }

    [HarmonyPatch(typeof(TooltipTemplateBuff),nameof(TooltipTemplateBuff.GetBody),typeof(TooltipTemplateType))]
    private static class BuffTooltip {
        private static void Postfix(TooltipTemplateBuff __instance,ref IEnumerable<ITooltipBrick> __result) {
            var buff=__instance.Buff;
            int dice=ThreeRBardic.DragonfireDice(buff);
            if(dice>0 && __result!=null)
                __result=__result.Append(new TooltipBrickText(
                    Summary(dice,ThreeRBardic.DragonfireElement(buff)),TooltipTextType.Paragraph));
        }
    }

    [HarmonyPatch(typeof(UIUtilityItem),nameof(UIUtilityItem.GetAttackParametersEntity),
        typeof(ItemEntityWeapon),typeof(UnitDescriptor),typeof(UIUtilityItem.AttackHandType))]
    private static class AttackPanel {
        private static readonly System.Reflection.MethodInfo Format=AccessTools.Method(typeof(UIUtilityItem),
            "GetCharScreenDamageText",new[]{typeof(List<UnitDescription.UIDamageInfo>)});
        private static void Postfix(ItemEntityWeapon weaponEntity,UnitDescriptor unit,UIUtilityItem.AttackData __result) {
            if (weaponEntity==null || __result?.DamageData==null ||
                !ThreeRBardic.TryGetDragonfire(unit?.Unit,out var source,out int dice,out var element)) return;
            var line=new UnitDescription.UIDamageInfo { Damage=new DamageDescription {
                Dice=new DiceFormula(dice,DiceType.D6), SourceFact=source,
                TypeDescription=new DamageTypeDescription {
                    Type=DamageType.Energy, Energy=BardicDragonHeritage.DamageType(element),
                },
            }};
            __result.DamageData=__result.DamageData.Append(line).ToList();
            if(Format?.Invoke(null,new object[]{__result.DamageData}) is string text) __result.Damage=text;
        }
    }
}
#endif