using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.NineSwords;

internal enum NineSwordsTarget { Self, Enemy, Point }

internal static class NineSwordsContent {
    private sealed record Rule(Action<UnitEntityData,TargetWrapper,MechanicsContext> Effect,
        Func<UnitEntityData,bool> Available, Func<UnitEntityData,TargetWrapper,bool> Target, Func<UnitEntityData,bool> Learn);
    private static readonly Dictionary<string,Rule> Rules = new(StringComparer.Ordinal);
    internal static readonly List<WhiteRavenMove> Entries = new();
    internal static void Add(string flow,string key,string name,int rank,int prerequisite,bool stance,string description,
        UnitCommand.CommandType action,NineSwordsTarget target,
        Action<UnitEntityData,TargetWrapper,MechanicsContext> effect=null, Func<UnitEntityData,bool> canUse=null,
        bool fullRound=false, Func<UnitEntityData,TargetWrapper,bool> canTarget=null, Action<BlueprintBuff> configureStance=null,
        AbilityRange? rangeOverride=null, bool requiresMelee=true, bool nativeChargeOverride=false, Func<UnitEntityData,bool> canLearn=null) {
        AddCore(flow,key,name,rank,prerequisite,stance,description,action,target,effect,canUse,fullRound,canTarget,false,configureStance:configureStance,
            rangeOverride:rangeOverride,requiresMelee:requiresMelee,nativeChargeOverride:nativeChargeOverride,canLearn:canLearn);
    }
    internal static void AddReaction(string flow,string key,string name,int rank,int prerequisite,string description,
        Func<UnitEntityData,bool> canUse=null, bool toggle=false, Action<BlueprintBuff> configureStance=null) {
        AddCore(flow,key,name,rank,prerequisite,false,description,UnitCommand.CommandType.Free,
            NineSwordsTarget.Self,null,canUse,false,null,true,toggle,configureStance);
    }
    private static void AddCore(string flow,string key,string name,int rank,int prerequisite,bool stance,string description,
        UnitCommand.CommandType action,NineSwordsTarget target,Action<UnitEntityData,TargetWrapper,MechanicsContext> effect,
        Func<UnitEntityData,bool> canUse,bool fullRound,Func<UnitEntityData,TargetWrapper,bool> canTarget,bool reaction,
        bool toggle=false, Action<BlueprintBuff> configureStance=null,
        AbilityRange? rangeOverride=null, bool requiresMelee=true, bool nativeChargeOverride=false, Func<UnitEntityData,bool> canLearn=null) {
        if(WhiteRaven.Find(key)!=null)throw new ArgumentException("Duplicate Nine Swords key: "+key);
        var m=new WhiteRavenMove(key,name,rank,prerequisite,stance,description) { Flow=flow is "ironHeart" ? "iron" : flow is "stoneDragon" ? "stone" : flow is "diamondMind" ? "diamond" : flow, Reactive=reaction, Toggle=toggle, Icon=NineSwordsArt.Get(key) };
        if(stance) {
            m.Buff=WhiteRaven.NamedStatus(Id(key+".stance"),"QqyxNineSwordsStance"+key,name,description,icon:m.Icon);
            configureStance?.Invoke(m.Buff);
            if(m.Flow=="tiger")TigerClawContent.ConfigureStanceBuff(key,m.Buff);
            if(m.Flow=="diamond")DiamondMindContent.ConfigureStanceBuff(key,m.Buff);
        }
        if(toggle)m.Buff=WhiteRaven.NamedStatus(Id(key+".toggle"),"QqyxNineSwordsToggle"+key,name+"（已开启）",description,icon:m.Icon);
        var charge=BlueprintTool.Get<BlueprintAbility>(AbilityRefs.ChargeAbility.ToString());
        var icon=m.Icon??charge.Icon;
        bool nativeCharge=nativeChargeOverride || key is "dmBounding" or TigerClawContent.PounceKey;
        if(!reaction || toggle) {
            BlueprintAbility Build(MartialTrack track) {
            string suffix=track==MartialTrack.Warblade?"":"."+track;
            var a=AbilityConfigurator.New("QqyxNineSwords"+key+suffix,Id(key+".ability"+suffix))
                .SetDisplayName(track==MartialTrack.Warblade?WhiteRaven.L(key,name):WhiteRaven.L(key+suffix,name+" ("+MartialClasses.Name(track)+")")).SetDescription(WhiteRaven.L(key+".desc",description))
                .SetType(AbilityType.Extraordinary).SetActionType(action).SetIcon(icon).SetIsFullRoundAction(fullRound)
                .SetRange(rangeOverride ?? (nativeCharge?charge.Range:target==NineSwordsTarget.Enemy?AbilityRange.Weapon:target==NineSwordsTarget.Point?AbilityRange.Medium:AbilityRange.Personal))
                .SetCanTargetEnemies(target==NineSwordsTarget.Enemy).SetCanTargetPoint(target==NineSwordsTarget.Point)
                .SetCanTargetSelf(target==NineSwordsTarget.Self).OnConfigure(bp=>{bp.m_AutoUseIsForbidden=true;bp.SpellResistance=false;});
            if(!nativeCharge && (canTarget!=null || target==NineSwordsTarget.Enemy))
                a.AddComponent(new NineSwordsCustomTarget { Key=key, RequiresEnemy=target==NineSwordsTarget.Enemy, Melee=target==NineSwordsTarget.Enemy && requiresMelee });
            a.AddComponent(new WhiteRavenRestriction { SourceTrack=(int)track, Key=key });
            if(NineSwordsAreaPreview.For(key) is {} area) a.AddComponent(area);
            if(nativeCharge) a.AddComponent(new WhiteRavenChargeDelivery { SourceTrack=(int)track, Key=key });
            else a.AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] {
                    new WhiteRavenEffect { SourceTrack=(int)track, Key=key } } } });
            var bp=a.Configure();
            MartialAnimations.Register(bp,m);
            return bp;
            }
            if(m.Flow=="devoted")m.SourceAbilities[MartialTrack.Crusader]=Build(MartialTrack.Crusader);
            else if(m.Flow is "desert" or "shadow" or "sun")m.SourceAbilities[MartialTrack.Swordsage]=Build(MartialTrack.Swordsage);
            else m.Ability=Build(MartialTrack.Warblade);
            var canonical=NineSwordsIndex.Canonical(m.Flow);
            if(canonical is "diamond" or "tiger")
                m.SourceAbilities[MartialTrack.Swordsage]=Build(MartialTrack.Swordsage);
            if(canonical==NineSwordsIndex.Canonical("stone")) {
                m.SourceAbilities[MartialTrack.Swordsage]=Build(MartialTrack.Swordsage);
                m.SourceAbilities[MartialTrack.Crusader]=Build(MartialTrack.Crusader);
            }
        }
        Rules.Add(key,new Rule(effect,canUse,canTarget,canLearn));
        Entries.Add(m);
    }
    internal static string Id(string key) {
        using var h=SHA256.Create();
        return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes("Qqyx3R.NineSwords."+key)),0,16)
            .Replace("-","").ToLowerInvariant();
    }
    internal static bool LearningAllowed(UnitEntityData unit,string key) =>
        !Rules.TryGetValue(key,out var r) || r.Learn==null || r.Learn(unit);
    internal static bool Available(UnitEntityData unit,string key) =>
        !Rules.TryGetValue(key,out var r) || r.Available==null || r.Available(unit);
    internal static bool Target(UnitEntityData unit,string key,TargetWrapper target) =>
        !Rules.TryGetValue(key,out var r) || r.Target==null || r.Target(unit,target);
    internal static bool HasRule(string key) => Rules.ContainsKey(key);
    internal static bool Execute(UnitEntityData unit,string key,TargetWrapper target,MechanicsContext context) {
        if(!Rules.TryGetValue(key,out var r))return false;
        r.Effect?.Invoke(unit,target,context);
        return true;
    }
}

[TypeId("117012af8a4341e7bd9784aee5bd6e03")]
public sealed class NineSwordsCustomTarget : BlueprintComponent,IAbilityTargetRestriction {
    public string Key;
    public bool RequiresEnemy, Melee;
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) =>
        (!(RequiresEnemy || Melee) || (caster?.View!=null && target?.Unit?.View!=null && target.Unit.IsInGame && !target.Unit.State.IsDead &&
            caster.IsEnemy(target.Unit) &&
            (!Melee || (caster.Body.PrimaryHand.Weapon ?? caster.Body.EmptyHandWeapon)?.Blueprint.IsMelee==true))) &&
        NineSwordsContent.Target(caster,Key,target);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        "目标不满足该武技的要求。";
}
