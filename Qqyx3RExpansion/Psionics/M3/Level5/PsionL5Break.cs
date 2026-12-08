using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Controllers.Units;
using Kingmaker.Controllers.Combat;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.Utility;
using Newtonsoft.Json;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5Break {
    internal const string Id="psychotic-break", Buff=PsionL5.Prefix+"5111";
    internal static BlueprintBuff Compulsion {get;private set;}
    internal static void Configure() {
        var power=PsionL5.Powers.Single(x=>x.Id==Id);
        Compulsion=PsionL5.Buff(Id,Buff)
            .AddComponent(new SpellDescriptorComponent {Descriptor=SpellDescriptor.MindAffecting|SpellDescriptor.Compulsion})
            .Configure();
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(Id,9,false,false,
            (int extra,out PsionicEffect effect)=>{
                effect=new PsionicEffect(0,0,0,extra/2,Id);return extra>=0 && extra%2==0;
            }));
        PsionL4Attack.Ability(Id,power.Guid,power.En,power.Zh,
            "All creatures in a 15-foot burst that fail Will are compelled to attack their last attacker, or the nearest legal creature, for 1 round per ML. Every additional 2 PP gives +1 DC.",
            "15 英尺内敌友都须进行意志豁免。失败者被迫攻击最近攻击过它的生物；没有时攻击最近合法生物。每 ML 持续 1 轮，每额外投入 2 PP 增加 1 DC。",
            PsionL5.Icon(Id),AbilityRange.Medium,true)
            .SetCanTargetPoint(true).SetCanTargetEnemies(true).SetCanTargetFriends(true).SetCanTargetSelf(true)
            .SetSpellDescriptor(SpellDescriptor.MindAffecting|SpellDescriptor.Compulsion)
            .SetLocalizedSavingThrow(PsionClass.L(Id+".Save","Will negates","意志无效"))
            .AddComponent(PsionL4Attack.Mark(Id))
            .AddComponent(new PsionL4EnergyBallArea {
                m_Radius=15.Feet(), m_TargetType=Kingmaker.UnitLogic.Abilities.Components.TargetType.Any, m_IncludeDead=false,
                m_Condition=new Kingmaker.ElementsSystem.ConditionsChecker{
                    Operation=Kingmaker.ElementsSystem.Operation.And,Conditions=Array.Empty<Kingmaker.ElementsSystem.Condition>()},
                m_SpreadSpeed=0.Feet(),
            }).AddComponent(PsionL4Attack.Run(new QqyxL5BreakApply(),SavingThrowType.Will)).Configure();
    }

    [HarmonyPatch(typeof(CombatController),nameof(CombatController.StartTurn))]
    private static class StartTurn {
        private static void Postfix(UnitEntityData unit)=>unit?.Get<QqyxL5Compulsion>()?.Start();
    }
    [HarmonyPatch(typeof(UnitTicksController),nameof(UnitTicksController.TickNextRound))]
    private static class RealTimeTurn {
        private static void Postfix(UnitEntityData unit) {
            if(!CombatController.IsInTurnBasedCombat()) unit?.Get<QqyxL5Compulsion>()?.Start();
        }
    }
    [HarmonyPatch(typeof(UnitCommands),"Run",typeof(UnitCommand),typeof(bool),typeof(bool))]
    private static class DoNotPermitOtherCommands {
        private static bool Prefix(UnitEntityData ___m_Owner,UnitCommand cmd)=>
            ___m_Owner?.Get<QqyxL5Compulsion>()?.Allows(cmd)!=false;
    }

    [HarmonyPatch(typeof(UnitCombatState),nameof(UnitCombatState.AttackOfOpportunity))]
    private static class RestrictOpportunity {
        private static bool Prefix(UnitCombatState __instance,UnitEntityData target,ref bool __result) {
            if(__instance.Unit.Get<QqyxL5Compulsion>()?.CanMakeOpportunity(target)!=false)return true;
            __result=false;return false;
        }
    }
    [HarmonyPatch(typeof(RuleAttackRoll),nameof(RuleAttackRoll.OnTrigger))]
    private static class RememberLastAttack {
        private static void Postfix(RuleAttackRoll __instance) {
            var target=__instance.Target;
            var attacker=__instance.Initiator;
            if(__instance.IsFake || target?.IsInCombat!=true || attacker==null || target==attacker || !attacker.IsInGame) return;
            target.Ensure<QqyxL5Compulsion>().Remember(attacker);
        }
    }
}

public sealed class QqyxL5BreakApply:ContextAction {
    public override string GetCaption()=> "Compel the target to retaliate";
    public override void RunAction() {
        var source=Context?.SourceAbilityContext;
        if(PsionL5Break.Compulsion==null || source?.MaybeCaster is not { } caster || Target?.Unit is not { } unit
            || Context.SavingThrow?.IsPassed!=false || !PsionL4DeathUrge.Allows(unit)
            || GameHelper.IsAttackingGreenNPC(caster,unit)
            || !PsionicHarmonyPatches.TryGetPlan(source,out var plan)) return;
        var effect=unit.Descriptor.AddBuff(PsionL5Break.Compulsion,source,TimeSpan.FromSeconds(6*plan.Source.ManifesterLevel));
        if(effect!=null) unit.Ensure<QqyxL5Compulsion>().Activate();
    }
}

public sealed class QqyxL5Compulsion:UnitPart {
    [JsonProperty] private UnitReference last;
    [JsonProperty] private UnitReference designated;
    private UnitCommand forced;
    private TurnController handled;
    private bool dispatching;
    private bool Active=>PsionL5Break.Compulsion!=null && Owner?.IsInCombat==true &&
        Owner.Buffs.GetBuff(PsionL5Break.Compulsion) is {Active:true,IsSuppressed:false};
    private bool Legal(UnitEntityData other)=>other!=null && other!=Owner && other.IsInGame &&
        !other.State.IsDead && !other.Suppressed && other.View!=null &&
        other.HoldingState==Owner.HoldingState && !GameHelper.IsAttackingGreenNPC(Owner,other);
    internal bool CanMakeOpportunity(UnitEntityData unit)=>!Active || designated.Value==unit;
    internal void Remember(UnitEntityData unit)=>last=unit;
    internal void Activate() {
        designated=default; forced=null;
        Owner.Commands.InterruptAll(true);
    }
    internal bool Allows(UnitCommand cmd) => !Active || dispatching || cmd.Cutscene || ReferenceEquals(cmd,forced);
    internal void Start() {
        if(!Active || !Owner.State.CanAct) return;
        if(CombatController.IsInTurnBasedCombat()) {
            var current=Game.Instance.TurnBasedCombatController.CurrentTurn;
            if(current==null || current.Rider!=Owner || handled==current) return;
            handled=current;
        }
        var foe=last.Value;
        if(!Legal(foe)) foe=Game.Instance.State.Units.Where(Legal).OrderBy(u=>Owner.DistanceTo(u)).ThenBy(u=>u.UniqueId).FirstOrDefault();
        designated=foe;
        if(foe==null) return;
        Owner.Commands.InterruptAll(true);
        forced=new UnitAttack(foe);
        dispatching=true;
        try { Owner.Commands.Run(forced); }
        finally { dispatching=false; }
    }
}
