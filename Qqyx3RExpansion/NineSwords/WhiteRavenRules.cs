using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Controllers.Units;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal static class WhiteRavenRules {
    private sealed class Mark {
        internal TurnController Turn;
        internal float Time;
        internal bool Used;
    }
    private static readonly ConditionalWeakTable<UnitEntityData,Mark> LastUse = new();
    private static readonly ConditionalWeakTable<RuleAttackWithWeapon,Strike> Strikes = new();


    private static readonly ConditionalWeakTable<RuleSavingThrow,object> Saves = new();

    internal static float Ft(float feet) => feet * .3048f;
    internal static bool Near(UnitEntityData a, UnitEntityData b, float feet) =>
        a!=null && b?.IsInGame==true && a.DistanceTo(b)<=Ft(feet);
    internal static IEnumerable<UnitEntityData> Friends(UnitEntityData u,float feet) =>
        (Game.Instance?.State?.Units?.AsEnumerable() ?? Enumerable.Empty<UnitEntityData>())
        .Where(a=>a.IsInGame && a.IsInCombat && !a.State.IsDead && (a==u || u.IsAlly(a)) && Near(u,a,feet));
    internal static bool Has(UnitEntityData u,BlueprintBuff b) => b!=null && u?.Buffs.HasFact(b)==true;
    internal static void Remove(UnitEntityData u,BlueprintBuff b) {
        if(u==null || b==null) return;
        foreach(var f in u.Buffs.Enumerable.Where(x=>x.Blueprint==b).ToArray())f.Remove();
    }
    internal static void Buff(UnitEntityData u, BlueprintBuff b, UnitEntityData caster, int rounds) {
        if(u==null || b==null)return;
        if (rounds >= 0 && (b==WhiteRaven.DenyAoo || b==WhiteRaven.Stun) &&
            u.Buffs.GetBuff(b) is {} existing && existing.TimeLeft>=TimeSpan.FromSeconds(rounds*6))return;
        Remove(u,b);
        u.Buffs.AddBuff(b,caster,rounds<0 ? (TimeSpan?)null : TimeSpan.FromSeconds(rounds*6));
    }
    internal static Kingmaker.EntitySystem.EntityFact Fact(UnitEntityData u) =>
        u?.Descriptor.Progression.Features.GetFact(Warblade.Aptitude) ?? u?.Descriptor.Progression.Features.GetFact(MartialClasses.CrusaderProficiency);
    internal static bool RecoveryTurn(UnitEntityData u) =>
        u?.IsInCombat==true && (!WhiteRaven.IsTb ||
            Game.Instance?.TurnBasedCombatController?.CurrentTurn is {} turn &&
            Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(turn) &&
            (turn.Rider==u || turn.Mount==u) && (turn.IsActing || turn.CanEndTurn()));
    internal static bool CanRecover(UnitEntityData u) =>
        !LastUse.TryGetValue(u,out var m) || !m.Used || (WhiteRaven.IsTb ?
            m.Turn!=Game.Instance?.TurnBasedCombatController?.CurrentTurn : m.Turn!=null || UnityEngine.Time.time-m.Time>=6f);
    internal static bool RecoveryLocked(UnitEntityData u,MartialTrack track) =>
        track==MartialTrack.Warblade && Has(u,WhiteRaven.RecoveryLock);
    internal static void MarkUse(UnitEntityData u,MartialTrack track) {
        if(track!=MartialTrack.Warblade)return;
        var m=LastUse.GetOrCreateValue(u);
        m.Used=true;
        m.Turn=WhiteRaven.IsTb?Qqyx3RExpansion.Reactions.ReactionRuntime.ImmediateContext(u):null;
        m.Time=UnityEngine.Time.time;
    }
    internal static void ClearEncounter(UnitEntityData unit) {
        DevotedSpiritRemaining.ClearAuraRound(unit);
        LastUse.Remove(unit);NineSwordsImmediate.Clear(unit);Remove(unit,WhiteRaven.Covered);Remove(unit,WhiteRaven.FlatFooted);
        Remove(unit,WhiteRaven.RecoveryWindow);Remove(unit,WhiteRaven.RecoveryLock);
    }

    internal static bool Switch(UnitEntityData u,WhiteRavenMove move, MartialTrack track=MartialTrack.Warblade) {
        if (move?.Stance!=true || !WhiteRaven.Legal(u,new MartialMoveSource(track,move.Key))) return false;
        var part=u.Get<WhiteRavenPart>();
        if (Has(u,move.Buff)) {
            if(part.StanceSource(move.Key)==track){Remove(u,move.Buff);part.ClearStanceSource(move.Key);}
            else part.StanceSource(move.Key,track);
            MarkUse(u,track);return true;
        }
        MakeRoomForStance(u,part);
        Buff(u,move.Buff,u,-1);part.StanceSource(move.Key,track);MarkUse(u,track);return true;
    }

    internal static void MakeRoomForStance(UnitEntityData u,WhiteRavenPart part) {
        var active=WhiteRaven.Moves.Where(m=>m.Stance && Has(u,m.Buff)).ToArray();
        foreach(var old in active.Take(Math.Max(0,active.Length-Warblade.ActiveStanceLimit(u)+1))) {
            Remove(u,old.Buff);part.ClearStanceSource(old.Key);
        }
    }

    internal static void Use(UnitEntityData unit,MartialMoveSource source,Kingmaker.Utility.TargetWrapper wrapper,MechanicsContext ctx) {
        var key=source.MoveId;
        if (!WhiteRaven.Legal(unit,source))return;
        var part=unit.Get<WhiteRavenPart>();
        if(key=="recoverOne"){part.RecoverSwordsage();return;}
        if(key=="recover"){Buff(unit,WhiteRaven.RecoveryWindow,unit,1);Buff(unit,WhiteRaven.RecoveryLock,unit,1);return;}
        if(key=="finish"){part.Recover();Remove(unit,WhiteRaven.RecoveryWindow);return;}
        var move=WhiteRaven.Find(key);
        if(move.Toggle) {
            bool enabled=part.ToggleReaction(source);
            if(enabled) Buff(unit,move.Buff,unit,-1); else Remove(unit,move.Buff);
            return;
        }
        if(move.Stance){if(Switch(unit,move,source.Track))NineSwordsContent.Execute(unit,key,wrapper,ctx);return;}
        if(!CanResolveManeuver(unit,key,wrapper) || !part.Commit(source, () => true))return;
        ResolvePaidManeuver(unit,key,wrapper,ctx,source.Track);
    }

    internal static bool CanResolveManeuver(UnitEntityData unit,string key,Kingmaker.Utility.TargetWrapper wrapper) {
        if(unit==null || !NineSwordsContent.Target(unit,key,wrapper))return false;
        var target=wrapper?.Unit;
        if(key=="flank" && !Flanks(unit,target))return false;
        var weapon=unit.Body.PrimaryHand.Weapon ?? unit.Body.EmptyHandWeapon;
        return NineSwordsContent.HasRule(key) || key is "cover" or "order" ||
            (target?.IsInGame==true && !target.State.IsDead && unit.IsEnemy(target) && weapon?.Blueprint.IsMelee==true);
    }

    // Used by ordinary career activation and equipment/feat sources after their own spend validation.
    internal static void ResolvePaidManeuver(UnitEntityData unit,string key,Kingmaker.Utility.TargetWrapper wrapper,MechanicsContext ctx,MartialTrack? career=null) {
        var move=WhiteRaven.Find(key);
        var target=wrapper?.Unit;
        var weapon=unit.Body.PrimaryHand.Weapon ?? unit.Body.EmptyHandWeapon;
        if(career.HasValue)MarkUse(unit,career.Value);
        if(NineSwordsContent.Execute(unit,key,wrapper,ctx))return;
        if(key=="cover"){Buff(unit,move.Buff,unit,3);return;}
        if(key=="order"){WhiteRavenResponse.StartMovement(unit);return;}
        var attack=new RuleAttackWithWeapon(unit,target,weapon,0);
        Strikes.Add(attack,new Strike(key));
        Rulebook.Trigger(attack);
    }

    internal static bool Threatens(UnitEntityData u,UnitEntityData target) =>
        u!=null && target!=null && u.State.CanAct && u.IsEnemy(target) && target.CombatState.EngagedBy.Contains(u);
    internal static bool Flanks(UnitEntityData u,UnitEntityData target) =>
        Threatens(u,target) && target.CombatState.IsFlanked;
    internal static int AuraRank(UnitEntityData u,string stance) => MartialSourceDispatch.Initiator(u,u.Get<WhiteRavenPart>()?.StanceSource(stance) ?? MartialTrack.Warblade);
    private sealed record Strike(string Key);
    // Only the attack produced by this maneuver is tagged. Linked ally attacks and AoOs aren't.
    internal static string StrikeSchool(RuleAttackWithWeapon attack) =>
        attack!=null && Strikes.TryGetValue(attack,out _) ? "白鸦" : null;
    private static bool IsOwnWeaponDamage(RulePrepareDamage e, RuleAttackWithWeapon attack) =>
        attack!=null && !attack.SkipMainDamage && attack.Weapon!=null &&
        e.ParentRule.Reason?.Rule==attack && e.DamageBundle.Weapon==attack.Weapon && e.ParentRule.AttackRoll?.IsHit==true;

    [HarmonyPatch(typeof(UnitAttack),"TriggerAttackRule")]
    private static class OrdinaryAttack {
        [ThreadStatic] internal static UnitEntityData Scope;
        static void Prefix(UnitAttack __instance,out UnitEntityData __state) {
            __state=Scope; Scope=__instance.Executor;
        }
        static Exception Finalizer(Exception __exception,UnitEntityData __state) { Scope=__state;return __exception; }
    }

    [HarmonyPatch(typeof(RuleAttackWithWeapon),nameof(RuleAttackWithWeapon.OnTrigger))]
    private static class Hits {
        static void Postfix(RuleAttackWithWeapon __instance) {
            if(!WhiteRaven.Available)return;
            var a=__instance;var u=a.Initiator;var target=a.Target;
            if(a.Weapon?.Blueprint.IsMelee!=true || a.AttackRoll?.IsFake!=false)return;
            if(OrdinaryAttack.Scope==u && !a.IsCharge && !a.ExtraAttack && !a.IsAttackOfOpportunity && !Strikes.TryGetValue(a,out _) &&
                MartialCareerRecovery.IsOwnedBy(u,MartialTrack.Warblade) && Has(u,WhiteRaven.RecoveryWindow)){ u.Get<WhiteRavenPart>()?.Recover();Remove(u,WhiteRaven.RecoveryWindow); }
            if(!a.AttackRoll.IsHit)return;
            if(Has(u,WhiteRaven.Find("cover").Buff) && !Has(target,WhiteRaven.Covered)) {
                Buff(target,WhiteRaven.Covered,u,-1);
                Buff(target,WhiteRaven.DenyAoo,u,3);
            }
            if(!Strikes.TryGetValue(a,out var tag))return;
            switch(tag.Key) {
                case "lead": Buff(target,WhiteRaven.Led,u,1);break;
                case "douse": Buff(target,WhiteRaven.DenyAoo,u,1);break;
                case "strike": Buff(target,WhiteRaven.FlatFooted,u,WhiteRaven.IsTb?-1:1);break;
                case "hammer": if(!target.State.IsDead)Buff(target,WhiteRaven.Stun,u,1);break;
                case "tactical": WhiteRavenResponse.StartTactical(u,target);break;
                case "flank":
                case "swarmHit":
                    if(target.State.IsDead)break;
                    var allies=WhiteRavenResponse.Order(Friends(u,120).Where(x=>x!=u &&
                        (tag.Key=="flank"?Flanks(x,target):Threatens(x,target))));
                    foreach(var ally in allies) {
                        if(target.State.IsDead) break;
                        var weapon=ally.Body.PrimaryHand.Weapon ?? ally.Body.EmptyHandWeapon;
                        if(weapon?.Blueprint.IsMelee==true)
                            Rulebook.Trigger(new RuleAttackWithWeapon(ally,target,weapon,0){ExtraAttack=true});
                    }
                    break;
            }
        }
    }

    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class Damage {
        static void Prefix(RulePrepareDamage __instance) {
            if(!WhiteRaven.Available)return;
            var roll=__instance.ParentRule.AttackRoll;
            var attack=roll?.RuleAttackWithWeapon;
            if(!IsOwnWeaponDamage(__instance,attack))return;
            var u=__instance.Initiator;var target=__instance.Target;
            var main=__instance.DamageBundle.FirstOrDefault();
            if(main==null)return;
            int dice=Strikes.TryGetValue(attack,out var tag)?tag.Key=="strike"?4:tag.Key=="hammer"?6:tag.Key=="tactical"?2:0:0;
            int flat=WhiteRavenChargeHooks.BonusDamage(attack);
            if(dice>0 || flat>0) __instance.Add(main.CreateTypeDescription().CreateDamage(new DiceFormula(dice,DiceType.D6),flat));
            var fact=Fact(u);
            if(Has(u,WhiteRaven.Roar) && (u.Buffs.GetBuff(WhiteRaven.Roar) as Kingmaker.EntitySystem.EntityFact ?? fact) is { } roar)
                main.AddModifier(new Modifier(5,roar,ModifierDescriptor.Morale));
            if(attack.IsCharge && attack.Weapon.Blueprint.IsMelee) {
                var source=Friends(u,60).Where(x=>Has(x,WhiteRaven.Find("chargeAura").Buff))
                    .OrderByDescending(x=>AuraRank(x,"chargeAura")).FirstOrDefault();
                if(source!=null && Fact(source) is {} f) main.AddModifier(new Modifier(AuraRank(source,"chargeAura"),f,ModifierDescriptor.UntypedStackable));
            }
            if(attack.Weapon.Blueprint.IsMelee && Flanks(u,target)) {
                var source=target.CombatState.EngagedBy.Where(x=>(x==u || x.IsAlly(u)) && Has(x,WhiteRaven.Find("wolf").Buff))
                    .OrderByDescending(x=>AuraRank(x,"wolf")).FirstOrDefault();
                if(source!=null && Fact(source) is {} f) main.AddModifier(new Modifier(AuraRank(source,"wolf")/2,f,ModifierDescriptor.UntypedStackable));
            }
        }
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus),nameof(RuleCalculateAttackBonus.OnTrigger))]
    private static class Attack {
        static void Prefix(RuleCalculateAttackBonus __instance) {
            if(!WhiteRaven.Available)return;
            var u=__instance.Initiator;var t=__instance.Target;
            if (t?.Buffs.GetBuff(WhiteRaven.Led)?.Context?.MaybeCaster is {} src && u!=src && u.IsAlly(src) && Fact(src) is {} leader)
                __instance.AddModifier(4,leader,ModifierDescriptor.Morale);
            var swarm=Friends(u,60).FirstOrDefault(x=>x!=u && Has(x,WhiteRaven.Find("swarm").Buff) &&
                x.DistanceTo(t)<=x.Corpulence+t.Corpulence+Ft(5));
            if(swarm!=null && Fact(swarm) is {} sf) __instance.AddModifier(5,sf,ModifierDescriptor.UntypedStackable);
            if(Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll roll && WhiteRavenChargeHooks.BonusAttack(roll.RuleAttackWithWeapon) is >0 and var b &&
                WhiteRavenChargeHooks.Source(roll.RuleAttackWithWeapon) is {} chargeSource && Fact(chargeSource) is {} cf)
                __instance.AddModifier(b,cf,ModifierDescriptor.UntypedStackable);
        }
    }
    [HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
    private static class Will {
        static void Prefix(RuleSavingThrow __instance) {
            if(!WhiteRaven.Available || __instance.Type!=SavingThrowType.Will || Saves.TryGetValue(__instance,out _))return;
            var src=Friends(__instance.Initiator,60).FirstOrDefault(x=>x!=__instance.Initiator && Has(x,WhiteRaven.Find("voice").Buff));
            if(src==null || Fact(src) is not {} fact)return;
            var descriptors=__instance.Reason?.Ability?.Blueprint?.SpellDescriptor ?? 0;
            __instance.AddModifier((descriptors & SpellDescriptor.Fear)!=0?4:2,fact,ModifierDescriptor.Morale);
            Saves.Add(__instance,new object());
        }
    }
    // One death spends one source even if both careers prepared it.
    // Preserve the existing Warblade trigger first; Crusader must have dealt the maneuver this round.
    private static MartialMoveSource? LegalRoar(UnitEntityData unit) {
        var move=WhiteRaven.Find("roar");
        var wb=new MartialMoveSource(MartialTrack.Warblade,"roar");
        if(move?.Supports(wb.Track)==true && WhiteRaven.Legal(unit,wb))return wb;
        var crusader=new MartialMoveSource(MartialTrack.Crusader,"roar");
        return move?.Supports(crusader.Track)==true && WhiteRaven.Legal(unit,crusader)?crusader:null;
    }
    // Native damage and the next life tick are separate. A weak, single-use
    // candidate is earned only by crossing the native damage death boundary.
    // LastHandledDamage alone is unsafe: it also remembers previews and old hits.
    private sealed class RoarKillCandidate {
        internal UnitEntityData Killer;
        internal int Damage;
        internal int NonLethalDamage;
        internal MartialMoveSource Source;
    }
    private static readonly ConditionalWeakTable<UnitEntityData,RoarKillCandidate> PendingRoarKills = new();

    private static bool HasIndependentDeathCause(UnitEntityData target) {
        var state=target.State;
        var negativeLevels=target.Get<UnitPartNegativeLevels>()?.Count ?? 0;
        return state.MarkedForDeath || state.ForceKill || state.HasCondition(UnitCondition.Petrified) ||
            (negativeLevels>0 && negativeLevels>=target.Descriptor.Progression.CharacterLevel);
    }
    private static bool AtDamageDeathBoundary(UnitEntityData target) {
        var state=target.State;
        if(state.IsRegenerating || state.Features.Infallible)return false;
        int hp=target.Stats.HitPoints;
        int threshold=hp+target.Stats.Constitution*(state.Features.MythicHardToKill?2:1);
        if(target.Damage>=threshold)return true;
        bool canFallUnconscious=state.Features.AllowDyingCondition;
        if(canFallUnconscious && target.IsPet)
            canFallUnconscious=target.Master?.State.Features.AllowDyingCondition is {} flag && flag;
        return !canFallUnconscious && target.Damage+target.DamageNonLethal>=hp;
    }
    [HarmonyPatch(typeof(RuleDealDamage),nameof(RuleDealDamage.OnTrigger))]
    private static class RoarDamage {
        static void Prefix(RuleDealDamage __instance,out int? __state) {
            __state=null;
            var target=__instance.Target;
            if(!WhiteRaven.Available || __instance.IsFake || target?.State.IsDead!=false ||
                HasIndependentDeathCause(target))return;
            if(PendingRoarKills.TryGetValue(target,out var pending) &&
                pending.Damage==target.Damage && pending.NonLethalDamage==target.DamageNonLethal &&
                AtDamageDeathBoundary(target)) {
                // Extra damage before the engine ticks does not steal the lethal hit.
                __state=target.Damage;
                return;
            }
            PendingRoarKills.Remove(target);
            if(!AtDamageDeathBoundary(target) && __instance.Initiator?.IsEnemy(target)==true &&
                LegalRoar(__instance.Initiator)!=null)__state=target.Damage;
        }
        static void Postfix(RuleDealDamage __instance,int? __state) {
            var target=__instance.Target;
            if(__state==null || target.Damage<=__state.Value || target.State.IsDead ||
                !ReferenceEquals(target.LastHandledDamage,__instance) || !AtDamageDeathBoundary(target))return;
            if(PendingRoarKills.TryGetValue(target,out var pending)) {
                pending.Damage=target.Damage;
                pending.NonLethalDamage=target.DamageNonLethal;
                return;
            }
            PendingRoarKills.Add(target,new RoarKillCandidate {
                Killer=__instance.Initiator,Damage=target.Damage,NonLethalDamage=target.DamageNonLethal
            });
        }
    }
    [HarmonyPatch(typeof(UnitLifeController),nameof(UnitLifeController.ForceTickOnUnit))]
    private static class RoarDeath {
        static void Prefix(UnitEntityData unit,out RoarKillCandidate __state) {
            __state=null;
            if(!PendingRoarKills.TryGetValue(unit,out var pending))return;
            PendingRoarKills.Remove(unit); // Even prevention, knockouts, and script kills invalidate the hit.
            if(!unit.State.IsDead && !HasIndependentDeathCause(unit) && AtDamageDeathBoundary(unit) &&
                unit.Damage==pending.Damage && unit.DamageNonLethal==pending.NonLethalDamage &&
                pending.Killer.IsEnemy(unit) && LegalRoar(pending.Killer) is {} source) {
                pending.Source=source;
                __state=pending;
            }
        }
        static void Postfix(UnitEntityData unit,RoarKillCandidate __state) {
            if(__state==null || !unit.State.IsDead || !WhiteRaven.Available)return;
            var killer=__state.Killer;
            if(killer.Get<WhiteRavenPart>()?.Commit(__state.Source,()=>true)!=true)return;
            MarkUse(killer,__state.Source.Track);
            foreach(var ally in Friends(killer,60)) Buff(ally,WhiteRaven.Roar,killer,1);
        }
    }
    private static readonly ConditionalWeakTable<TurnController,object> PreparedRecoveryTurns = new();
    private static void PrepareRecovery(UnitEntityData u,TurnController turn) {
        if(u==null)return;
        if(LastUse.TryGetValue(u,out var mark) && !ReferenceEquals(mark.Turn,turn))LastUse.Remove(u);
        Remove(u,WhiteRaven.RecoveryWindow);
        Remove(u,WhiteRaven.RecoveryLock);
    }
    [HarmonyPatch(typeof(TurnController),nameof(TurnController.Prepare))]
    private static class Round {
        static void Postfix(TurnController __instance,bool __runOriginal) {
            if(!__runOriginal)return;
            if(!WhiteRaven.Available || !Qqyx3RExpansion.Psionics.PsionAzataTimeActions.IsNormalTurn(__instance))return;
            Remove(__instance.Rider,WhiteRaven.FlatFooted);
            // Vanilla constructs a new controller per normal turn; the same controller
            // can be prepared again after a move-only transition. Do not reopen recovery
            // or clear its lock on that second Prepare.
            if(!ReferenceEquals(Game.Instance?.TurnBasedCombatController?.CurrentTurn,__instance))return;
            if(PreparedRecoveryTurns.TryGetValue(__instance,out _))return;
            PreparedRecoveryTurns.Add(__instance,new object());
            PrepareRecovery(__instance.Rider,__instance);
            PrepareRecovery(__instance.Mount,__instance);
        }
    }
}
