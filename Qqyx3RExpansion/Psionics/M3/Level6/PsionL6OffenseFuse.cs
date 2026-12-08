#if QQYX_TRAINING_DUMMY
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Offense {
    private const string FusePhysical=Prefix+"0021", FuseSensory=Prefix+"0022", FuseRevert=Prefix+"0023";
    private static BlueprintBuff physicalFusion, sensoryFusion;
    private static BlueprintAbility revertFusion;
    private const string Incorporeal="c4a7f98d743bc784c9d4cf2105852c39", Construct="fd389783027d63343b4a5634bd81645f";

    static partial void ConfigureFuseSpecial() {
        var p=Powers.Single(x=>x.Id==Fuse);
        var icon=Icon(Fuse);
        physicalFusion=BuffConfigurator.New("QqyxPsionL6.FuseFleshPhysical",FusePhysical)
            .SetDisplayName(PsionClass.L("L6.Fuse.Physical","Fused flesh","肌体融合：肢体"))
            .SetIcon(icon).OnConfigure(bp=>bp.Stacking=StackingType.Replace)
            .AddComponent(new AddCondition{Condition=UnitCondition.CantMove})
            .AddComponent(new AddCondition{Condition=UnitCondition.CanNotAttack})
            .AddComponent(new AddFacts { m_Facts=new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(FuseRevert)} })
            .Configure();
        sensoryFusion=BuffConfigurator.New("QqyxPsionL6.FuseFleshSensory",FuseSensory)
            .SetDisplayName(PsionClass.L("L6.Fuse.Sensory","Sensory fusion","肌体融合：感官"))
            .SetIcon(icon).OnConfigure(bp=>bp.Stacking=StackingType.Replace)
            .AddComponent(new AddCondition{Condition=UnitCondition.Blindness})
            .AddComponent(new AddCondition{Condition=UnitCondition.ExAndSuAbilitiesForbidden}).Configure();
        revertFusion=PsionL4Attack.Ability(Fuse+".recover",FuseRevert,"Revert Shape","恢复正常形态",
            "If you can change shape, you can undo Fuse Flesh as a standard action without spending PP.",
            "能变形的生物可用标准动作解除自身的肌体融合，不消耗 PP。",icon,AbilityRange.Personal,false)
            .SetType(AbilityType.Special).SetCanTargetSelf(true)
            .AddComponent(PsionL4Attack.Run(new PsionL6FuseRestore())).Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Fuse,11,false,false,
            (int extra,out PsionicEffect effect)=>{effect=new(0,1,0,extra/2,Fuse);return extra>=0&&extra%2==0;}));
        PsionL4Attack.Ability(Fuse,p.Guid,p.En,p.Zh,
            "On a melee touch hit, a failed Fortitude save prevents physical actions but leaves purely mental manifestations available. A separate failed Fortitude save also blinds the target and stops manifestations and other active abilities. Passive abilities are not removed. A target that can change shape can undo this effect as a standard action. Each extra 2 PP adds +1 DC to both saves.",
            "近战接触命中后，首次强韧豁免失败会阻止肢体行动，但仍能施展纯精神异能。另一次强韧豁免失败还会使目标失明，无法显能或使用其他主动能力。被动能力不被移除。能变形的目标可用标准动作复原。每额外投入 2 PP，两次豁免的 DC 各提高 1。",
            icon,AbilityRange.Touch,true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .SetLocalizedSavingThrow(PsionClass.L("L6.Fuse.Save","Two Fortitude saves","两道强韧豁免"))
            .AddComponent(PsionL4Attack.Mark(Fuse))
            .AddComponent(new PsionL6FuseTarget())
            .AddComponent(new AbilityDeliverTouch{m_TouchWeapon=BlueprintTool.GetRef<BlueprintItemWeaponReference>("bb337517547de1a4189518d404ec49d4")})
            .AddComponent(PsionL4Attack.Run(new PsionL6FuseApply())).Configure();
    }

    internal static bool Flesh(UnitEntityData u) {
        if(u is not {IsInGame:true,Suppressed:false} || u.State.IsDead
            || u.HasFact(BlueprintTool.Get<BlueprintUnitFact>(Incorporeal))
            || u.Buffs.Enumerable.Any(b=>b.Active&&!b.IsSuppressed && b.Blueprint.name.StartsWith("GaseousForm",StringComparison.Ordinal))) return false;
        string n=u.Blueprint.name;
        if(u.Descriptor.IsUndead)
            return n.IndexOf("Zombie",StringComparison.OrdinalIgnoreCase)>=0 || n.IndexOf("Vampire",StringComparison.OrdinalIgnoreCase)>=0
                || n.IndexOf("Ghoul",StringComparison.OrdinalIgnoreCase)>=0 || n.IndexOf("Ghast",StringComparison.OrdinalIgnoreCase)>=0;
        if(u.HasFact(BlueprintTool.Get<BlueprintUnitFact>(Construct))) return n.IndexOf("FleshGolem",StringComparison.OrdinalIgnoreCase)>=0;
        return n.IndexOf("Elemental",StringComparison.OrdinalIgnoreCase)<0 && n.IndexOf("Ooze",StringComparison.OrdinalIgnoreCase)<0;
    }

    internal static bool IsShapechanger(UnitEntityData unit) =>
        unit?.GetActivePolymorph()!=null || (unit?.Abilities.Enumerable.Any(a=>a.Blueprint.Type is AbilityType.Supernatural or AbilityType.Extraordinary
            && (a.Blueprint.GetComponent<SpellDescriptorComponent>()?.Descriptor & SpellDescriptor.Polymorph)==SpellDescriptor.Polymorph)??false);
    internal static bool PhysicalFusion(UnitEntityData u) => physicalFusion!=null &&
        u?.Buffs.Enumerable.Any(b=>b.Blueprint==physicalFusion&&b.Active&&!b.IsSuppressed)==true;
    private static bool SensoryFusion(UnitEntityData u) => sensoryFusion!=null &&
        u?.Buffs.Enumerable.Any(b=>b.Blueprint==sensoryFusion&&b.Active&&!b.IsSuppressed)==true;
    internal static bool CanUse(UnitEntityData u,AbilityData a) {
        if(!PhysicalFusion(u))return true;
        if(a?.Blueprint==revertFusion)return IsShapechanger(u);
        if(SensoryFusion(u) || a==null)return false;
        var mark=PsionicAbilityAdapter.Mark(a);
        return mark!=null && a.Blueprint.Range!=AbilityRange.Touch && a.Blueprint.Type==AbilityType.SpellLike
            && a.Blueprint.GetComponent<AbilityDeliverTouch>()==null;
    }
    internal static void ReleaseFusion(UnitEntityData u) {
        if(!PhysicalFusion(u) || !IsShapechanger(u))return;
        foreach(var b in u.Buffs.Enumerable.Where(b=>b.Blueprint==physicalFusion||b.Blueprint==sensoryFusion).ToArray()) b.Remove();
    }
    internal static void ApplyFusion(AbilityExecutionContext cast, ManifestPlan plan, UnitEntityData unit, UnitEntityData caster) {
        // Only use the situational +4 when concrete native flight plus the actual
        // lack of a landing navmesh gives evidence of dangerous loss of movement.
        int unsafePosition=unit.State.Features.Flying&&!ObstacleAnalyzer.IsPointInsideNavMesh(unit.Position)?4:0;
        bool Saves()=>cast.TriggerRule(new RuleSavingThrow(unit,SavingThrowType.Fortitude,cast.Params.DC){
            Reason=cast,SuccessBonus=unsafePosition,
        }).IsPassed;
        if(Saves())return;
        if(PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(FusePhysical),UseDurationSeconds=true,DurationSeconds=6*plan.Source.ManifesterLevel,
        },plan.Power) is { } body)body.RunAction();
        if(!PhysicalFusion(unit) || Saves())return;
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(FuseSensory),UseDurationSeconds=true,DurationSeconds=6*plan.Source.ManifesterLevel,
        },plan.Power).RunAction();
    }

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.IsAvailableForCast),MethodType.Getter)]
    private static class RestrictActiveAbility {
        private static void Postfix(AbilityData __instance,ref bool __result) {
            if(__result&&!CanUse(__instance.Caster?.Unit,__instance))__result=false;
        }
    }
    [HarmonyPatch(typeof(UnitCommands),"Run",typeof(UnitCommand),typeof(bool),typeof(bool))]
    private static class RestrictBodyCommands {
        private static bool Prefix(UnitEntityData ___m_Owner, UnitCommand cmd) =>
            !PhysicalFusion(___m_Owner) || cmd?.Cutscene==true
            || cmd is UnitUseAbility use && CanUse(___m_Owner,use.Ability);
    }
    [HarmonyPatch(typeof(ActivatableAbility),nameof(ActivatableAbility.IsAvailable),MethodType.Getter)]
    private static class RestrictToggles {
        private static void Postfix(ActivatableAbility __instance,ref bool __result) {
            if(__result&&PhysicalFusion(__instance.Owner))__result=false;
        }
    }
}
public sealed class PsionL6FuseTarget:BlueprintComponent,Kingmaker.UnitLogic.Abilities.Components.Base.IAbilityTargetRestriction {
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target)=>PsionL6Offense.Flesh(target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target)=>
        PsionClass.Text("Choose a corporeal creature with flesh.","请选择有实体血肉的生物。");
}
public sealed class PsionL6FuseApply:ContextAction {
    public override string GetCaption()=> "Resolve the physical and sensory stages separately";
    public override void RunAction() {
        if (Context?.SourceAbilityContext is {} cast && cast.MaybeCaster is {} caster
            && Target?.Unit is {} unit && PsionL6Offense.Flesh(unit)
            && PsionicHarmonyPatches.TryGetPlan(cast,out var plan) && plan.Power.Id==PsionL6Offense.Fuse)
            PsionL6Offense.ApplyFusion(cast,plan,unit,caster);
    }
}
public sealed class PsionL6FuseRestore:ContextAction {
    public override string GetCaption()=> "Use existing shapechange to restore un-fused anatomy";
    public override void RunAction()=>PsionL6Offense.ReleaseFusion(Context?.MaybeCaster);
}
#endif

