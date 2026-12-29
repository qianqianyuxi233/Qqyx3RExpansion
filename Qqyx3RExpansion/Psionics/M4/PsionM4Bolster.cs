using System.Reflection;
using System.Reflection.Emit;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints.Classes;
using Kingmaker.RuleSystem;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionM4Bolster {
    internal const string Id="5dece53fa65d4646b0695247be07eff3";
    internal static BlueprintFeature Feature { get; private set; }
    internal static void Configure() {
        if(Feature!=null)return;
        var icon=BlueprintTool.Get<BlueprintFeature>(FeatureRefs.BolsteredSpellFeat.ToString())?.Icon ?? PsionPowers.RequireIcon("icon_empower_power.png");
        Feature=FeatureConfigurator.New("QqyxPsionM4BolsteredPower",Id).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M4.Bolster.Name","Bolstered Power","灵能增效"))
            .SetDescription(PsionClass.L("M4.Bolster.Desc",
                "Spend 2 extra PP to add 2 points of hit-point damage for each damage die of a supported power. This does not add damage dice, change augmentation, affect healing or ability-score damage, or produce splash damage. The maximum PP and number of metapsionic feats follow the normal rules.",
                "额外支付 2 PP，使受支持异能的每个生命值伤害骰额外造成 2 点伤害。不会增加伤害骰数或改变增幅，也不会提高治疗量、属性伤害或产生溅射。总灵能点消耗与超能专长数量仍受通常规则限制。"))
            .SetIcon(NewResourceArt.For(Id,icon)).SetGroups(FeatureGroup.Feat).Configure();
    }
    // Each ID has audited HP damage actions or a dedicated persistent damage path.
    internal static bool Supports(string id)=>NativeSupports(id) || id is
        "energy-wall" or "energy-retort" or "burrowing-bonds" or "matter-agitation" or
        "energy-current" or "cranial-deluge" or "energy-trap" or "gemstone-breath" or PsionL10.Destruction or PsionL10.Slash;
    private static bool NativeSupports(string id)=>id is
        "crystal-shard" or "energy-ray" or "mind-thrust" or "energy-missile" or "control-object"
        or "recall-agony" or "swarm-of-crystals" or "energy-stun" or "concussion-blast"
        or "energy-bolt" or "energy-burst" or "energy-cone" or "energy-ball" or "energy-flash"
        or "amethyst-burst" or "crystalstorm" or "energy-push" or "dimension-twist"
        or "hail-of-crystals" or "celestial-conduit" or "baleful-teleport" or "psychic-crush"
        or "disintegrate-psionic" or "energy-barrage" or "ultrablast" or "recall-death"
        or "tornado-blast" or "assimilate";

    // Never toggle the engine metamagic flag. Its native implementation also switches on
    // splash damage and precision suppression. Use the existing magnitude only, preserving
    // native save, shared AoE roll, critical, DR and Empower ordering.
    internal static bool Enabled(MechanicsContext ctx) {
        if(ctx?.SourceAbilityContext is not {} cast || cast.MaybeCaster==null ||
            ctx.SourceAbility!=cast.Ability.Blueprint || ctx.MaybeCaster!=cast.MaybeCaster)return false;
        var m=PsionicAbilityAdapter.Mark(cast.Ability);
        return m!=null && m.SourceId==PsionClass.Source && Supports(m.PowerId)
            && PsionicHarmonyPatches.TryGetPlan(cast,out var p) && p.Bolstered &&
            p.Power.Id==m.PowerId && p.Source.Id==m.SourceId;
    }
    internal static int Flat(MechanicsContext ctx,bool bolstered,int dice)=>
        bolstered && !(ctx?.HasMetamagic(Metamagic.Bolstered)??false) ? checked(2*Math.Max(0,dice)) : 0;
    internal static int Extra(MechanicsContext ctx,int dice)=>Flat(ctx,Enabled(ctx),dice);

    // Only used by the three private persistent energy powers. Their own contexts do
    // not otherwise consume DamageBonus. Context children and native save/load copy
    // shared values, unlike weak in-memory manifestation plans. Restrict reads to
    // those explicit private effect paths and reject native bolstering on the same hit.
    private const int PersistentStamp=0x4A043041;
    internal static void Stamp(MechanicsContext ctx,bool bolstered) {
        if(ctx!=null)ctx[AbilitySharedValue.DamageBonus]=bolstered?PersistentStamp:0;
    }
    internal static bool Saved(MechanicsContext ctx)=>ctx!=null && !ctx.HasMetamagic(Metamagic.Bolstered) && ctx[AbilitySharedValue.DamageBonus]==PersistentStamp;

    internal static int NativeBonus(MechanicsContext context,DiceFormula dice) {
        int native=MetamagicHelper.GetBolsteredDamageBonus(context,dice);
        if(native!=0 || !PsionM4Empower.HasVariableRoll(dice) || !Enabled(context))return native;
        var id=PsionicAbilityAdapter.Mark(context.SourceAbilityContext.Ability).PowerId;
        // Persistent powers have their own explicit once-per-die inputs. Restrict
        // this native path to an actual action of this immediate cast, not a nested
        // buff's proc inheriting the Rulebook's ambient source.
        return NativeSupports(id) && context.AssociatedBlueprint==context.SourceAbility
            ? Flat(context,true,dice.Rolls) : native;
    }

    [HarmonyPatch]
    private static class NativeHpDamage {
        private static MethodBase TargetMethod() =>
            typeof(ContextActionDealDamage).GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Single(m=>m.Name=="GetDamageRule"&&
                m.GetParameters().Length==2 && m.GetParameters()[1].IsOut);
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) {
            var source=AccessTools.Method(typeof(MetamagicHelper),nameof(MetamagicHelper.GetBolsteredDamageBonus));
            var target=AccessTools.Method(typeof(PsionM4Bolster),nameof(NativeBonus));
            int count=0;
            foreach(var i in code) {
                if(i.Calls(source)){i.opcode=OpCodes.Call;i.operand=target;count++;}
                yield return i;
            }
            if(count!=1)throw new InvalidOperationException($"Unexpected native HP damage implementation: bolster calls={count}");
        }
    }
}
