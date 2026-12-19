using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.Enums;
using Kingmaker.RuleSystem.Rules.Damage;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.NineSwords;

internal static class DevotedSpiritContent {
    internal const string Spirit="devotedSpirit";
    private static BlueprintAbility kick;
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,object> Hits = new();

    internal static void Configure() {
        DevotedSpiritRemaining.Configure();
        NineSwordsContent.Add("devoted","devotedGuard","\u94c1\u536b\u6012\u89c6",1,0,true,
            "\u88ab\u4f60\u5a01\u80c1\u7684\u654c\u4eba\u653b\u51fb\u4f60\u7684\u961f\u53cb\u65f6\uff0c\u547d\u4e2d -4\uff1b\u653b\u51fb\u4f60\u65f6\u65e0\u51cf\u503c\u3002",UnitCommand.CommandType.Swift,NineSwordsTarget.Self);
        NineSwordsContent.Add("devoted","devotedVanguard","\u5148\u950b\u6253\u51fb",1,0,false,
            "\u8fd1\u6218\u547d\u4e2d\u540e\uff0c\u961f\u53cb\u5728 1 \u8f6e\u5185\u5bf9\u5176\u547d\u4e2d +4\u3002",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,
            (u,t,c)=>Strike(u,t?.Unit,c,hit=>WhiteRavenRules.Buff(hit.Target,WhiteRaven.Led,u,1)));
        NineSwordsContent.Add("devoted","devotedCrusaderStrike","\u5929\u8bdb\u65a9",1,0,false,
            "\u547d\u4e2d\u9635\u8425\u4e0d\u540c\u7684\u654c\u4eba\uff0c\u6cbb\u7597 10 \u5c3a\u5185\u7684\u81ea\u5df1\u6216\u4e00\u4f4d\u961f\u53cb\uff0c\u751f\u547d\u56de\u590d 1d6+\u6b66\u9053\u5bb6\u7b49\u7ea7\uff08\u52a0\u503c\u6700\u591a 5\uff09\u3002",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,
            (u,t,c)=>Strike(u,t?.Unit,c,hit=> {
                if(hit.Target.Descriptor.Alignment.ValueRaw==u.Descriptor.Alignment.ValueRaw)return;
                var recipient=HealTarget(u,10);
                if(recipient!=null)Rulebook.Trigger(new RuleHealDamage(u,recipient,new DiceFormula(1,DiceType.D6),
                    Math.Min(5,MartialGear.IsGear(c)?MartialGear.Initiator(u,c):MartialSourceDispatch.Initiator(u,MartialTrack.Crusader))));
            }));
        NineSwordsContent.Add("devoted","devotedFoehammer","\u7834\u654c\u91cd\u9524",2,0,false,
            "\u8fd1\u6218\u547d\u4e2d\u989d\u5916 2d6 \u4f24\u5bb3\uff0c\u672c\u51fb\u65e0\u89c6\u7269\u7406\u4f24\u5bb3\u51cf\u514d\u3002",
            UnitCommand.CommandType.Standard,NineSwordsTarget.Enemy,StoneDragonContent.Foehammer);
        kick=AbilityConfigurator.New("QqyxNineSwordsKickFloor",NineSwordsContent.Id("devoted.kickFloor"))
            .SetIcon(NineSwordsArt.Get("kickfloor")).SetDisplayName(WhiteRaven.L("kickFloor","\u8e22\u5730\u677f"))
            .SetDescription(WhiteRaven.L("kickFloor.desc","\u6218\u6597\u5916\u4f7f\u5728\u573a\u7684\u6240\u6709\u5b58\u6d3b\u961f\u4f0d\u6210\u5458\u548c\u52a8\u7269\u4f19\u4f34\u6062\u590d\u751f\u547d\u503c\u3002\u4e0d\u590d\u6d3b\uff0c\u4e0d\u957f\u4f11\uff0c\u4e0d\u5237\u65b0\u6b21\u6570\u3002"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Standard).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .AddComponent(new DevotedFloorRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList {Actions=new GameAction[]{new DevotedFloorAction()}} })
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true).Configure();
        NineSwordsContent.Add("devoted",Spirit,"\u6218\u6597\u4e4b\u9b42",1,0,true,
            "\u6bcf\u6b21\u771f\u5b9e\u8fd1\u6218\u547d\u4e2d\u4e3a\u4e00\u4e2a\u961f\u53cb\u6062\u590d 2 \u70b9\u751f\u547d\u503c\u3002\u6218\u6597\u5916\u53ef\u4f7f\u7528\u8e22\u5730\u677f\u4e3a\u5168\u961f\u8865\u6ee1\u751f\u547d\u503c\u3002",
            UnitCommand.CommandType.Swift,NineSwordsTarget.Self, configureStance: buff=>BuffConfigurator.For(buff).AddComponent(new AddFacts {m_Facts=new[]{kick.ToReference<BlueprintUnitFactReference>()}}).Configure());
    }

    private static bool Active(UnitEntityData u) => WhiteRavenRules.Has(u,WhiteRaven.Find(Spirit)?.Buff);
    internal static IEnumerable<UnitEntityData> Team(UnitEntityData u) =>
        Game.Instance?.Player?.PartyAndPets.Where(x=>x?.IsInGame==true && x!=null && !x.State.IsDead && (x==u || x.IsAlly(u)))
            .GroupBy(x=>x.UniqueId).Select(g=>g.First()) ?? Enumerable.Empty<UnitEntityData>();

    internal static bool CanKick(UnitEntityData u) =>
        u!=null && u.State.CanAct && Active(u) && !u.IsInCombat && !Team(u).Any(x=>x.IsInCombat)
            && Team(u).Any(x=>x.HPLeft<x.MaxHP);

    internal static void Kick(UnitEntityData u) {
        if(!CanKick(u))return;
        foreach(var x in Team(u).ToArray()) {
            if(x.IsInCombat || x.State.IsDead || x.HPLeft>=x.MaxHP)continue;
            Rulebook.Trigger(new RuleHealDamage(u,x,x.MaxHP-x.HPLeft));
        }
    }

    private static void Strike(UnitEntityData u,UnitEntityData target,Kingmaker.UnitLogic.Mechanics.MechanicsContext context,Action<RuleAttackWithWeapon> onHit) {
        var weapon=u.Body.PrimaryHand.Weapon ?? u.Body.EmptyHandWeapon;
        if(target?.IsInGame!=true || target.State.IsDead || !u.IsEnemy(target) || weapon?.Blueprint.IsMelee!=true)return;
        var attack=new RuleAttackWithWeapon(u,target,weapon,0);
        if(context!=null)context.TriggerRule(attack);else Rulebook.Trigger(attack);
        if(attack.AttackRoll is {IsHit:true,IsFake:false})onHit(attack);
    }

    internal static UnitEntityData HealTarget(UnitEntityData actor,int? range=null) {
        var preference=actor.Get<WhiteRavenPart>()?.State(MartialTrack.Crusader).SpiritHealTarget;
        var choices=Team(actor).Where(x=>x.HPLeft<x.MaxHP && (range==null || !x.Descriptor.IsUndead) && (range==null ||
            x==actor || actor.DistanceTo(x)<=WhiteRavenRules.Ft(range.Value)));
        return preference==null?choices.OrderBy(x=>x.HPLeft).ThenBy(x=>x.UniqueId,StringComparer.Ordinal).FirstOrDefault()
            : choices.FirstOrDefault(x=>x.UniqueId==preference);
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Guard {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            var target=__instance.Target;
            var attacker=__instance.Initiator;
            if(!WhiteRaven.Available || target==null || attacker==null || !attacker.IsEnemy(target))return;
            var guard=Team(target).FirstOrDefault(x=>x!=target && x.Buffs.GetBuff(WhiteRaven.Find("devotedGuard")?.Buff) is {Active:true, IsSuppressed:false}
                && WhiteRavenRules.Threatens(x,attacker));
            if(guard?.Buffs.GetBuff(WhiteRaven.Find("devotedGuard")?.Buff) is {Active:true, IsSuppressed:false} fact)
                __instance.AddModifier(-4,fact,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Hit {
        static void Postfix(RuleAttackWithWeapon __instance) {
            var actor=__instance.Initiator;
            if(actor?.IsInCombat!=true || !Active(actor) || __instance.AttackRoll is not {IsHit:true,IsFake:false}
                || __instance.Weapon?.Blueprint.IsMelee!=true || __instance.Target==null || !actor.IsEnemy(__instance.Target)
                || Hits.TryGetValue(__instance,out _))return;
            Hits.Add(__instance,new object());
            var target=HealTarget(actor);
            if(target!=null)Rulebook.Trigger(new RuleHealDamage(actor,target,2));
        }
    }
}

[TypeId("0c233a22fe9f49b592588284cdb19e7c")]
public sealed class DevotedFloorRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>DevotedSpiritContent.CanKick(ability?.Caster?.Unit);
    public string GetAbilityRestrictionUIText()=>"\u9700\u6218\u6597\u4e4b\u9b42\u6b65\u6cd5\uff0c\u4e14\u961f\u4f0d\u5904\u4e8e\u6218\u6597\u5916\u3002";
}
[TypeId("0c233a22fe9f49b592588284cdb19e7d")]
public sealed class DevotedFloorAction : ContextAction {
    public override string GetCaption()=>"Heal the party outside combat";
    public override void RunAction()=>DevotedSpiritContent.Kick(Context?.MaybeCaster);
}
