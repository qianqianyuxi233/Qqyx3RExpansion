using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Designers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL3Transfer {
    internal const string Id = PsionL3Choices.Transfer, Blueprint = "677534eb1e67489989faf8f470421453";
    private const string Touch = "bad8f52847004736acd188680d4987a2", Spread = "a6a93b0148b5496a8c00ab92e7570daf";
    private const string TouchWeapon = "bb337517547de1a4189518d404ec49d4";
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Dictionary<UnitEntityData,int>> Shares = new();

    internal static int Load(ManifestPlan plan, UnitEntityData caster) {
        int cap = PsionL3Choices.TransferCap(plan.Cost - plan.Power.BaseCost);
        int request = plan.MenuOption == 0 ? cap : Math.Min(plan.MenuOption, cap);
        return Math.Max(0, Math.Min(request, caster.Damage));
    }
    internal static bool IsValid(ManifestPlan plan, UnitEntityData caster, UnitEntityData target) =>
        caster != null && target != null && target.IsInGame && !target.State.IsDead && Load(plan,caster)>0
        && (plan.Cost >= 11 ? target == caster : caster != target);

    internal static void Configure() {
        var icon = PsionPowers.RequireIcon("icon_empathic_transfer_hostile.png");
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id, 5, true, false, 
            (int extra, out PsionicEffect effect) => {
                effect = new PsionicEffect(0, 1, 0, 0, Id);
                return extra >= 0 && extra <= 10 && extra != 5;
            }));
        Ability(Id + ".touch", Touch, "Hostile Empathic Transfer", "恶意伤痛转移", icon, AbilityRange.Touch,
            "Make a melee touch attack against one creature. Transfer up to 50 HP of your actual injuries, or the configured lower amount. Will halves; each extra 1 PP adds 10 to the cap (max 90).",
            "对一个生物进行近战接触攻击。转移最多 50 点真实伤害，也可在典籍里指定更小的数值。意志减半；每额外 1 PP 上限＋10，最多 90。")
            .SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true })
            .AddComponent(new AbilityDeliverTouch { m_TouchWeapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>(TouchWeapon) })
            .AddComponent(Run()).Configure();
        Ability(Id + ".area", Spread, "Hostile Empathic Transfer: Spread", "恶意伤痛转移 · 扩散", icon, AbilityRange.Personal,
            "Spend 6 more PP to affect everyone else in a 20-ft spread, allies included. Targets share one fixed transfer budget. Saves, resistance and overkill do not heal you; unused shares are not redistributed.",
            "额外 6 PP 改为自身周围 20 英尺扩散，影响除自己外的敌我双方。所有目标平分一次转移额度。豁免、抗力或溢出伤害不回血；未用份额不转给下一目标。")
            .SetCanTargetSelf(true)
            .AddComponent(new PsionicAbilityComponent { SourceId = PsionClass.Source, PowerId = Id, Dynamic = true, FixedExtraPoints = 6 })
            .AddComponent(new PsionL3TransferArea {
                m_Radius=20.Feet(), m_TargetType=TargetType.Any, m_IncludeDead=false,
                m_Condition=new ConditionsChecker { Operation=Operation.And, Conditions=Array.Empty<Condition>() },
                m_SpreadSpeed=0.Feet(),
            }).AddComponent(Run()).Configure();
        Ability(Id, Blueprint, "Hostile Empathic Transfer", "恶意伤痛转移", icon, AbilityRange.Touch,
            "Transfer your own actual injuries to another creature, or pay 6 additional PP for a centered area. Choose the transfer amount in the ledger. You cannot heal beyond normal full hit points.",
            "将自己的实际伤害转给另一个生物，也可额外投入 6 PP 改为自身扩散。在典籍中选转移量，自身治疗不会超过正常满血。")
            .AddComponent(new AbilityVariants { m_Variants = new[] {
                BlueprintTool.GetRef<BlueprintAbilityReference>(Touch), BlueprintTool.GetRef<BlueprintAbilityReference>(Spread),
            } }).Configure();
    }

    private static AbilityConfigurator Ability(string key,string guid,string en,string zh,Sprite icon,AbilityRange range,string desc,string cn) =>
        AbilityConfigurator.New("QqyxPsionL3."+key,guid)
            .SetDisplayName(PsionClass.L(key+".Name",en,zh)).SetDescription(PsionLearning.Description(key,desc,cn))
            .SetIcon(icon).SetRange(range).SetType(AbilityType.SpellLike).SetActionType(UnitCommand.CommandType.Standard)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting)
            .OnConfigure(bp => {
                bp.SpellResistance=true;
                bp.m_AutoUseIsForbidden=true;
                bp.LocalizedSavingThrow=PsionClass.L(key+".Save","Will half","意志通过减半");
            });
    private static AbilityEffectRunAction Run() => new() {
        SavingThrowType = SavingThrowType.Will,
        Actions = new ActionList { Actions = new GameAction[] { new PsionL3TransferApply() } },
    };

    internal static void Prepare(AbilityExecutionContext ctx, ManifestPlan plan, UnitEntityData[] targets) {
        var result = new Dictionary<UnitEntityData,int>();
        int budget=Load(plan,ctx.MaybeCaster);
        for (int i=0;i<targets.Length;i++) result.Add(targets[i],PsionL3Choices.Quota(budget,targets.Length,i));
        Shares.Remove(ctx);
        Shares.Add(ctx,result);
    }
    internal static int Claim(AbilityExecutionContext ctx, ManifestPlan plan, UnitEntityData target) {
        if (plan.Cost<11) return Load(plan,ctx.MaybeCaster);
        if (!Shares.TryGetValue(ctx,out var shares) || !shares.TryGetValue(target,out int value)) return 0;
        shares.Remove(target);
        return Math.Min(value, Math.Max(0,ctx.MaybeCaster.Damage));
    }
}

public sealed class PsionL3TransferArea : AbilityTargetsAround {
    public override IEnumerable<TargetWrapper> Select(AbilityExecutionContext context, TargetWrapper anchor) {
        if (!PsionicHarmonyPatches.TryGetPlan(context,out var plan) || context.MaybeCaster == null)
            return Array.Empty<TargetWrapper>();
        var caster=context.MaybeCaster;
        var targets=base.Select(context,new TargetWrapper(caster)).Select(t=>t.Unit)
            .Where(u=>u!=null && u!=caster && u.IsInGame && !u.State.IsDead)
            .Distinct().OrderBy(u=>(u.Position-caster.Position).sqrMagnitude).ThenBy(u=>u.UniqueId,StringComparer.Ordinal).ToArray();
        PsionL3Transfer.Prepare(context,plan,targets);
        return targets.Select(u=>new TargetWrapper(u));
    }
}

public sealed class PsionL3TransferApply : ContextAction {
    public override string GetCaption() => "Move actual hit-point damage once";
    public override void RunAction() {
        var ctx=Context?.SourceAbilityContext;
        var target=Target?.Unit;
        var caster=ctx?.MaybeCaster;
        if (ctx==null || target==null || caster==null || caster==target || target.State.IsDead
            || !PsionicHarmonyPatches.TryGetPlan(ctx,out var plan) || Context.SavingThrow==null) return;
        int amount=PsionL3Transfer.Claim(ctx,plan,target);
        if (Context.SavingThrow.IsPassed) amount/=2;
        if (amount<=0) return;
        int before=Math.Max(0,target.HPLeft);
        var damage=new RuleDealDamage(caster,target,new DirectDamage(DiceFormula.Zero,amount)) { IgnoreDamageReduction=true };
        Context.TriggerRule(damage);
        int actual=Math.Min(Math.Min(amount,Math.Max(0,damage.Result)),Math.Max(0,before-Math.Max(0,target.HPLeft)));
        if (actual>0 && !caster.State.IsDead) Context.TriggerRule(new RuleHealDamage(caster,caster,DiceFormula.Zero,actual));
    }
}
