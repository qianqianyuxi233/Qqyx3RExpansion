using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Localization;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using TurnBased.Controllers;

namespace Qqyx3RExpansion.NineSwords;

internal sealed record WhiteRavenMove(string Key, string Name, int Rank, int Prerequisite, bool Stance, string Text) {
    internal string Flow = "白鸦";
    internal bool Reactive, Toggle, AutoTriggered;
    internal UnityEngine.Sprite Icon;
    internal BlueprintAbility Ability;
    internal readonly Dictionary<MartialTrack,BlueprintAbility> SourceAbilities = new();
    internal BlueprintAbility For(MartialTrack track) =>
        track==MartialTrack.Warblade ? Ability : SourceAbilities.TryGetValue(track,out var ability) ? ability : null;
    internal bool Supports(MartialTrack track) =>
        For(track)!=null || AutoTriggered && NineSwordsIndex.HasFlow(track,Flow);
    internal BlueprintBuff Buff;
}

internal static class WhiteRaven {
    private static readonly WhiteRavenMove[] WhiteRavenMoves = {
        new("lead", "领导攻击",1,0,false,"标准动作。进行一次近战攻击。若命中，盟友对该目标的攻击检定获得 +4 士气加值，持续 1 轮。"),
        new("douse", "搅乱攻击",1,0,false,"标准动作。进行一次近战攻击。命中的敌人在 1 轮内不能发动借机攻击，但仍威胁原有范围。"),
        new("voice", "激励",1,0,true,"迅捷动作。60 尺内盟友的意志豁免获得 +2 士气加值，对抗恐惧时改为 +4。"),
        new("chargeAura", "领导冲锋",1,0,true,"迅捷动作。60 尺内盟友冲锋时，每次近战命中的伤害增加等同于你武道家等级的数值。"),
        new("battleCharge", "领军冲锋",2,1,false,"整轮动作。冲锋移动不引发借机攻击。本次冲锋命中的每次攻击额外造成 10 点伤害。"),
        new("roar", "狮吼",3,1,false,"自由动作。你击杀敌人时自动发动并消耗已准备的狮吼。你和 60 尺内盟友获得 +5 士气伤害加值，持续 1 轮。") { Reactive=true, AutoTriggered=true },
        new("wolf", "战场之狼",3,1,true,"迅捷动作。你和参与你的夹击的队友对该目标造成的近战伤害增加你武道家等级的一半。"),
        new("cover", "掩护攻击",4,1,false,"迅捷动作。接下来 3 轮内，你近战命中的敌人在 3 轮内无法发动借机攻击。同一敌人在一场战斗中只能受此招式影响一次。"),
        new("strike", "白鸦击",4,1,false,"标准动作。近战命中额外造成 4d6 点伤害，并使目标措手不及，直到其下一回合开始。"),
        new("flank", "合击",5,2,false,"标准动作。近战命中被你夹击的敌人后，参与夹击且能攻击该敌人的盟友各跟击一次。这不是借机攻击。"),
        new("warCharge", "军魂冲锋",6,2,false,"整轮动作。冲锋移动不引发借机攻击。本次冲锋命中的每次攻击额外造成 35 点伤害。"),
        new("order", "乱中求治",6,2,false,"移动动作。30 尺内可操控的盟友可按先攻顺序立即进行一次移动。移动会正常引发借机攻击。仅限回合制。"),
        new("swarmHit", "一齐",7,3,false,"标准动作。近战命中后，所有威胁该目标且能攻击它的盟友依先攻顺序跟击一次。"),
        new("hammer", "白鸦锤",8,3,false,"标准动作。近战命中额外造成 6d6 点伤害，并震慑目标 1 轮。"),
        new("swarm", "群体战术",8,1,true,"迅捷动作。60 尺内盟友攻击紧邻你的敌人时，攻击检定获得 +5 加值。"),
        new("masterCharge", "军神冲锋",9,4,false,"整轮动作。你发起冲锋，30 尺内能冲锋到目标的队友可依先攻顺序以直觉动作跟进。每有一名合格成员（包括你），所有参与者额外获得 +2 命中。你每次命中附加 50 点伤害，队友附加 25 点。若你和至少一名队友均命中，敌人震慑 1 轮。仅限回合制。"),
        new("tactical", "战术打击",2,1,false,"标准动作。近战命中额外造成 2d6 点伤害。回合制下，与目标紧邻的盟友可依先攻顺序立即移动最多 5 尺，不引发借机攻击。"),
    };
    internal static IEnumerable<WhiteRavenMove> Moves => WhiteRavenMoves.Concat(NineSwordsContent.Entries);
    internal static BlueprintBuff DenyAoo, Covered, Led, FlatFooted, Roar, Stun, ChargeProtection, RecoveryWindow, RecoveryLock;
    internal static BlueprintAbility Recover, FinishRecovery, AllyCharge, SwordsageRecovery;
    internal static bool Available { get; private set; }

    private static string Id(int n) => "4670ea09da4c49d2b65c581a" + n.ToString("x8");
    internal static LocalizedString L(string key, string value) => LocalizationTool.CreateString("NineSwords.WhiteRaven." + key, value);
    internal static WhiteRavenMove Find(string key) => Moves.FirstOrDefault(x => x.Key == key);
    internal static bool IsCharge(string key) => key is "battleCharge" or "warCharge" or "masterCharge";
    internal static bool IsMelee(string key) => key is "lead" or "douse" or "strike" or "flank" or "swarmHit" or "hammer" or "tactical";
    internal static bool OwnTurn(UnitEntityData unit) =>
        Game.Instance?.TurnBasedCombatController?.CurrentTurn is { } t && t.Rider==unit &&
        (t.IsActing || t.CanEndTurn()); // Directly controlled turns wait in Preparing until the first command.
    internal static bool IsTb => CombatController.IsInTurnBasedCombat();
    internal static bool CanNativeCharge(UnitEntityData unit, UnitEntityData target) =>
        unit?.View?.AgentASP != null && target?.View != null && unit.State.CanMove && unit.State.CanAct && unit.Body.PrimaryHand.Weapon?.Blueprint.IsMelee == true &&
        target?.IsInGame == true && !target.State.IsDead && unit.IsEnemy(target) &&
        new AbilityCustomCharge().IsTargetRestrictionPassed(unit, new Kingmaker.Utility.TargetWrapper(target));

    internal static void Configure() {
        var charge = BlueprintTool.Get<BlueprintAbility>(AbilityRefs.ChargeAbility.ToString());
        DenyAoo = Status(101, "禁借机攻击", "不能发动借机攻击。", Kingmaker.UnitLogic.UnitCondition.DisableAttacksOfOpportunity,icon:NineSwordsArt.Get("douse"));
        Covered = Status(102, "掩护攻击记录", "", hidden:true);
        Led = Status(103, "领导攻击", "施展者的盟友攻击此目标时获得 +4 士气命中。",icon:NineSwordsArt.Get("lead"));
        FlatFooted = Status(104, "白鸦击", "目标在下次回合开始前措手不及。", Kingmaker.UnitLogic.UnitCondition.LoseDexterityToAC,icon:NineSwordsArt.Get("strike"));
        Roar = Status(105, "狮吼", "武器伤害获得 +5 士气加值。",icon:NineSwordsArt.Get("roar"));
        Stun = Status(109, "白鸦震慑", "你被震慑。", Kingmaker.UnitLogic.UnitCondition.Stunned,icon:NineSwordsArt.Get("hammer"));
        ChargeProtection = Status(108, "冲锋掩护", "", Kingmaker.UnitLogic.UnitCondition.ImmuneToAttackOfOpportunity, true);
        RecoveryWindow = Status(106, "收招", "下一次普通近战攻击或整备动作将恢复所有已用的军道之剑招式。",icon:NineSwordsArt.Get("recover"));
        RecoveryLock = Status(107, "整备中", "本轮中不能发动军道之剑招式或切换其步法。", hidden:true);
        for (int i = 0; i < WhiteRavenMoves.Length; i++) {
            var m = WhiteRavenMoves[i];
            m.Icon=NineSwordsArt.Get(m.Key);
            if (m.Stance || m.Key == "cover")
                m.Buff = Status(200+i, m.Name, m.Text,icon:m.Icon);
            // The reactive roar is intentionally not a clickable ability.
            if (m.Key == "roar") continue;
            bool charging = IsCharge(m.Key);
            bool target = charging || IsMelee(m.Key);
            var action = m.Stance || m.Key == "cover" ? UnitCommand.CommandType.Swift :
                m.Key == "order" ? UnitCommand.CommandType.Move : UnitCommand.CommandType.Standard;
            BlueprintAbility Build(MartialTrack track) {
            string suffix=track==MartialTrack.Warblade?"":"."+track;
            var a = AbilityConfigurator.New("QqyxWhiteRaven" + m.Key + suffix,
                    track==MartialTrack.Warblade?Id(i+1):NineSwordsContent.Id("white."+m.Key+suffix))
                .SetDisplayName(L(m.Key+suffix,m.Name+(suffix.Length==0?"":" ("+MartialClasses.Name(track)+")"))).SetDescription(L(m.Key+".Desc",m.Text))
                .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(action)
                .SetRange(charging ? charge.Range : target ? AbilityRange.Weapon : AbilityRange.Personal)
                .SetCanTargetEnemies(target).SetCanTargetSelf(!target)
                .AddComponent(new WhiteRavenRestriction { SourceTrack=(int)track, Key=m.Key })
                .SetIsFullRoundAction(charging).SetIcon(m.Icon??charge.Icon).OnConfigure(bp => bp.m_AutoUseIsForbidden=true);
            if (target && !charging) a.AddComponent(new WhiteRavenTarget { Key=m.Key });
            if (charging) a.AddComponent(new WhiteRavenChargeDelivery { SourceTrack=(int)track, Key=m.Key });
            else a.AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] { new WhiteRavenEffect { SourceTrack=(int)track, Key=m.Key } } } });
            var bp=a.Configure();
            MartialAnimations.Register(bp,m);
            return bp;
            }
            m.Ability=Build(MartialTrack.Warblade);
            m.SourceAbilities[MartialTrack.Crusader]=Build(MartialTrack.Crusader);
        }
        AllyCharge = AbilityConfigurator.New("QqyxWhiteRavenAllyCharge",Id(112))
            .SetDisplayName(L("AllyCharge","跟随冲锋")).SetIcon(NineSwordsArt.Get("allyCharge")).SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Free)
            .SetRange(charge.Range).SetCanTargetEnemies(true)
            .AddComponent(new WhiteRavenChargeDelivery { SourceTrack=(int)MartialTrack.Warblade, Key="allyCharge" })
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true).Configure();
        MartialAnimations.RegisterCharge(AllyCharge);
        WhiteRavenResponse.RegisterTriggers();
        NineSwordsSpecial.Configure();
        TigerClawContent.Configure();
        StoneDragonContent.Configure();
        DevotedSpiritContent.Configure();
        DiamondMindContent.Configure();
        SwordsageStarterContent.Configure();
        DesertWindContent.Configure();
        SettingSunContent.Configure();
        ShadowHandContent.Configure();
        IronHeartContent.Configure();
        MartialStanceToggles.Configure();
        Available = true;
        Kingmaker.PubSubSystem.EventBus.Subscribe(new MartialCareerRecovery.AreaMigration());
        Main.Log?.Log("[NineSwords] Registered: "+string.Join(", ",Moves.GroupBy(x=>NineSwordsIndex.Canonical(x.Flow)).Select(g=>$"{g.Key}={g.Count()}")));
    }

    internal static void ConfigureWarbladeRecovery() {
        Recover ??= RecoveryAbility(110, "收招", "军道之剑职业能力。迅捷动作。随后用普通近战攻击或花标准动作整备，恢复所有已消耗的军道之剑招式。此轮不能再发动军道之剑招式或切换其步法。", UnitCommand.CommandType.Swift);
        FinishRecovery ??= RecoveryAbility(111, "整备", "军道之剑职业能力。标准动作。收招后不用攻击，以此动作恢复所有已消耗的军道之剑招式。", UnitCommand.CommandType.Standard);
    }

    internal static BlueprintAbility ConfigureSwordsageRecovery() {
        if(SwordsageRecovery!=null)return SwordsageRecovery;
        SwordsageRecovery=AbilityConfigurator.New("QqyxNineSwordsSwordsageRecovery",NineSwordsContent.Id("swordsage.recover"))
            .SetIcon(NineSwordsArt.Get("swordsageRecovery")).SetDisplayName(L("SwordsageRecovery","\u56de\u606f\u6b66\u6280"))
            .SetDescription(L("SwordsageRecoveryDesc","贤者之剑职业能力。整轮动作，恢复一项已消耗的贤者之剑招式。只有一项时可以直接恢复；有多项时在九剑准备页指定。"))
            .SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(UnitCommand.CommandType.Standard).SetIsFullRoundAction(true).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .AddComponent(new WhiteRavenRestriction {Key="recoverOne",SourceTrack=(int)MartialTrack.Swordsage})
            .AddComponent(new AbilityEffectRunAction {Actions=new ActionList {Actions=new GameAction[] {
                new WhiteRavenEffect {Key="recoverOne",SourceTrack=(int)MartialTrack.Swordsage}
            }}}).OnConfigure(bp=>bp.m_AutoUseIsForbidden=true).Configure();
        return SwordsageRecovery;
    }

    private static BlueprintAbility RecoveryAbility(int id, string name, string description, UnitCommand.CommandType action) =>
        AbilityConfigurator.New("QqyxWhiteRavenRecovery"+id,Id(id)).SetDisplayName(L("Recovery"+id,name))
            .SetIcon(NineSwordsArt.Get(id==110?"recover":"finishRecovery")).SetDescription(L("RecoveryDesc"+id,description)).SetType(AbilityType.Extraordinary).OnConfigure(bp=>bp.SpellResistance=false).SetActionType(action)
            .SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .AddComponent(new WhiteRavenRestriction { SourceTrack=(int)MartialTrack.Warblade, Key=id==110?"recover":"finish" })
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] { new WhiteRavenEffect { SourceTrack=(int)MartialTrack.Warblade, Key=id==110?"recover":"finish" } } } })
            .OnConfigure(bp=>bp.m_AutoUseIsForbidden=true).Configure();

    private static BlueprintBuff Status(int id, string name, string description, Kingmaker.UnitLogic.UnitCondition? condition=null, bool hidden=false,UnityEngine.Sprite icon=null) {
        return NamedStatus(Id(id),"QqyxWhiteRavenStatus"+id,name,description,condition,hidden,icon);
    }

    internal static BlueprintBuff NamedStatus(string guid,string key,string name,string description,Kingmaker.UnitLogic.UnitCondition? condition=null,bool hidden=false,UnityEngine.Sprite icon=null) {
        var b=BuffConfigurator.New(key,guid)
            .SetDisplayName(L("Status"+key,name)).SetDescription(L("StatusDesc"+key,description))
            .OnConfigure(bp=> { if(hidden) bp.m_Flags |= BlueprintBuff.Flags.HiddenInUi; });
        if(icon!=null)b.SetIcon(icon);
        if(condition.HasValue)b.AddComponent(new Kingmaker.UnitLogic.FactLogic.AddCondition { Condition=condition.Value });
        return b.Configure();
    }

    internal static bool Legal(UnitEntityData u,string key) => Legal(u, MartialSourceDispatch.Legacy(key));
    internal static bool Legal(UnitEntityData u, MartialMoveSource source) {
        var key=source.MoveId;
        if (u?.Get<WhiteRavenPart>() is not { } p || !u.State.CanAct || MartialSourceDispatch.ClassLevel(u,source.Track)<1) return false;
        if (key=="recoverOne")return source.Track==MartialTrack.Swordsage && MartialCareerRecovery.IsOwnedBy(u,source.Track) && WhiteRavenRules.RecoveryTurn(u) && p.CanRecoverSwordsage;
        if (source.Track==MartialTrack.Crusader && !IsTb && Find(key)?.Stance!=true)return false;
        if (key=="recover") return source.Track==MartialTrack.Warblade && MartialCareerRecovery.IsOwnedBy(u,source.Track) && WhiteRavenRules.RecoveryTurn(u) && p.HasSpent && !WhiteRavenRules.Has(u,RecoveryLock) && WhiteRavenRules.CanRecover(u);
        if (key=="finish") return source.Track==MartialTrack.Warblade && MartialCareerRecovery.IsOwnedBy(u,source.Track) && WhiteRavenRules.RecoveryTurn(u) && p.HasSpent && WhiteRavenRules.Has(u,RecoveryWindow);
        var m=Find(key);
        if(m!=null && m.Rank>InitiatorLevelRules.HighestManeuverRank(MartialSourceDispatch.Initiator(u,source.Track)))return false;
        if(m?.Toggle==true)return p.Knows(source) && !WhiteRavenRules.RecoveryLocked(u,source.Track);
        return m!=null && p.CanUse(source,m.Stance) && NineSwordsContent.Available(u,key) && !WhiteRavenRules.RecoveryLocked(u,source.Track) &&
            (m.Stance || u.IsInCombat) && (!(key is "order" or "masterCharge") ||
                IsTb && OwnTurn(u) && !WhiteRavenResponse.Active);
    }
}

[TypeId("4670ea09da4c49d2b65c581a98727a32")]
public sealed class WhiteRavenRestriction : BlueprintComponent, IAbilityRestriction {
    public string Key;
    public int SourceTrack;
    public bool IsAbilityRestrictionPassed(AbilityData ability) => WhiteRaven.Legal(ability?.Caster?.Unit, new MartialMoveSource((MartialTrack)SourceTrack, Key));
    public string GetAbilityRestrictionUIText() => Key switch {
        "recover" => "自己回合内有已消耗的军道招式，且本回合未出招或切换步法时可收招。",
        "finish" => "先在本回合迅捷收招；再用整备或普通近战攻击恢复。",
        "recoverOne" => "需要一项已消耗的贤者招式；有多项时请在准备页指定。",
        _ => "需要已准备且未消耗的招式、有效反应或合法回合。"
    };
}

[TypeId("4670ea09da4c49d2b65c581a98727a33")]
public sealed class WhiteRavenEffect : ContextAction {
    public string Key;
    public override string GetCaption() => "Resolve White Raven maneuver";
    public int SourceTrack;
    public override void RunAction() => WhiteRavenRules.Use(Context?.MaybeCaster, new MartialMoveSource((MartialTrack)SourceTrack, Key), Target, Context);
}


[TypeId("4670ea09da4c49d2b65c581a98727a36")]
public sealed class WhiteRavenTarget : BlueprintComponent,IAbilityTargetRestriction {
    public string Key;
    public bool IsTargetRestrictionPassed(UnitEntityData caster, Kingmaker.Utility.TargetWrapper wrapper) {
        var target=wrapper?.Unit;
        return caster?.View!=null && target?.View!=null && !target.State.IsDead && caster.IsEnemy(target) &&
            (caster.Body.PrimaryHand.Weapon ?? caster.Body.EmptyHandWeapon)?.Blueprint.IsMelee==true &&
            (Key!="flank" || WhiteRavenRules.Flanks(caster,target));
    }
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster, Kingmaker.Utility.TargetWrapper target) =>
        Key=="flank"?"必须持近战武器，并与你的盟友夹击目标。":"必须持近战武器并选择敌人。";
}
