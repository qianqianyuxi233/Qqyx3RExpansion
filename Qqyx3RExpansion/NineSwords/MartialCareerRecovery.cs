using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialCareerRecovery {
    internal static BlueprintFeature WarbladeRecovery, SwordsageRecovery, CrusaderRecovery;
    private static readonly BlueprintGuid LegacySwordsageProficiency=BlueprintGuid.Parse(NineSwordsContent.Id("career.prof.Swordsage"));
    private sealed record LegacySlots(UnitEntityData Unit,(int Index, MechanicActionBarSlot Before)[] Slots);
    private static readonly ConditionalWeakTable<UnitEntityData,LegacySlots> LegacySwordsageSlots = new();

    internal static BlueprintFeature Configure(MartialTrack track) {
        var config = FeatureConfigurator.New("Qqyx" + track + "RecoveryFeature", NineSwordsContent.Id("career.recovery." + track))
            .SetIsClassFeature(true).SkipAddToSelections();
        const string key = "career.recovery.";
        switch(track) {
            case MartialTrack.Warblade:
                WhiteRaven.ConfigureWarbladeRecovery();
                return WarbladeRecovery = config.SetDisplayName(WhiteRaven.L(key + track, "收招与整备"))
                    .SetDescription(WhiteRaven.L(key + track + ".desc", "战斗中可以迅捷收招，再用一次普通近战攻击或标准动作「整备」恢复所有已消耗的军道之剑招式。收招与军道之剑出招、切换其步法不能发生在同一轮；不影响其他职业。"))
                    .SetIcon(NineSwordsArt.Get("recover")).AddComponent(Grants(WhiteRaven.Recover, WhiteRaven.FinishRecovery)).Configure();
            case MartialTrack.Swordsage:
                return SwordsageRecovery = config.SetDisplayName(WhiteRaven.L(key + track, "回息武技"))
                    .SetDescription(WhiteRaven.L(key + track + ".desc", "战斗中花费整轮动作，恢复一项已消耗的贤者之剑招式。只有一项时可直接使用，多项时在贤者的准备页指定。"))
                    .SetIcon(NineSwordsArt.Get("swordsageRecovery")).AddComponent(Grants(WhiteRaven.ConfigureSwordsageRecovery())).Configure();
            default:
                return CrusaderRecovery = config.SetDisplayName(WhiteRaven.L(key + track, "天诛授招"))
                    .SetDescription(WhiteRaven.L(key + track + ".desc", "回合制战斗开始时随机授予部分已准备的天诛之剑招式；自己的正常回合结束时再授予一招。全部授予后，于下一次正常回合结束时自动恢复并重新授予。此职业能力没有主动按钮。"))
                    .SetIcon(NineSwordsArt.Badge("career.crusader")).Configure();
        }
    }

    private static MartialCareerRecoveryFacts Grants(params BlueprintAbility[] actions) => new() {
        m_Facts = actions.Select(a => a.ToReference<BlueprintUnitFactReference>()).ToArray()
    };

    internal static BlueprintFeature Feature(MartialTrack track) => track switch {
        MartialTrack.Warblade => WarbladeRecovery,
        MartialTrack.Swordsage => SwordsageRecovery,
        MartialTrack.Crusader => CrusaderRecovery,
        _ => null
    };
    internal static bool IsOwnedBy(UnitEntityData u, MartialTrack track) =>
        MartialSourceDispatch.ClassLevel(u,track)>0 && Feature(track) is {} f && u.Descriptor.HasFact(f);

    // Existing saves predate the visible progression entry. Migrate only the
    // three features, independently of the optional UI.
    internal static void Reconcile(UnitEntityData u) {
        if(u?.Descriptor?.Progression == null || !WhiteRaven.Available)return;
        foreach(MartialTrack track in Enum.GetValues(typeof(MartialTrack))) {
            var abilityFeature=Feature(track);
            var career=MartialClasses.Get(track);
            if(abilityFeature==null || career==null)continue;
            var p=u.Descriptor.Progression;
            if(p.GetClassLevel(career)>0) {
                if(!p.Features.HasFact(abilityFeature)) {
                    p.Features.AddFeature(abilityFeature).SetSource(career.Progression,1);
                    if(track==MartialTrack.Swordsage)RebindLegacySwordsageSlots(u);
                }
                continue;
            }
            // Stale abilities from an older respec must not remain in another
            // career's native list. Normal removal already handles new saves.
            if(p.Features.GetFact(abilityFeature) is {} stale)p.Features.RemoveFact(stale);
            foreach(var action in track switch {
                MartialTrack.Warblade=>new[] { WhiteRaven.Recover, WhiteRaven.FinishRecovery },
                MartialTrack.Swordsage=>new[] { WhiteRaven.SwordsageRecovery },
                _=>Array.Empty<BlueprintAbility>()
            }) {
                if(action!=null && u.Descriptor.Abilities.GetAbility(action) is {} old) {
                    u.UISettings?.RemoveSlot(old.Data);
                    u.Descriptor.RemoveFact(old);
                }
            }
        }
    }

    // V14 owned the ability through the class proficiency's native AddFacts.
    // The native fixup removes the child and immediately empties its hotbar slots.
    // Observe only this one feature's migration, and keep weak/one-use UI state.
    [HarmonyPatch(typeof(EntityFact),nameof(EntityFact.ApplyPostLoadFixes))]
    private static class LegacySwordsageHotbar {
        static void Prefix(EntityFact __instance,out LegacySlots __state) {
            __state=null;
            if(!WhiteRaven.Available || __instance is not Feature f || f.Blueprint?.AssetGuid!=LegacySwordsageProficiency ||
                MartialClasses.Swordsage is not {} career || SwordsageRecovery is not {} grant ||
                WhiteRaven.SwordsageRecovery is not {} bp || f.Owner?.Unit is not {} u ||
                u.Descriptor.Progression.GetClassLevel(career)<1 || u.Descriptor.HasFact(grant) ||
                u.UISettings?.m_Slots is not {} slots || u.Descriptor.Abilities.GetAbility(bp) is not {} old)return;
            var affected=new List<(int,MechanicActionBarSlot)>();
            for(int i=0;i<slots.Length;i++)
                if(slots[i] is MechanicActionBarSlotAbility slot && ReferenceEquals(slot.Ability?.Fact,old))
                    affected.Add((i,slot));
            if(affected.Count>0)__state=new LegacySlots(u,affected.ToArray());
        }
        static void Postfix(LegacySlots __state) {
            if(__state is not {} legacy || legacy.Unit.UISettings?.m_Slots is not {} slots ||
                legacy.Unit.Descriptor.Abilities.GetAbility(WhiteRaven.SwordsageRecovery)!=null)return;
            // Only restore an exact empty slot that this fixup just installed.
            // A later player edit or another mod's slot replacement wins.
            var emptied=legacy.Slots.Where(s=>s.Index<slots.Length &&
                slots[s.Index] is MechanicActionBarSlotEmpty && !ReferenceEquals(slots[s.Index],s.Before))
                .Select(s=>(s.Index,slots[s.Index])).ToArray();
            if(emptied.Length==0)return;
            LegacySwordsageSlots.Remove(legacy.Unit);
            LegacySwordsageSlots.Add(legacy.Unit,new LegacySlots(legacy.Unit,emptied));
        }
    }

    private static void RebindLegacySwordsageSlots(UnitEntityData u) {
        var settings=u.UISettings;
        var slots=settings?.m_Slots;
        if(slots==null || WhiteRaven.SwordsageRecovery is not {} bp ||
            u.Descriptor.Abilities.GetAbility(bp) is not {} replacement)return;
        if(LegacySwordsageSlots.TryGetValue(u,out var legacy)) {
            foreach(var s in legacy.Slots)
                if(s.Index<slots.Length && ReferenceEquals(slots[s.Index],s.Before))
                    settings.SetSlot(u,replacement,s.Index);
            LegacySwordsageSlots.Remove(u);
        }
        // Non-player faction units may retain a stale slot instead of getting an
        // empty marker. Limit this fallback to the exact old recovery blueprint.
        for(int i=0;i<slots.Length;i++)
            if(slots[i] is MechanicActionBarSlotAbility old && old.Ability?.Blueprint==bp &&
                !ReferenceEquals(old.Ability.Fact,replacement))settings.SetSlot(u,replacement,i);
    }

    internal sealed class AreaMigration : IAreaActivationHandler, IPartyHandler {
        public void OnAreaActivated() {
            if(Game.Instance?.Player is not {} player)return;
            var active=player.PartyAndPets.ToArray();
            foreach(var u in active)Migrate(u);
            // A save made before a benched Sage joins must not lose a captured
            // slot. Only process remote units with a proven V14 hotbar change.
            foreach(var u in player.RemoteCompanions.ToArray())
                if(u!=null && LegacySwordsageSlots.TryGetValue(u,out _))Migrate(u);
        }

        public void HandleAddCompanion(UnitEntityData unit) => MigrateActivated(unit);
        public void HandleCompanionActivated(UnitEntityData unit) => MigrateActivated(unit);
        public void HandleCompanionRemoved(UnitEntityData unit,bool stayInGame) {}
        public void HandleCapitalModeChanged() => OnAreaActivated();

        private static void MigrateActivated(UnitEntityData unit) {
            if(unit==null)return;
            Migrate(unit);
            foreach(var pet in unit.Pets.ToArray())Migrate(pet.Entity);
        }

        private static void Migrate(UnitEntityData unit) {
            try{Reconcile(unit);}
            catch(Exception ex){Main.Log?.Error("[NineSwords] Recovery feature migration: "+ex);}
        }
    }
}

/// <summary>Native class grant that adopts a formerly direct fact, preserving its unique slot reference.</summary>
[TypeId("ad9205f054e64d469a3bb039ed89ee33")]
public sealed class MartialCareerRecoveryFacts : AddFacts {
    private void AdoptLegacy() {
        foreach(var bp in Facts) {
            if(bp is not BlueprintAbility ability || Data.AppliedFacts.Any(x=>x!=null && x.IsAttached && !x.IsDisposed && x.Blueprint == bp))continue;
            var old=Owner.Abilities.GetAbility(ability);
            if(old is { Active:true, IsAttached:true, IsDisposed:false } && !old.Data.TemporarilyDisabled)Data.AppliedFacts.Add(old);
        }
    }
    public override void OnActivate(){AdoptLegacy();base.OnActivate();}
    public override void OnApplyPostLoadFixes(){if(Fact.Active)AdoptLegacy();base.OnApplyPostLoadFixes();}
}
