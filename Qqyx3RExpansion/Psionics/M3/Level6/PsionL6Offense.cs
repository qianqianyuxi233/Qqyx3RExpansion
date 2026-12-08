using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL6Offense {
    internal const string Disintegrate = "disintegrate-psionic", Barrage = "energy-barrage", Stygian = "stygian-bolt",
        Trap = "energy-trap", Fuse = "fuse-flesh";
    internal const string Prefix = "b46f84dfc2d3443c8c6e80cd9daf";
    private const string StygianTemporary = Prefix+"0010";
    private const string NativeDisintegrate = "f7a6a7d2cfeb36643915aece45349827";
    private const string Ray = "f6ef95b1f7bb52b408a5b345a330ffe8";
    private static BlueprintAbility stygianSource;

    internal static readonly (PsionEnergy Kind, string En, string Zh, SpellDescriptor Descriptor)[] Energy = {
        (PsionEnergy.Cold, "Cold", "寒冷", SpellDescriptor.Cold),
        (PsionEnergy.Electricity, "Electricity", "电击", SpellDescriptor.Electricity),
        (PsionEnergy.Fire, "Fire", "火焰", SpellDescriptor.Fire),
        (PsionEnergy.Sonic, "Sonic", "音波", SpellDescriptor.Sonic),
    };
    internal static readonly PsionLearning.Power[] Powers = {
        new(Disintegrate,Prefix+"0001","Psionic Disintegrate","灵能解离术",6,11,1),
        new(Barrage,Prefix+"0002","Energy Barrage","能量弹幕",6,11,4),
        new(Stygian,Prefix+"0003","Stygian Bolt","晦暗光束",6,11,4),
        new(Trap,Prefix+"0008","Energy Trap","能量陷阱",6,11,1),
#if QQYX_TRAINING_DUMMY
        new(Fuse,Prefix+"0009","Fuse Flesh","肌体融合",6,11,2),
#endif
    };
    internal static Sprite Icon(string id) => PsionPowers.RequireIcon("icon_"+id.Replace('-','_')+".png");

    internal static void Configure() {
        DisintegrateConfigure(); BarrageConfigure(); StygianConfigure(); ConfigureSpecial();
    }
    static partial void ConfigureSpecial();

    internal static bool ValidTarget(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) {
        if (plan == null || caster == null || target == null) return false;
        return plan.Power.Id switch {
            Disintegrate => target.Unit is { IsInGame:true, Suppressed:false } u && !u.State.IsDead && u != caster,
            Barrage or Trap => target.Unit == null && ValidBarragePoints(plan,caster,new[]{target.Point}),
            Stygian => PsionL3Attack.ValidTarget(plan,target,caster),
            Fuse => CanFuse(target.Unit) && caster != target.Unit,
            _ => false,
        };
    }

    internal static bool Ground(Vector3 p) => !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z)
        && !float.IsInfinity(p.x) && !float.IsInfinity(p.y) && !float.IsInfinity(p.z);
    internal static bool ValidBarragePoints(ManifestPlan plan, UnitEntityData caster, IReadOnlyList<Vector3> points) {
        if (plan == null || caster == null || caster.View == null || points == null || points.Count is <1 or >3
            || Game.Instance?.CurrentlyLoadedArea == null) return false;
        float r = (100 + 10 * plan.Source.ManifesterLevel).Feet().Meters, square = r*r + .001f;
        for (int i=0; i<points.Count; i++) {
            var p=points[i];
            if (!Ground(p) || (p-caster.Position).sqrMagnitude>square
                || FogOfWarController.IsInFogOfWar(p)
                || LineOfSightGeometry.Instance.HasObstacle(caster.EyePosition,p+Vector3.up*.35f,0f)) return false;
            for (int j=0;j<i;j++) if ((p-points[j]).sqrMagnitude>square) return false;
        }
        return true;
    }

    private static void DisintegrateConfigure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Disintegrate,11,false,false,
            (int extra,out PsionicEffect effect) => { effect=new(22+2*extra,1,0,0,Disintegrate); return extra>=0; }));
        PsionL4Attack.Ability(Disintegrate,Prefix+"0001","Psionic Disintegrate","灵能解离术",
            "A ranged touch hit deals 22d6 damage. Fortitude success reduces this to 5d6 regardless of augmentation. Each extra PP adds 2d6 to failed saves only. A creature disintegrates only when this damage reduces it to 0 HP or below.",
            "远程接触命中造成 22d6 伤害。强韧成功始终仅受 5d6。每额外投入 1 PP，强韧失败时的伤害增加 2d6。只有本次伤害使生物降到 0 HP 或以下时才解离。",
            Icon(Disintegrate),AbilityRange.Medium,true)
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .SetLocalizedSavingThrow(PsionClass.L("L6.Disintegrate.Save","Fortitude partial","强韧部分生效"))
            .AddComponent(PsionL4Attack.Mark(Disintegrate))
            .AddComponent(new AbilityDeliverProjectile { Type=AbilityProjectileType.Simple,NeedAttackRoll=true,
                m_Weapon=BlueprintTool.GetRef<BlueprintItemWeaponReference>(Ray),
                m_Projectiles=new[]{BlueprintTool.GetRef<BlueprintProjectileReference>("467caea41e0c2144b9e78c31f49bb288")} })
            .AddComponent(PsionL4Attack.Run(new PsionL6DisintegrateEffect(),SavingThrowType.Fortitude)).Configure();
    }

    private static void BarrageConfigure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Barrage,11,true,false,
            (int extra,out PsionicEffect effect) => { effect=new(5+extra/4,3,0,extra/4,Barrage); return extra>=0 && extra%4==0; }));
        const string en="Choose one energy and click three ground centers, including repeats. Each 10-ft burst deals 5d6 (Reflex half). Overlaps affect a creature three times, with separate saves. Each extra 4 PP adds 1d6 per burst and +1 DC; no normal energy modifiers.";
        const string zh="选择一种能量，再点选三个爆发中心，可重复同一落点。每个 10 英尺爆发造成 5d6，反射减半。重叠区域逐次豁免、逐次结算。每额外投入 4 PP，每处加 1d6，DC +1；不使用通常的能量修正。";
        var ids=Enumerable.Range(4,4).Select(i=>Prefix+i.ToString("D4")).ToArray();
        PsionL4Attack.Ability(Barrage,Prefix+"0002","Energy Barrage","能量弹幕",en,zh,Icon(Barrage),AbilityRange.Medium,false)
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .AddComponent(new AbilityVariants { m_Variants=ids.Select(BlueprintTool.GetRef<BlueprintAbilityReference>).ToArray() }).Configure();
        for (int index=0;index<ids.Length;index++) {
            var e=Energy[index];
            PsionL4Attack.Ability(Barrage+"."+e.En,ids[index],"Energy Barrage: "+e.En,"能量弹幕："+e.Zh, en,zh,Icon(Barrage),AbilityRange.Medium,false)
                .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
                .SetSpellDescriptor(e.Descriptor)
                .SetLocalizedSavingThrow(PsionClass.L("L6.Barrage.Save","Reflex half","反射减半"))
                .OnConfigure(bp=>bp.m_Parent=BlueprintTool.GetRef<BlueprintAbilityReference>(Prefix+"0002"))
                .AddComponent(PsionL4Attack.Mark(Barrage,e.Kind))
                .AddComponent(new PsionL6BarrageDelivery())
                .AddComponent(new PsionL4EnergyBallArea { m_Radius=10.Feet(),m_TargetType=TargetType.Any,
                    m_Condition=new ConditionsChecker { Conditions=Array.Empty<Condition>() } })
                .AddComponent(PsionL4Attack.Run(new PsionL6BarrageEffect { Kind=e.Kind },SavingThrowType.Reflex)).Configure();
        }
    }

    private static void StygianConfigure() {
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Stygian,11,false,false,
            (int extra,out PsionicEffect effect) => { effect=new(1+extra/4,1,0,0,Stygian); return extra>=0&&extra%4==0; }));
        BuffConfigurator.New("QqyxPsionL6.StygianTemporary",StygianTemporary)
            .SetDisplayName(PsionClass.L("L6.Stygian.Temp","Stygian vitality","晦暗活力"))
            .SetIcon(Icon(Stygian)).OnConfigure(bp=>bp.Stacking=StackingType.Replace)
            .AddComponent(new TemporaryHitPointsFromAbilityValue {
                Value=new ContextValue { ValueType=ContextValueType.Shared,ValueShared=AbilitySharedValue.StatBonus },
                Descriptor=ModifierDescriptor.UntypedStackable,RemoveWhenHitPointsEnd=true,
            }).Configure();
        // No blanket NegativeEnergy/Death descriptor: undead must reach the beneficial
        // alternative. The living branch still uses the native RuleDrainEnergy immunity path.
        stygianSource = PsionL4Attack.Ability(Stygian,Prefix+"0003","Stygian Bolt","晦暗光束",
            "A 120-ft line inflicts 1d4 temporary negative levels for one hour per ML (maximum 15); Reflex negates. Undead that fail instead gain 2d4 × 5 temporary HP for one hour. Each extra 4 PP adds 1d4 negative levels, or 2d4 × 5 temporary HP to the undead branch.",
            "120 英尺直线。反射失败受到 1d4 临时负向等级，每 ML 持续 1 小时，最多 15 小时。不死生物失败后改为获得 2d4 × 5 临时 HP，持续 1 小时。每额外投入 4 PP，多施加 1d4 负向等级，或使不死生物额外获得 2d4 × 5 临时 HP。",
            Icon(Stygian),AbilityRange.Projectile,true)
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .SetLocalizedSavingThrow(PsionClass.L("L6.Stygian.Save","Reflex negates","反射通过则无效"))
            .AddComponent(PsionL4Attack.Mark(Stygian))
            .AddComponent(new PsionL3EnergyLine { Type=AbilityProjectileType.Line,m_Length=120.Feet(),m_LineWidth=5.Feet(),
                m_Projectiles=new[]{BlueprintTool.GetRef<BlueprintProjectileReference>("8cc159ce94d29fe46a94b80ce549161f")} })
            .AddComponent(PsionL4Attack.Run(new PsionL6StygianEffect(),SavingThrowType.Reflex)).Configure();
    }

    internal static void StygianApply(UnitEntityData target, MechanicsContext ctx, ManifestPlan plan) {
        var caster=ctx.MaybeCaster;
        int aug=(plan.Cost-11)/4;
        if (target.Descriptor.IsUndead) {
            int value=5*ctx.TriggerRule(new RuleRollDice(caster,new DiceFormula(2+2*aug,DiceType.D4))).Result;
            int old=ctx[AbilitySharedValue.StatBonus];
            try {
                ctx[AbilitySharedValue.StatBonus]=value;
                PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
                    m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(StygianTemporary),
                    UseDurationSeconds=true,DurationSeconds=3600,
                },plan.Power).RunAction();
            } finally { ctx[AbilitySharedValue.StatBonus]=old; }
            return;
        }
        ctx.TriggerRule(new RuleDrainEnergy(caster,target,EnergyDrainType.Temporary,
            TimeSpan.FromHours(Math.Min(plan.Source.ManifesterLevel,15)),new DiceFormula(1+aug,DiceType.D4),0) { ParentContext=ctx });
    }

    internal static void Disintegration(UnitEntityData unit, MechanicsContext context, ManifestPlan plan) {
        int before=unit.HPLeft;
        int dice=context.SavingThrow?.IsPassed==true?5:plan.Effect.DamageDice;
        int damage=PsionL4Attack.Deal(new DamageTypeDescription{Type=DamageType.Direct},dice,DiceType.D6,0,false,false,context,true);
        if (before>0 && damage>0 && unit.HPLeft<=0)
            new ContextActionApplyBuff { m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(NativeDisintegrate),Permanent=true }.RunAction();
    }

    [HarmonyPatch(typeof(UnitPartNegativeLevels),nameof(UnitPartNegativeLevels.Add))]
    private static class FixNativeDifficultyDuration {
        private static void Prefix(MechanicsContext parentContext, ref TimeSpan? duration) {
            if (stygianSource==null || parentContext?.SourceAbility!=stygianSource
                || parentContext.SourceAbilityContext is not { } cast
                || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan)) return;
            duration=TimeSpan.FromHours(Math.Min(plan.Source.ManifesterLevel,15));
        }
    }

    // The decoupled specialist module provides this when Fuse Flesh meets the full admission gate.
    internal static bool CanFuse(UnitEntityData unit) {
#if QQYX_TRAINING_DUMMY
        return Flesh(unit);
#else
        return false;
#endif
    }
}

public sealed class PsionL6BarrageDelivery : AbilityDeliverEffect {
    public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context,TargetWrapper ignored) {
        if (!PsionicHarmonyPatches.TryGetPlan(context,out var plan) || plan.Power.Id!=PsionL6Offense.Barrage) yield break;
        var points=PsionL2Targeting.Points(context);
        if (points.Count!=3 || !PsionL6Offense.ValidBarragePoints(plan,context.MaybeCaster,points)) yield break;
        foreach(var point in points) yield return new AbilityDeliveryTarget(new TargetWrapper(point));
    }
}

public sealed class PsionL6BarrageEffect : ContextAction {
    public PsionEnergy Kind;
    public override string GetCaption()=>"Resolve one barrage burst independently";
    public override void RunAction() {
        if (Target?.Unit is not { } unit || unit.State.IsDead || Context?.SourceAbilityContext is not { } cast
            || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan) || plan.Power.Id!=PsionL6Offense.Barrage) return;
        PsionL4Attack.Deal(PsionL4Attack.EnergyType(Kind),5+(plan.Cost-11)/4,DiceType.D6,0,true,true,Context);
    }
}

public sealed class PsionL6StygianEffect : ContextAction {
    public override string GetCaption()=>"Resolve Stygian negative levels or undead temporary vitality";
    public override void RunAction() {
        if (Target?.Unit is not { } unit || unit.State.IsDead || Context?.SavingThrow?.IsPassed!=false
            || Context.SourceAbilityContext is not { } cast || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan)
            || plan.Power.Id!=PsionL6Offense.Stygian) return;
        PsionL6Offense.StygianApply(unit,Context,plan);
    }
}
public sealed class PsionL6DisintegrateEffect : ContextAction {
    public override string GetCaption()=>"Resolve Fortitude-dependent disintegration damage";
    public override void RunAction() {
        if (Target?.Unit is not { } unit || unit.State.IsDead || Context?.SavingThrow==null
            || Context.SourceAbilityContext is not { } cast || !PsionicHarmonyPatches.TryGetPlan(cast,out var plan)
            || plan.Power.Id!=PsionL6Offense.Disintegrate) return;
        PsionL6Offense.Disintegration(unit,Context,plan);
    }
}

