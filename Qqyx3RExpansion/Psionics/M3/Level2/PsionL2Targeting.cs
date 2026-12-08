using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Clicks.Handlers;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL2Targeting {
    private sealed record Draft(AbilityData Ability, object Area, PsionicCastOptions Choice, List<UnitEntityData> Picks, List<Vector3> Points);
    private sealed record Frozen(AbilityData Ability, PsionicCastOptions Choice, UnitEntityData[] Picks, Vector3? Landing=null, Vector3[] Points=null);
    private static Draft pick;
    [ThreadStatic] private static Frozen confirming;
    private static readonly ConditionalWeakTable<UnitUseAbility, Frozen> Queued = new();
    private static readonly ConditionalWeakTable<AbilityExecutionContext, Frozen> Deliveries = new();

    internal static void CopyDelivery(AbilityExecutionContext source, AbilityExecutionContext copy) {
        if (Deliveries.TryGetValue(source,out var frozen)) Deliveries.Add(copy,frozen);
    }
    internal static IReadOnlyList<UnitEntityData> Targets(AbilityExecutionContext context) =>
        context != null && Deliveries.TryGetValue(context, out var held) ? held.Picks : Array.Empty<UnitEntityData>();

    private const string Barrage = "energy-barrage", MassHop = "time-hop-mass", Banish = "psionic-banishment";
    private static bool Variable(string id) => id is PsionL2Choices.Mental or MassHop or Banish;
    private static bool NeedsPicker(string id) => PsionL2Choices.UsesPick(id) || id is Barrage or MassHop or Banish;
    internal static IReadOnlyList<Vector3> Points(AbilityExecutionContext context) =>
        context!=null && Deliveries.TryGetValue(context,out var held) && held.Points!=null ? held.Points : Array.Empty<Vector3>();

    internal static bool TryLanding(AbilityExecutionContext context,out Vector3 point) {
        point=default;
        if(context==null||!Deliveries.TryGetValue(context,out var held)||!held.Landing.HasValue) return false;
        point=held.Landing.Value;
        return true;
    }

    internal static PsionicCastOptions Choose(UnitUseAbility command) =>
        Queued.TryGetValue(command, out var frozen) ? frozen.Choice
        : confirming != null && ReferenceEquals(command.Ability, confirming.Ability) ? confirming.Choice
        : PsionicAbilityAdapter.SelectedChoice(command.Ability);

    internal static bool ValidateCommand(UnitUseAbility command, ManifestPlan plan, AbilityExecutionContext context = null) {
        if (plan.Power.Id==Barrage) {
            if (!Queued.TryGetValue(command,out var aim) || aim.Choice!=plan.Options
                || aim.Points?.Length!=3 || !PsionL6Offense.ValidBarragePoints(plan,command.Executor,aim.Points)) return false;
            if(context!=null)Deliveries.Add(context,aim);
            return true;
        }
        if (!NeedsPicker(plan.Power.Id) || plan.Power.Id==PsionL5.Temporal && plan.Cost==plan.Power.BaseCost) return true;
        if (!Queued.TryGetValue(command, out var held) || held.Choice != plan.Options
            || !held.Picks.Contains(command.Target?.Unit)
            || (plan.Power.Id==PsionL4Choices.Twist && (!held.Landing.HasValue
                || !PsionL4Backfill.Landing(plan,command.Executor,held.Picks[0],held.Landing.Value,out _)))
            || !Validate(plan, command.Executor, held.Picks, true)) return false;
        if (context != null) Deliveries.Add(context, held);
        return true;
    }

    private static bool SameArea(UnitEntityData caster, UnitEntityData target) =>
        target != null && target.IsInGame && !target.DestroyMark && !target.Destroyed
        && !target.State.IsDead && target.View != null && caster.HoldingState == target.HoldingState;

    private static bool Within(UnitEntityData first, UnitEntityData second, int feet) =>
        Vector3.SqrMagnitude(first.Position - second.Position) <= feet.Feet().Meters * feet.Feet().Meters + .001f;

    internal static bool Validate(ManifestPlan plan, UnitEntityData caster, IReadOnlyList<UnitEntityData> units, bool final) {
        if (caster == null || Game.Instance?.CurrentlyLoadedArea == null || units.Count == 0 || units.Distinct().Count() != units.Count) return false;
        string id = plan.Power.Id;
        int extra = plan.Cost - plan.Power.BaseCost;
        int count = PsionL2Choices.TargetCount(id, extra, plan.MenuOption);
        if (!Variable(id) && (units.Count > count || (final && units.Count != count))) return false;
        int ml = plan.Source.ManifesterLevel;
        int range = id == PsionL2Choices.Mental ? PsionL2Choices.MentalRadius(plan.MenuOption)
            : id==PsionL5.Temporal ? 30 : id is PsionL2Choices.Concussion or PsionL4Choices.Dominate ? 100 + 10 * ml : 25 + 5 * (ml / 2);
        if (units.Any(u => !SameArea(caster, u) || !Within(caster, u, range)
            || (u != caster && !GameHelper.CheckLOS(caster, u)))) return false;
        if (id==MassHop && units.Any(u=>(u!=caster && !caster.IsAlly(u)) || !PsionL3TimeHop.Allows(u,int.MaxValue-(int)Size.Medium))) return false;
        if (id==MassHop && final && !Game.Instance.State.Units.Any(u=>u.IsInGame && !u.Suppressed &&
            !u.State.IsDead && u.IsPlayerFaction && u.IsDirectlyControllable && !units.Contains(u))) return false;
        if (id==Banish && !PsionL6Support.ValidBanishmentTargets(plan,caster,units,final)) return false;
        if (id==PsionL5Current.Id && (units.Any(u=>!PsionL5Current.Valid(caster,u,ml))
            || units.Skip(1).Any(u=>!Within(units[0],u,15) || !units[0].HasLOS(u)))) return false;
        if (id==PsionL5.Temporal && units.Any(u=>extra==0 ? u!=caster : u==caster || !caster.IsAlly(u))) return false;
        if (id == PsionL3Choices.TimeHop && units.Any(u => !PsionL3TimeHop.Allows(u, extra / 2 - plan.MenuOption))) return false;
        if(id==PsionL4Choices.Twist && units.Any(u=>!PsionL4Backfill.Twistable(caster,u,plan.MenuOption))) return false;
        if(id==PsionL4Choices.Dominate) {
            if(units.Any(u=>!PsionL4Control.Dominatable(caster,u,plan.MenuOption%3))) return false;
            if(final && units.Count>1 && units.Any(u=>!units.Any(v=>u!=v&&Within(u,v,15)))) return false;
        }
        if (id == PsionL2Choices.Concussion) {
            for (int i = 0; i < units.Count; i++) {
                if (units[i] != caster && UnitPartConcealment.Calculate(caster, units[i], false) == Concealment.Total) return false;
                for (int j = i + 1; j < units.Count; j++) if (!Within(units[i], units[j], 15)) return false;
            }
        } else if ((id is PsionL2Choices.Pain or PsionL3Choices.TimeHop) && final && units.Count > 1) {
            // Connected 15-ft graph, not clique. Pick neighbors in any order.
            var indices = new HashSet<int> { 0 };
            bool expanded;
            do {
                expanded = false;
                for (int i = 1; i < units.Count; i++)
                    if (!indices.Contains(i) && indices.Any(j => Within(units[i], units[j], 15))) {
                        indices.Add(i);
                        expanded = true;
                    }
            } while (expanded);
            if (indices.Count != units.Count) return false;
        } else if (id == PsionL2Choices.Swap) {
            if (units.Any(u => u != caster && !caster.IsAlly(u))) return false;
            if (units.Count == 2 && !PsionL2Utility.ValidateSwap(caster, units[0], units[1], plan)) return false;
        }
        return true;
    }

    private static void Say(string en, string zh) =>
        EventBus.RaiseEvent<IWarningNotificationUIHandler>(h => h.HandleWarning(PsionClass.Text(en, zh), false));

    [HarmonyPatch(typeof(ClickWithSelectedAbilityHandler), nameof(ClickWithSelectedAbilityHandler.OnClick))]
    private static class SelectTargets {
        private static bool Prefix(ClickWithSelectedAbilityHandler __instance, ref GameObject __0, ref Vector3 __1, int __2, bool __3,
            ref bool __result, out bool __state) {
            __state = false;
            var a = __instance.SelectedAbility;
            string id = PsionicAbilityAdapter.Mark(a)?.PowerId;
            if (!NeedsPicker(id) || __3 || __2 != 0) return true;
            var caster = a.Caster?.Unit;
            var target = __0 != null ? __0.GetComponentInParent<UnitEntityView>()?.EntityData : null;
            if (target == null && id is not (PsionL4Choices.Twist or Barrage)) { __result = true; return false; }
            var choice = PsionicAbilityAdapter.SelectedChoice(a);
            var area = Game.Instance.CurrentlyLoadedArea;
            if (pick == null || !ReferenceEquals(pick.Ability, a) || !ReferenceEquals(pick.Area, area))
                pick = new Draft(a, area, choice, new List<UnitEntityData>(),new List<Vector3>());
            else if (pick.Choice != choice) {
                pick = null;
                Say("Augmentation changed. Select targets again.", "增幅已变，请重新选择目标。");
                __result = true;
                return false;
            }
            if (!PsionicAbilityAdapter.TryPlan(a, out var plan, pick.Choice)
                || (caster.Get<UnitPartPsionicPool>()?.Available ?? 0) < plan.TotalCost) {
                pick = null;
                Say("Not enough PP or ML. No points spent.", "PP 或 ML 不足，未扣 PP。");
                __result = true;
                return false;
            }
            if(id==Barrage) {
                Vector3 point=target?.Position??__1;
                var proposedPoints=pick.Points.Append(point).ToArray();
                if(!a.CanTarget(new TargetWrapper(point)) || !PsionL6Offense.ValidBarragePoints(plan,caster,proposedPoints)) {
                    Say("That burst center is out of range or obstructed.","Invalid burst center.");
                    __result=true;return false;
                }
                if(proposedPoints.Length<3) {
                    pick.Points.Add(point);
                    Say($"Selected {proposedPoints.Length}/3 burst centers. Esc clears.",$"Burst centers: {proposedPoints.Length}/3");
                    __result=true;return false;
                }
                confirming=new Frozen(a,choice,Array.Empty<UnitEntityData>(),Points:proposedPoints);
                pick=null; __0=null; __1=point; __state=true; return true;
            }
            if(id==PsionL4Choices.Twist) {
                __result=true;
                if(pick.Picks.Count==0){
                    if(target==null||!a.CanTarget(new TargetWrapper(target))||!Validate(plan,caster,new[]{target},false)){
                        Say("Select a legal creature first.","先选择可受次元扭曲影响的生物。");return false;
                    }
                    pick.Picks.Add(target);
                    Say("Select a destination for this creature.","为这个生物选择落点。");
                    return false;
                }
                var victim=pick.Picks[0];
                var desired=target?.Position??__1;
                if(!Validate(plan,caster,pick.Picks,true)||!PsionL4Backfill.Landing(plan,caster,victim,desired,out _)){
                    Say("Invalid destination or target. No points spent.","落点或目标不合法，未扣 PP。");return false;
                }
                confirming=new Frozen(a,choice,new[]{victim},desired);
                pick=null;
                __0=victim.View.gameObject;
                __1=victim.Position;
                __state=true;
                return true;
            }
            bool variable = Variable(id);
            bool repeated = pick.Picks.Contains(target);
            if (repeated && !variable) {
                pick.Picks.Remove(target);
                Say($"Target removed ({pick.Picks.Count}).", $"已取消这个目标（目前 {pick.Picks.Count} 个）。");
                __result = true;
                return false;
            }
            var proposed = repeated ? pick.Picks.ToArray() : pick.Picks.Append(target).ToArray();
            int need = PsionL2Choices.TargetCount(id, choice.Extra, choice.MenuOption);
            bool finish = variable ? repeated : proposed.Length == need;
            if (!a.CanTarget(new TargetWrapper(target)) || !Validate(plan, caster, proposed, finish)) {
                Say("Invalid target or target spacing. No points spent.", "目标、距离或落点不合规，未扣 PP。");
                __result = true;
                return false;
            }
            if (!finish) {
                pick.Picks.Add(target);
                if (variable) Say($"Selected {proposed.Length}. Click a selected unit again to cast.",
                    $"已选 {proposed.Length} 个。继续点其他单位，或再次点击已选单位确认显能。");
                else Say($"Selected {proposed.Length}/{need}.", $"已选 {proposed.Length}/{need}，请继续点选。");
                __result = true;
                return false;
            }
            confirming = new Frozen(a, choice, proposed);
            pick = null;
            __state = true;
            return true; // native creates and queues exactly one UnitUseAbility
        }

        private static Exception Finalizer(bool __state, Exception __exception) {
            if (__state) confirming = null;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(ClickWithSelectedAbilityHandler), "CreateCommand")]
    private static class FreezeOnQueue {
        private static void Postfix(AbilityData __0, UnitCommand __result) {
            if (confirming != null && ReferenceEquals(__0, confirming.Ability) && __result is UnitUseAbility command)
                Queued.Add(command, confirming);
        }
    }

    [HarmonyPatch(typeof(ClickWithSelectedAbilityHandler), nameof(ClickWithSelectedAbilityHandler.DropAbility))]
    private static class CancelPick {
        private static void Prefix() => pick = null;
    }
}
