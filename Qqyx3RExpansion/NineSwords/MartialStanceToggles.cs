using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.ActivatableAbilities.Restrictions;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialStanceToggles {
    private sealed record Source(string Key, MartialTrack Track, string Feat);
    private sealed class Migration {
        internal bool FactsAndSlotsMigrated;
        internal readonly HashSet<string> PendingEffects = new(StringComparer.Ordinal);
    }
    private static readonly Dictionary<BlueprintGuid, BlueprintActivatableAbility> Legacy = new();
    private static readonly Dictionary<BlueprintActivatableAbility, Source> Sources = new();
    private static readonly Dictionary<MartialMoveSource, BlueprintActivatableAbility> Careers = new();
    private static readonly ConditionalWeakTable<UnitEntityData,Migration> Migrations = new();
    private static readonly HashSet<(UnitEntityData,string)> Ending = new();

    internal static void Configure() {
        foreach(var move in WhiteRaven.Moves.Where(m=>m.Stance)) {
            BuffConfigurator.For(move.Buff).AddComponent(new MartialStanceEffectLifetime { Key=move.Key }).Configure();
            foreach(MartialTrack track in Enum.GetValues(typeof(MartialTrack)))
                if(move.For(track) is {} old)
                    Careers[new MartialMoveSource(track,move.Key)]=Register(move,new Source(move.Key,track,null),old);
        }
    }

    internal static BlueprintActivatableAbility RegisterFeat(WhiteRavenMove move,string feat,
        BlueprintAbility old) => Register(move,new Source(move.Key,MartialTrack.Warblade,feat),old);

    private static BlueprintActivatableAbility Register(WhiteRavenMove move,Source source,BlueprintAbility old) {
        string id=(source.Feat??source.Track.ToString())+"."+move.Key;
        var bridge=WhiteRaven.NamedStatus(NineSwordsContent.Id("stance.bridge."+id),
            "QqyxStanceBridge."+id,move.Name,"",hidden:true,icon:old.Icon);
        BuffConfigurator.For(bridge).AddComponent(new MartialStanceBridge {
            Key=move.Key,Track=(int)source.Track,Feat=source.Feat
        }).Configure();
        var toggle=ActivatableAbilityConfigurator.New("QqyxStanceToggle."+id,NineSwordsContent.Id("stance.toggle."+id))
            .SetDisplayName(old.m_DisplayName).SetDescription(old.m_Description).SetIcon(old.Icon).SetBuff(bridge)
            .SetGroup(ActivatableAbilityGroup.None).SetActivationType(AbilityActivationType.WithUnitCommand)
            .SetActivateWithUnitCommand(UnitCommand.CommandType.Swift)
            .AddComponent(new MartialStanceToggleRestriction { Key=move.Key,Track=(int)source.Track,Feat=source.Feat })
            .OnConfigure(bp=>bp.DeactivateImmediately=true).Configure();
        Legacy[old.AssetGuid]=toggle;Sources[toggle]=source;
        return toggle;
    }

    internal static BlueprintActivatableAbility For(MartialMoveSource source) =>
        Careers.TryGetValue(source,out var result)?result:null;
    internal static void Grant(UnitEntityData u,MartialMoveSource source) {
        if(For(source) is {} bp && !u.Descriptor.HasFact(bp))u.Descriptor.AddFact(bp);
    }

    private static bool Owns(UnitEntityData u,Source s) =>
        s.Feat!=null?MartialTrainingFeats.Has(u.Descriptor,s.Feat):
        MartialSourceDispatch.ClassLevel(u,s.Track)>0 && u.Get<WhiteRavenPart>()?.Knows(new MartialMoveSource(s.Track,s.Key))==true;

    internal static void Reconcile(UnitEntityData u) {
        if(u?.View==null || u.UISettings==null || !WhiteRaven.Available)return;
        var migration=Migrations.GetValue(u,_=>new Migration());
        if(migration.FactsAndSlotsMigrated && migration.PendingEffects.Count==0)return;
        try {
            if(!migration.FactsAndSlotsMigrated) {
                foreach(var (bp,s) in Sources)
                    if(Owns(u,s) && !u.Descriptor.HasFact(bp))u.Descriptor.AddFact(bp);
                var slots=u.UISettings.m_Slots;
                if(slots!=null)
                    for(int i=0;i<slots.Length;i++){
                        if(slots[i] is not MechanicActionBarSlotAbility old || old.Ability?.Blueprint is not {} oldBp ||
                            !Legacy.TryGetValue(oldBp.AssetGuid,out var bp) || Find(u,bp) is not {} toggle)continue;
                        u.UISettings.SetSlot(new MechanicActionBarSlotActivableAbility{ Unit=u,ActivatableAbility=toggle },i);
                    }
                foreach(var old in u.Descriptor.Abilities.Enumerable.Where(a=>Legacy.ContainsKey(a.Blueprint.AssetGuid)).ToArray())
                    if(Find(u,Legacy[old.Blueprint.AssetGuid])!=null)old.Hide();
                foreach(var m in WhiteRaven.Moves.Where(m=>m.Stance && WhiteRavenRules.Has(u,m.Buff)))
                    migration.PendingEffects.Add(m.Key);
                migration.FactsAndSlotsMigrated=true;
            }
            migration.PendingEffects.RemoveWhere(key=>TryAdoptLegacyEffect(u,key));
        } catch(Exception ex) {
            Main.Log?.Error("[NineSwords] Stance migration: "+ex);
        }
    }

    private static bool TryAdoptLegacyEffect(UnitEntityData u,string key) {
        if(!WhiteRavenRules.Has(u,WhiteRaven.Find(key)?.Buff))return true;
        var toggles=Active(u,key);
        if(toggles.Any(a=>a.IsStarted))return true;
        var track=u.Get<WhiteRavenPart>()?.StanceSource(key)??MartialTrack.Warblade;
        var owned=toggles.Where(a=>Owns(u,Sources[a.Blueprint])).ToArray();
        if(owned.Length==0)return true;
        var candidate=owned.FirstOrDefault(a=>Sources[a.Blueprint] is {Feat:null} s && s.Track==track) ??
            owned.FirstOrDefault(a=>Sources[a.Blueprint].Feat!=null) ?? owned[0];
        // Temporary restrictions (e.g. recovery lock, stun) aren't migration failures.
        // Leave a user-issued activation alone and adopt only an already active effect.
        if(!candidate.IsOn && candidate.IsAvailable) {
            using(ActivatableAbility.StartImmediately.Request().Setup(candidate))candidate.IsOn=true;
            if(!candidate.IsStarted)candidate.IsOn=false;
        }
        return candidate.IsStarted;
    }

    private static ActivatableAbility Find(UnitEntityData u,BlueprintActivatableAbility bp) =>
        bp==null?null:u.Descriptor.ActivatableAbilities.Enumerable.FirstOrDefault(a=>a.Blueprint==bp);
    private static ActivatableAbility[] Active(UnitEntityData u,string key) =>
        u.Descriptor.ActivatableAbilities.Enumerable.Where(a=>Sources.TryGetValue(a.Blueprint,out var s)&&s.Key==key).ToArray();

    internal static bool Available(UnitEntityData u,string key,MartialTrack track,string feat) {
        if(u==null)return false;
        var s=new Source(key,track,feat);
        if(!Owns(u,s))return false;
        // Existing toggles may always be turned off; recovery lock and original prerequisites
        // block starting a stance, not sustaining one or dismissing an existing stance.
        if(Active(u,key).Any(a=>a.IsStarted && Sources[a.Blueprint]==s))return true;
        return feat==null?WhiteRaven.Legal(u,new MartialMoveSource(track,key)):MartialTrainingFeats.Available(u,feat,key);
    }

    internal static void Activate(UnitEntityData u,string key,MartialTrack track,string feat,Kingmaker.UnitLogic.Mechanics.MechanicsContext context) {
        if(u==null || WhiteRaven.Find(key) is not { Stance:true } move)return;
        var p=u.Ensure<WhiteRavenPart>();
        var current=new Source(key,track,feat);
        var previous=Active(u,key).Where(a=>Sources[a.Blueprint]!=current&&(a.IsOn || a.IsStarted)).ToArray();
        foreach(var other in previous)other.TurnOffImmediately();
        if(WhiteRavenRules.Has(u,move.Buff)) {
            p.StanceSource(key,track);
            return;
        }
        WhiteRavenRules.MakeRoomForStance(u,p);
        p.StanceSource(key,track);
        WhiteRavenRules.Buff(u,move.Buff,u,-1);
        if(feat==null)WhiteRavenRules.MarkUse(u,track);
        if(feat==null)NineSwordsContent.Execute(u,key,new TargetWrapper(u),context);
    }

    internal static void Deactivate(UnitEntityData u,string key,MartialTrack track,string feat) {
        if(u==null || WhiteRaven.Find(key) is not { Stance:true } move)return;
        var s=new Source(key,track,feat);
        if(Active(u,key).Any(a=>a.IsStarted && Sources[a.Blueprint]!=s))return;
        if(!Ending.Add((u,key)))return;
        try {
            WhiteRavenRules.Remove(u,move.Buff);
            u.Get<WhiteRavenPart>()?.ClearStanceSource(key);
        }finally{Ending.Remove((u,key));}
    }

    internal static void EffectEnded(UnitEntityData u,string key) {
        if(u==null || !Ending.Add((u,key)))return;
        try {
            foreach(var a in Active(u,key))
                if(a.IsStarted)a.TurnOffImmediately();
            u.Get<WhiteRavenPart>()?.ClearStanceSource(key);
        }finally{Ending.Remove((u,key));}
    }

    [HarmonyPatch(typeof(ActivatableAbility),nameof(ActivatableAbility.Stop))]
    private static class StopWithoutAResidualRound {
        private static void Prefix(ActivatableAbility __instance,ref bool forceRemovedBuff) {
            if(Sources.ContainsKey(__instance.Blueprint))forceRemovedBuff=true;
        }
    }
}

[TypeId("ad9205f054e64d469a3bb039ed89ee30")]
public sealed class MartialStanceToggleRestriction : ActivatableAbilityRestriction {
    public string Key,Feat;
    public int Track;
    public override bool IsAvailable()=>MartialStanceToggles.Available(Owner,Key,(MartialTrack)Track,Feat);
}

[TypeId("ad9205f054e64d469a3bb039ed89ee31")]
public sealed class MartialStanceBridge : UnitBuffComponentDelegate {
    public string Key,Feat;
    public int Track;
    public override void OnTurnOn()=>MartialStanceToggles.Activate(Owner,Key,(MartialTrack)Track,Feat,Fact.MaybeContext);
    public override void OnTurnOff()=>MartialStanceToggles.Deactivate(Owner,Key,(MartialTrack)Track,Feat);
}

[TypeId("ad9205f054e64d469a3bb039ed89ee32")]
public sealed class MartialStanceEffectLifetime : UnitBuffComponentDelegate {
    public string Key;
    public override void OnTurnOff()=>MartialStanceToggles.EffectEnded(Owner,Key);
}
