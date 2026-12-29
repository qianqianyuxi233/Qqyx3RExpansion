using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root.Strings;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Grants are derived from the established merge provenance and current progression; never stored in learning slots.</summary>
internal static class PsionAzataMythicBook {
    internal const string Strike="azata-starstrike", Swerve="azata-fateswerve", Heart="azata-freeheart", Dance="azata-sworddance", Prism="azata-dreamprism", Time="azata-transcend-time";
    private const string Prefix="8f5acda4c70b44d2a99177b136fe";
    internal static readonly PsionLearning.Power[] Powers = {
        new(Strike, Prefix+"0004", "Omen of Victory", "制胜预兆", 4, 7, 4),
        new(Swerve, Prefix+"0005", "Deflection of Fate", "命运偏转", 5, 9, 4),
        new(Heart, Prefix+"0006", "Soul Unbound", "自由之魂", 6, 11, 4),
        new(Dance, Prefix+"0007", "Avatar of Battle", "战斗化身", 7, 13, 2),
        new(Prism, Prefix+"0008", "Gift of Elysium", "极乐境之赐", 8, 15, 2),
        new(Time, Prefix+"0009", "Transcend Time's Order", "超越时序", 9, 17, 12),
    };
    internal static bool IsExclusive(string id) => id is Strike or Swerve or Heart or Dance or Prism or Time;
    internal static string BuffGuid(int rank) => Prefix + "100" + rank;
    internal static int Rerolls(int extra) => 1 + extra / 4;
    internal static bool Ready { get; private set; }
    internal static void AddEligible(UnitEntityData unit, int sml, IDictionary<string,int> known) {
        if (!Ready || !Main.ExpandedPsionicsEnabled || !PsionAzataMerge.IsMerged(unit)) return;
        int highest=PsionClass.MaximumLevel(sml);
        foreach(var power in Powers) if(power.Rank<=highest) known[power.Id]=power.Rank;
    }
    private static readonly StatType[] Scores = { StatType.Strength, StatType.Dexterity, StatType.Constitution,
        StatType.Intelligence, StatType.Wisdom, StatType.Charisma };
    internal static void Configure() {
        if(Ready) return;
        AzataMysticDescriptor.Register();
        foreach(var power in Powers) {
            string id=power.Id;
            PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id,power.Cost,false,true,
                (int extra, out PsionicEffect effect) => {
                    effect = new PsionicEffect(0,1,0,0,id);
                    return extra>=0 && (id==Time ? PsionAzataTimeActions.ExtraActions(extra)>0 : extra%power.Step==0);
                }));
            var icon=PsionPowers.RequireIcon(id.Replace('-','_')+".png");
            var (en,zh)= id switch {
                Strike => ("Whenever you make an attack roll, add one reroll and keep the highest result. Every additional 4 PP adds one more reroll to that check.",
                           "每次进行攻击检定时，额外重骰 1 次，取最高结果。每额外投入 4 PP，该检定的重骰次数再增加 1 次。"),
                Swerve => ("Whenever an enemy makes an attack roll against you, it adds one reroll and keeps the lowest result. Every additional 4 PP adds one more reroll to that check.",
                           "每当敌人对你进行攻击检定，令其额外重骰 1 次，取最低结果。每额外投入 4 PP，该检定的重骰次数再增加 1 次。"),
                Heart => ("Whenever you make a saving throw, add one reroll and keep the highest result. Every additional 4 PP adds one more reroll to that save.",
                          "每次进行豁免检定时，额外重骰 1 次，取最高结果。每额外投入 4 PP，该检定的重骰次数再增加 1 次。"),
                Dance => ("Raise your base attack bonus to your character level. Every additional 2 PP grants +1 further base attack bonus. This changes your iterative attacks, not just your attack rolls.",
                          "将你的基本攻击加值提升至人物等级。每额外投入 2 PP，再获得 +1 基本攻击加值。此效果影响迭代攻击次数。"),
                Time => ("Gain one extra standard action in each combat round. Spend it on a standard-action ability or a single attack, not movement, a swift or a full-round action. Unused actions do not carry over. Extra actions apply to normal, unmounted combat rounds only, not surprise or private temporal turns. Total cost 17/29/53/101/197 PP... each next augmentation price doubles.",
                         "每轮额外获得一次标准动作，可用于标准动作能力或单次攻击，不能替代移动、迅捷或整轮动作。未用额度不累计。仅在非骑乘的正常战斗轮生效，突袭轮和额外时间轮不生效。同次增幅依次增加12、24、48、96……PP；每档再获得一次标准动作。"),
                _ => ("Gain a +6 mystic bonus to each of your six ability scores. Every additional 2 PP increases this bonus by 1.",
                      "六项属性各获得 +6 神秘加值。每额外投入 2 PP，六项属性的神秘加值各再提高 1 点。"),
            };
            var buff=BuffConfigurator.New("QqyxPsion.MythicBuff."+id,BuffGuid(power.Rank))
                .SetDisplayName(PsionClass.L("MythicAzata.Buff."+id,power.En,power.Zh))
                .SetDescription(PsionClass.L("MythicAzata.BuffDesc."+id,en,zh))
                .SetIcon(icon).OnConfigure(bp=>bp.Stacking=StackingType.Replace);
            if (id is Strike or Swerve or Heart) buff.AddComponent(new QqyxAzataReroll { PowerId=id });
            else if (id==Dance) buff.AddComponent(new QqyxAzataBAB());
            else if (id==Time) buff.AddComponent(new QqyxAzataTimeBuff());
            else foreach(var stat in Scores) buff.AddComponent(new AddContextStatBonus { Stat=stat,
                Descriptor=AzataMysticDescriptor.Value, Multiplier=1,
                Value=new ContextValue { ValueType=ContextValueType.Shared, ValueShared=AbilitySharedValue.StatBonus } });
            buff.Configure();
            PsionL4Attack.Ability(id,power.Guid,power.En,power.Zh,
                "Azata–Psion merged book only. Personal; 1 round per manifester level. "+en,
                "灵使与心灵术士合书专属。个人；持续每显能者等级 1 轮。"+zh,
                icon,AbilityRange.Personal,false).SetCanTargetSelf(true)
                .AddComponent(PsionL4Attack.Mark(id)).AddComponent(PsionL4Attack.Run(new QqyxAzataManifestEffect()))
                .OnConfigure(bp=>bp.LocalizedDuration=PsionClass.L("MythicAzata.Duration","1 round / manifester level","每显能者等级 1 轮"))
                .Configure();
        }
        if (Powers.Any(p=>!p.TryAbility(out _)) ||
            PsionLearning.AllPowers.Select(p=>p.Guid).Distinct(StringComparer.Ordinal).Count()!=PsionLearning.AllPowers.Length)
            throw new InvalidOperationException("Azata merged-book powers: incomplete registration or duplicate GUID.");
        Ready=true;
    }
}

// A single, signed native reroll contribution per qualified check. Opposite sources cancel through
// RuleRollDice.AddReroll; the engine handles history, critical confirmations, and natural 1/20.
[TypeId("cf349dbfdb67428b9f2a15df5029ab29")]
public sealed class QqyxAzataReroll : UnitFactComponentDelegate, IGlobalRulebookHandler<RuleRollD20> {
    public string PowerId;
    public void OnEventAboutToTrigger(RuleRollD20 evt) {
        if(evt.IsFake || evt.Initiator==null) return;
        var outer=Rulebook.CurrentContext.PreviousEvent;
        bool matches=PowerId switch {
            PsionAzataMythicBook.Strike => outer is RuleAttackRoll a && !a.IsFake && a.Initiator==Owner && a.Initiator==evt.Initiator,
            PsionAzataMythicBook.Swerve => outer is RuleAttackRoll a && !a.IsFake && a.Target==Owner && a.Initiator==evt.Initiator && Owner.IsEnemy(a.Initiator),
            PsionAzataMythicBook.Heart => outer is RuleSavingThrow s && s.Initiator==Owner && s.Initiator==evt.Initiator && ReferenceEquals(s.D20,evt),
            _=>false,
        };
        if(!matches)return;
        int number=Fact.MaybeContext?[AbilitySharedValue.StatBonus]??0;
        if(number>0)evt.AddReroll(number,PowerId!=PsionAzataMythicBook.Swerve,Fact);
    }
    public void OnEventDidTrigger(RuleRollD20 evt) { }
}

[TypeId("debc665a33d94f748bc049d668990ca5")]
public sealed class QqyxAzataManifestEffect : ContextAction {
    public override string GetCaption() => "Manifest an Azata merged-book power";
    public override void RunAction() {
        // Keep the registered blueprints for save compatibility, but a disabled ruleset
        // cannot produce new buffs via a restored delayed or otherwise stale cast.
        if(!Main.ExpandedPsionicsEnabled)return;
        var cast=Context?.SourceAbilityContext;
        if(cast?.MaybeCaster is not { } caster || Target?.Unit!=caster ||
            !PsionicHarmonyPatches.TryGetPlan(cast,out var plan) || !PsionAzataMythicBook.IsExclusive(plan.Power.Id))return;
        int extra=plan.Cost-plan.Power.BaseCost;
        // Shared values travel with this individual buff context, not a mutable blueprint or the HUD's next-cast settings.
        Context[AbilitySharedValue.StatBonus]=plan.Power.Id switch {
            PsionAzataMythicBook.Dance=>extra/2, PsionAzataMythicBook.Prism=>6+extra/2, PsionAzataMythicBook.Time=>PsionAzataTimeActions.ExtraActions(extra), _=>PsionAzataMythicBook.Rerolls(extra)
        };
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(PsionAzataMythicBook.BuffGuid(plan.PowerLevel)),
            UseDurationSeconds=true, DurationSeconds=6f*plan.Source.ManifesterLevel
        },plan.Power).RunAction();
    }
}

[TypeId("c61d7ac53bf041ab992461a879bd50b8")]
public sealed class QqyxAzataBAB : UnitFactComponentDelegate, IOwnerGainLevelHandler {
    private sealed class Subscription {
        internal ModifiableValue Stat;
        internal Action<ModifiableValue,int> Changed;
    }
    private static readonly ConditionalWeakTable<object,Subscription> Active=new();
    public override void OnTurnOn() {
        var owner=Owner;
        var stat=owner.Stats.BaseAttackBonus;
        var runtime=Runtime;
        var fact=Fact;
        var extra=fact.MaybeContext?[AbilitySharedValue.StatBonus]??0;
        Stop(runtime);
        bool busy=false;
        void Refresh(ModifiableValue _,int __) {
            if(busy) return;
            busy=true;
            try {
                int otherFloors=0,previous=0;
                foreach(var m in stat.Modifiers) {
                    if(m.Source==fact && m.SourceComponent==runtime.SourceBlueprintComponentName) previous+=m.ModValue;
                    else if(m.ModValue>0 && m.Source?.BlueprintComponents.Any(b=>b is RaiseBAB && b.name==m.SourceComponent)==true) otherFloors+=m.ModValue;
                }
                int needed=extra+Math.Max(0,owner.Progression.CharacterLevel-stat.BaseValue-otherFloors);
                if(needed==previous)return;
                stat.RemoveModifiersFrom(runtime);
                if(needed>0)stat.AddModifierUnique(needed,runtime,ModifierDescriptor.None);
            } finally { busy=false; }
        }
        Active.Add(runtime,new Subscription {Stat=stat,Changed=Refresh});
        stat.OnChanged+=Refresh;
        Refresh(stat,0);
    }
    public void HandleUnitGainLevel() { if(Active.TryGetValue(Runtime,out var sub))sub.Changed(sub.Stat,0); }
    public override void OnPostLoad() { if(Fact is Buff {Active:true,IsSuppressed:false})OnTurnOn(); }
    public override void OnTurnOff() {Stop(Runtime);Owner.Stats.BaseAttackBonus.RemoveModifiersFrom(Runtime);}
    private static void Stop(object runtime) {
        if(!Active.TryGetValue(runtime,out var old))return;
        old.Stat.OnChanged-=old.Changed;
        Active.Remove(runtime);
    }
}

// Vanilla has Mythic (神话) but no Mystic (神秘). A distinct, nonstacking descriptor must
// coexist with native mythic/enhancement/inherent bonuses, not displace or stack as an untyped bonus.
internal static class AzataMysticDescriptor {
    internal const ModifierDescriptor Value=(ModifierDescriptor)0x515259;
    internal static void Register() {
        if(!ModifierDescriptorComparer.SortedValues.Contains(Value))
            ModifierDescriptorComparer.SortedValues=ModifierDescriptorComparer.SortedValues.Append(Value).ToArray();
    }
    [HarmonyPatch(typeof(ModifierDescriptorComparer),nameof(ModifierDescriptorComparer.Compare))]
    private static class CompareMystic {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(ModifierDescriptor x,ModifierDescriptor y,ref int __result) {
            if(x!=Value && y!=Value)return true;
            __result=x==y?0:x==Value?1:-1;
            return false;
        }
    }
    [HarmonyPatch(typeof(AbilityModifiersStrings),nameof(AbilityModifiersStrings.GetName))]
    private static class Name {
        private static void Postfix(ModifierDescriptor descriptor,ref string __result) {
            if(descriptor==Value)__result=PsionClass.Text("Mystic bonus","神秘加值");
        }
    }
    [HarmonyPatch(typeof(AbilityModifiersStrings),nameof(AbilityModifiersStrings.GetDescription))]
    private static class Description {
        private static void Postfix(ModifierDescriptor descriptor,ref string __result) {
            if(descriptor==Value)__result=PsionClass.Text("Mystic bonuses do not stack with one another.","神秘加值彼此不叠加，取其中的最高值。");
        }
    }
}
