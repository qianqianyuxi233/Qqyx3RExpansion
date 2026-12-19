using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal enum SwordsageFocus { Weapon, Strike, Defense }

internal static partial class SwordsageClassFeatures {
    internal static BlueprintFeature Quick, WisdomAC, WeaponFocus, Insight, Defense, Evasion, ImprovedEvasion, SecondInsight, SecondDefense, DualBoost;
    private static BlueprintFeature NativeWeaponFocus;
    internal static void Configure(ProgressionConfigurator p, string guid) {
        NativeWeaponFocus=BlueprintTool.Get<BlueprintFeature>(ParametrizedFeatureRefs.WeaponFocus.ToString());
        Quick=Feature("quick","迅疾行动","先攻检定获得 +1 加值；贤者之剑达到 5／10／15／20 级时，此加值分别提升至 +2／+3／+4／+5。",SwordsageFeatureMode.Initiative);
        WisdomAC=Feature("wis-ac","感知防御","未穿甲或穿轻甲、未装备盾牌、不处于中度或更重负重时，你将正值的感知调整值加到防御等级。你无法移动或处于无助状态时失去此加值。此效果不与武僧等职业提供的同类感知防御叠加。",SwordsageFeatureMode.WisdomAC);
        WeaponFocus=Feature("weapon-focus","流派专精：武器","在九剑学习页从已习得招式的流派中选择一个。使用该流派偏好武器时命中 +1；不与该武器的武器专攻叠加，也不授予武器熟练。",SwordsageFeatureMode.Weapon);
        Insight=Feature("insight","流派专精：洞察打击","在九剑学习页从已习得招式的流派中选择一个。以贤者之剑的该派攻击型招式造成伤害时，加入正值的感知调整值。",SwordsageFeatureMode.Insight);
        Defense=Feature("defense","流派专精：防御步法","在九剑学习页从已习得招式的流派中选择一个。处于所选流派的步法时，你的强韧、反射和意志豁免均 +2。",SwordsageFeatureMode.Defense);
        SecondInsight=Feature("insight.second","流派专精：第二洞察流派","在九剑学习页为洞察打击额外选择一个流派。",icon:"insight");
        SecondDefense=Feature("defense.second","流派专精：第二防御流派","在九剑学习页为防御步法额外选择一个流派。",icon:"defense");
        Evasion=Feature("evasion","反射闪避","未穿甲或穿轻甲且非无助时，若一次反射豁免成功原本可以使伤害减半，则改为不受伤害。",SwordsageFeatureMode.Evasion);
        ImprovedEvasion=Feature("improved-evasion","精通反射闪避","未穿甲或穿轻甲且非无助时，若一次反射豁免成功原本可以使伤害减半，则成功时不受伤害，失败时也只受一半伤害。");
        DualBoost=Feature("dual-boost","双重强化","每次长休后可用三次。你在自己的回合使用贤者之剑的强化型招式后，可以把另一项已准备且可用的贤者之剑强化作为自由动作发动；两招仍各自消耗。仅在回合制战斗中可用。",SwordsageFeatureMode.DualBoost);
        p.AddToLevelEntry(1,Quick,WeaponFocus).AddToLevelEntry(2,WisdomAC)
            .AddToLevelEntry(4,Insight).AddToLevelEntry(8,Defense).AddToLevelEntry(9,Evasion)
            .AddToLevelEntry(12,SecondInsight).AddToLevelEntry(16,SecondDefense)
            .AddToLevelEntry(17,ImprovedEvasion).AddToLevelEntry(20,DualBoost);
    }

    private static BlueprintFeature Feature(string key,string name,string desc,SwordsageFeatureMode? mode=null,string icon=null) {
        var f=FeatureConfigurator.New("QqyxSwordsage."+key,NineSwordsContent.Id("swordsage.feature."+key))
            .SetDisplayName(WhiteRaven.L("ss."+key,name)).SetDescription(WhiteRaven.L("ss."+key+".desc",desc))
            .SetIcon(NineSwordsArt.Badge("ss-"+(icon??key))).SetIsClassFeature(true).SkipAddToSelections();
        if(mode.HasValue)f.AddComponent(new SwordsageFeatureHandler { Mode=mode.Value });
        return f.Configure();
    }
    internal static bool Has(UnitEntityData u,BlueprintFeature f)=>u!=null && f!=null && u.Descriptor.HasFact(f);
    internal static bool WeaponAlreadyFocused(UnitEntityData u,WeaponCategory cat) =>
        NativeWeaponFocus!=null && u.Descriptor.Progression.Features.Enumerable.Any(x=>x.Blueprint==NativeWeaponFocus && x.Param.WeaponCategory==cat);
    internal static int Limit(UnitEntityData u,SwordsageFocus type)=>type switch {
        SwordsageFocus.Weapon=>Has(u,WeaponFocus)?1:0,
        SwordsageFocus.Strike=>Has(u,Insight)?(Has(u,SecondInsight)?2:1):0,
        _=>Has(u,Defense)?(Has(u,SecondDefense)?2:1):0
    };
    internal static readonly (SwordsageFocus Kind,string Title)[] FocusKinds = {
        (SwordsageFocus.Weapon,"武器"),(SwordsageFocus.Strike,"洞察打击"),(SwordsageFocus.Defense,"防御步法")
    };
    internal static string FlowName(string id)=>NineSwordsIndex.Flows.FirstOrDefault(f=>f.Id==id).Title??id;
    internal static IEnumerable<string> EligibleFlows(UnitEntityData u) =>
        WhiteRaven.Moves.Where(m=>!m.Stance && u.Get<WhiteRavenPart>()?.Knows(new MartialMoveSource(MartialTrack.Swordsage,m.Key))==true)
            .Select(m=>NineSwordsIndex.Canonical(m.Flow)).Where(f=>NineSwordsIndex.HasFlow(MartialTrack.Swordsage,f)).Distinct();
    internal static IEnumerable<string> Choices(UnitEntityData u,SwordsageFocus kind) =>
        (u?.Get<SwordsageFocusPart>()?.Get(kind)??Enumerable.Empty<string>()).Take(Limit(u,kind));
    internal static bool Pick(UnitEntityData u,SwordsageFocus kind,string flow) {
        if(u==null || u.IsInCombat || Choices(u,kind).Count()>=Limit(u,kind) || Choices(u,kind).Contains(flow) ||
           !EligibleFlows(u).Contains(flow))return false;
        return u.Ensure<SwordsageFocusPart>().Pick(kind,flow);
    }
    internal static void DrawFocus(UnitEntityData unit) {
        if(unit==null || unit.IsInCombat)return;
        var flows=EligibleFlows(unit).ToArray();
        foreach(var (kind,title) in FocusKinds) {
            var slots=Limit(unit,kind);
            if(slots==0)continue;
            var active=Choices(unit,kind).ToArray();
            GUILayout.Label($"流派专精 · {title}：{(active.Length==0?"未选择":string.Join("、",active.Select(FlowName)))} ({active.Length}/{slots})");
            if(active.Length>=slots)continue;
            if(!flows.Any(x=>!active.Contains(x))){GUILayout.Label("先习得其他流派的一项贤者之剑招式。");continue;}
            GUILayout.BeginHorizontal();
            foreach(var flow in flows.Where(x=>!active.Contains(x)))
                if(GUILayout.Button(FlowName(flow)))Pick(unit,kind,flow);
            GUILayout.EndHorizontal();
        }
    }

    internal static bool IsType(WhiteRavenMove move,string type) =>
        move!=null && !move.Stance && !move.Reactive && NineSwordsIndex.All.Any(e=>e.Type==type && e.Name==move.Name &&
            NineSwordsIndex.Canonical(e.Flow)==NineSwordsIndex.Canonical(move.Flow));
    internal static bool WillStrike(UnitEntityData u,MartialMoveSource src) =>
        src.Track==MartialTrack.Swordsage && Has(u,Insight) && IsType(WhiteRaven.Find(src.MoveId),"攻击") &&
        Choices(u,SwordsageFocus.Strike).Contains(NineSwordsIndex.Canonical(WhiteRaven.Find(src.MoveId).Flow));
}

[TypeId("9f592ea90493407b975a058d1bd29211")]
public sealed class SwordsageFocusPart : UnitPart {
    [JsonProperty] private Dictionary<SwordsageFocus,List<string>> choices=new();
    internal IEnumerable<string> Get(SwordsageFocus kind)=>choices.TryGetValue(kind,out var list)?list:Enumerable.Empty<string>();
    internal bool Pick(SwordsageFocus kind,string flow) {
        if(!choices.TryGetValue(kind,out var list))choices[kind]=list=new();
        if(list.Contains(flow))return false;
        list.Add(flow);return true;
    }
}

public enum SwordsageFeatureMode { Initiative, WisdomAC, Weapon, Insight, Defense, Evasion, DualBoost }

[AllowedOn(typeof(BlueprintFeature),false)]
[TypeId("bd06dde2836a4f9cb0b50599bf78805f")]
public sealed class SwordsageFeatureHandler : UnitFactComponentDelegate,
    IInitiatorRulebookHandler<RuleInitiativeRoll>, ITargetRulebookHandler<RuleCalculateAC>,
    IInitiatorRulebookHandler<RuleCalculateAttackBonus>, IInitiatorRulebookHandler<RuleSavingThrow>,
    IInitiatorRulebookHandler<RulePrepareDamage>, IInitiatorRulebookHandler<RuleDealDamage> {
    public SwordsageFeatureMode Mode;
    private static bool Light(UnitEntityData u)=>u.Body.Armor?.MaybeArmor?.ArmorType() is not (ArmorProficiencyGroup.Medium or ArmorProficiencyGroup.Heavy);

    public void OnEventAboutToTrigger(RuleInitiativeRoll evt) {}
    public void OnEventDidTrigger(RuleInitiativeRoll evt) {
        if(Mode!=SwordsageFeatureMode.Initiative)return;
        int level=MartialSourceDispatch.ClassLevel(evt.Initiator,MartialTrack.Swordsage);
        if(level>0)evt.Modifier+=Math.Min(5,1+level/5);
    }
    public void OnEventAboutToTrigger(RuleCalculateAC evt) {
        if(Mode!=SwordsageFeatureMode.WisdomAC)return;
        var u=evt.Target;
        if(!Light(u) || u.Body.SecondaryHand.HasShield || u.Descriptor.Encumbrance is Encumbrance.Medium or Encumbrance.Heavy or Encumbrance.Overload ||
           u.Descriptor.State.IsHelpless || !u.State.CanMove)return;
        var wisdom=u.Stats.Wisdom.Bonus;
        if(wisdom<=0)return;
        if(!u.Body.Armor.HasArmor && u.Descriptor.Progression.Features.Enumerable.Any(f=>f.Active &&
            SwordsageClassFeatures.IsNativeWisdomAC(f.Blueprint)))return;
        evt.AddModifier(wisdom,Fact,ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleCalculateAC evt) {}
    public void OnEventAboutToTrigger(RuleCalculateAttackBonus evt) {
        if(Mode!=SwordsageFeatureMode.Weapon || evt.Weapon==null)return;
        var cat=evt.Weapon.Blueprint.Category;
        if(!SwordsageClassFeatures.WeaponAlreadyFocused(evt.Initiator,cat) &&
            SwordsageClassFeatures.Choices(evt.Initiator,SwordsageFocus.Weapon).Any(f=>DisciplineWeapons.IsPreferred(f,cat)))
            evt.AddModifier(1,Fact,ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleCalculateAttackBonus evt) {}

    public void OnEventAboutToTrigger(RuleSavingThrow evt) {
        if(Mode==SwordsageFeatureMode.Evasion) {
            if(evt.Type!=SavingThrowType.Reflex || !Light(evt.Initiator) || evt.Initiator.Descriptor.State.IsHelpless)return;
            evt.Evasion=true;
            if(SwordsageClassFeatures.Has(evt.Initiator,SwordsageClassFeatures.ImprovedEvasion))evt.ImprovedEvasion=true;
        }
        if(Mode!=SwordsageFeatureMode.Defense)return;
        var u=evt.Initiator;
        var flows=SwordsageClassFeatures.Choices(u,SwordsageFocus.Defense).ToArray();
        if(flows.Length>0 && WhiteRaven.Moves.Any(m=>m.Stance && m.Buff!=null && flows.Contains(NineSwordsIndex.Canonical(m.Flow)) &&
             u.Buffs.Enumerable.Any(b=>b.Blueprint==m.Buff && b.Active && !b.IsSuppressed)))
            evt.AddModifier(2,Fact,ModifierDescriptor.UntypedStackable);
    }
    public void OnEventDidTrigger(RuleSavingThrow evt) {}

    public void OnEventAboutToTrigger(RulePrepareDamage evt) {
        if(Mode!=SwordsageFeatureMode.Insight)return;
        var roll=evt.ParentRule.AttackRoll;
        var attack=roll?.RuleAttackWithWeapon;
        if(attack==null || roll.IsFake || !roll.IsHit || attack.SkipMainDamage || evt.DamageBundle.Weapon!=attack.Weapon ||
           evt.ParentRule.Reason?.Rule!=attack || attack.IsAttackOfOpportunity)return;
        var u=evt.Initiator;
        bool scoped=SwordsageStrikeScope.Applies(u);
        if(!scoped && !(WhiteRavenChargeHooks.SwordsageSource(attack) is {} src && SwordsageClassFeatures.WillStrike(u,src)))return;
        if(evt.DamageBundle.FirstOrDefault() is {} first)AddStrikeBonus(u,first);
        if(scoped)SwordsageStrikeScope.MarkWeapon(evt.ParentRule);
    }
    public void OnEventDidTrigger(RulePrepareDamage evt) {}
    public void OnEventAboutToTrigger(RuleDealDamage evt) {
        if(Mode!=SwordsageFeatureMode.Insight || !SwordsageStrikeScope.Applies(evt.Initiator) ||
           SwordsageStrikeScope.HasWeapon(evt) || evt.AttackRoll!=null ||
           (evt.DamageBundle.Weapon!=null && evt.Reason?.Rule is RuleAttackWithWeapon))return;
        if(SwordsageStrikeScope.TakeDirect(evt.Target) && evt.DamageBundle.FirstOrDefault() is {} first)
            AddStrikeBonus(evt.Initiator,first);
    }
    private void AddStrikeBonus(UnitEntityData u,BaseDamage first) {
        if(u.Stats.Wisdom.Bonus>0)first.AddModifier(new Modifier(u.Stats.Wisdom.Bonus,Fact,ModifierDescriptor.UntypedStackable));
    }
    public void OnEventDidTrigger(RuleDealDamage evt) {}
}

[HarmonyPatch(typeof(WhiteRavenRules),nameof(WhiteRavenRules.Use))]
internal static class SwordsageStrikeScope {
    internal sealed class Scope {
        internal readonly UnitEntityData Owner; internal readonly HashSet<UnitEntityData> Direct=new();
        internal readonly HashSet<RuleDealDamage> Weapon=new();
        internal Scope(UnitEntityData owner){Owner=owner;}
    }
    [ThreadStatic] private static Scope current;
    internal static bool Applies(UnitEntityData u)=>current?.Owner==u;
    internal static bool TakeDirect(UnitEntityData target)=>target!=null && current.Owner.IsEnemy(target) && current.Direct.Add(target);
    internal static bool HasWeapon(RuleDealDamage evt)=>current.Weapon.Contains(evt);
    internal static void MarkWeapon(RuleDealDamage evt) { current.Weapon.Add(evt);current.Direct.Add(evt.Target); }
    private static void Prefix(UnitEntityData unit,MartialMoveSource source,out Scope __state) {
        __state=current;
        current=SwordsageClassFeatures.WillStrike(unit,source)?new Scope(unit):null;
    }
    private static void Finalizer(Scope __state)=>current=__state;
    [HarmonyPatch(typeof(RuleCalculateDamage),nameof(RuleCalculateDamage.OnTrigger))]
    private static class FlatStrikeDamage {
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(RuleCalculateDamage __instance) {
            var parent=__instance.ParentRule;
            if(parent!=null && Applies(parent.Initiator) && HasWeapon(parent) &&
               __instance.DamageBundle.WeaponDamage is { IgnoreModifiers:true } replacement)
                replacement.Bonus+=Math.Max(0,parent.Initiator.Stats.Wisdom.Bonus);
        }
    }
}
