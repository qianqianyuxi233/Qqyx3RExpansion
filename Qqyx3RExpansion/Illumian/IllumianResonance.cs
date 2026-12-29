using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
namespace Qqyx3RExpansion.Illumian;
internal static partial class IllumianRace {
    static readonly HashSet<BlueprintGuid> Inscribed=new(new[]{
        "48a555180a109e545a6e367b1bd3f535", // Symbol of Revelation
        "8b02310b46e54de1ae9ba7161831938d", // Symbol of Weakness
        "9cebb7c46c8d4c55a0e98da9b103fd37", // Symbol of Vulnerability
        "ff652882623d43f184eb6abef741e20e", // Explosive Runes
        "1626dbd11c4143b2a5641da8f227b78c" // Incendiary Runes
    }.Select(BlueprintGuid.Parse));
    internal static BlueprintFeature Resonance;
    static partial void ConfigureResonance(List<BlueprintFeatureBase> features){
        Resonance=Feature("GlyphicResonance","Glyphic Resonance","雕刻共鸣","Against the native spells Explosive Runes, Incendiary Runes, Symbol of Revelation, Symbol of Weakness and Symbol of Vulnerability, compare your character level with the spell's caster level. If yours equals or exceeds the caster level, the spell cannot harm you. If lower, you take a –4 racial penalty on its saving throws.",
        "对抗爆裂符文、燃烧符文、揭示徽记、虚弱徽记及易伤徽记时，比较你的人物等级与该法术的施法者等级：等于或高于施法者等级则免受其效；低于则对该法术的豁免受 −4 种族减值。","Race").AddComponent(new IllumianResonanceSave()).Configure();features.Add(Resonance);
    }
    internal static int ResonanceMatch(UnitEntityData u,MechanicsContext ctx){
        if(u==null||Race==null||u.Descriptor.Progression.Race!=Race||ctx==null)return 0;
        for(var p=ctx;p!=null;p=p.ParentContext){
            if(p.SourceAbility is {} s && Inscribed.Contains(s.AssetGuid)&&p.Params?.CasterLevel>0)
                return u.Progression.CharacterLevel>=p.Params.CasterLevel?1:-1;
        }return 0;
    }
    // The five canonical stock abilities apply ALL their target consequences through these two actions,
    // including their child-area variants. Do not suppress the whole hazard or stop it from triggering
    // for other occupants. The original applies even when the power sigils are suppressed.
    [HarmonyPatch(typeof(ContextActionDealDamage),nameof(ContextActionDealDamage.RunAction))]
    static class RuneDamage{static bool Prefix(ContextActionDealDamage __instance)=>ResonanceMatch(__instance.Target?.Unit,__instance.Context)<=0;}
    [HarmonyPatch(typeof(ContextActionApplyBuff),nameof(ContextActionApplyBuff.RunAction))]
    static class RuneBuff{static bool Prefix(ContextActionApplyBuff __instance)=>ResonanceMatch(__instance.Target?.Unit,__instance.Context)<=0;}
}
[TypeId("750aaafe00594e53ab6d737100f6cf6f")]
public sealed class IllumianResonanceSave:UnitFactComponentDelegate,IInitiatorRulebookHandler<RuleSavingThrow>{
    public void OnEventAboutToTrigger(RuleSavingThrow evt){if(IllumianRace.ResonanceMatch(Owner,evt.Reason.Context)<0)evt.AddModifier(-4,Fact,ModifierDescriptor.Racial);}
    public void OnEventDidTrigger(RuleSavingThrow evt){}
}