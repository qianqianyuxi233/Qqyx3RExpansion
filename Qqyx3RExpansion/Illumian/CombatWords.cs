using BlueprintCore.Blueprints.Configurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Actions;
using QqyxCore.Reactions;
namespace Qqyx3RExpansion.Illumian;

public enum CombatWord { FocusWis, Cure, Inflict, Smite, Agility, Insight, Save, Strike }
internal static partial class IllumianRace {
    static partial void ConfigureCombatWords()=>IllumianCombat.Configure();
}
internal static partial class IllumianCombat {
    internal static readonly Dictionary<(CombatWord,int),BlueprintBuff> Effects=new();
    internal static readonly Dictionary<int,BlueprintAbilityResource> Daily=new();
    internal static readonly Dictionary<int,BlueprintAbility> Actions=new();
    internal static (Rune a,Rune b) Pair(CombatWord w)=>w switch{
        CombatWord.FocusWis=>(Rune.Aesh,Rune.Hoon),
        CombatWord.Cure or CombatWord.Inflict=>(Rune.Hoon,Rune.Krau),
        CombatWord.Smite=>(Rune.Hoon,Rune.Vaul),CombatWord.Agility=>(Rune.Hoon,Rune.Uur),
        CombatWord.Insight=>(Rune.Aesh,Rune.Vaul),CombatWord.Save=>(Rune.Krau,Rune.Vaul),
        CombatWord.Strike=>(Rune.Uur,Rune.Vaul),_=>throw new ArgumentOutOfRangeException()};
    internal static bool IsChannel(CombatWord w)=>w<=CombatWord.Inflict;
    internal static bool IsImmediate(CombatWord w)=>w==CombatWord.Save||w==CombatWord.Strike;
    static int Key(CombatWord w){var p=Pair(w);return IllumianRace.Key(p.a,p.b);}
    internal static bool Owned(UnitEntityData u,CombatWord w){var p=Pair(w);return IllumianRace.HasWord(u,p.a,p.b);}
    internal static void Configure(){
        foreach(var family in ((CombatWord[])Enum.GetValues(typeof(CombatWord))).GroupBy(Key)){
            var f=family.First(); var pair=Pair(f); var word=IllumianRace.GetWord(pair.a,pair.b);
            var data=IllumianText.Word(pair.a,pair.b); var rootKey="Combat."+family.Key;
            var res=AbilityResourceConfigurator.New("QqyxIllumian."+rootKey+".Charges",IllumianRace.Id(rootKey+".Charges"))
                .SetMaxAmount(ResourceAmountBuilder.New(2)).Configure();
            Daily[family.Key]=res;
            var choices=new List<BlueprintAbility>();
            foreach(var w in family)foreach(var level in IsChannel(w)?new[]{0}:Enumerable.Range(1,10)){
                var k="Combat."+w+"."+level;
                var suffix=w switch{CombatWord.Cure=>" · 正能量",CombatWord.Inflict=>" · 负能量",CombatWord.FocusWis=>"",_=>" · "+level+"环"};
                var es=w switch{CombatWord.Cure=>" · positive",CombatWord.Inflict=>" · negative",CombatWord.FocusWis=>"",_=>" · level "+level};
                var name=IllumianRace.L(k+".N",data.nameEN+es,data.nameZH+suffix);
                var desc=IllumianRace.L(k+".D",data.en,data.zh);
                var buff=BuffConfigurator.New("QqyxIllumian."+k+".Buff",IllumianRace.Id(k+".Buff"))
                    .SetDisplayName(name).SetDescription(desc).SetIcon(word.Icon)
                    .AddComponent(new IllumianCombatEffect{Word=w,Level=level}).Configure();
                Effects[(w,level)]=buff;
                var cfg=AbilityConfigurator.New("QqyxIllumian."+k,IllumianRace.Id(k)).SetDisplayName(name).SetDescription(desc)
                    .SetIcon(word.Icon).SetType(AbilityType.Supernatural).SetActionType(UnitCommand.CommandType.Swift)
                    .SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
                    .AddAbilityResourceLogic(amount:1,requiredResource:res,isSpendResource:false)
                    .AddComponent(new IllumianWordRestriction{Word=w,Level=level})
                    .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new IllumianWordAction{Word=w,Level=level}}}})
                    .OnConfigure(b=>{b.SpellResistance=false;b.m_AutoUseIsForbidden=true;});
                if(IsImmediate(w))cfg.AddComponent(ReactionApi.Immediate(ReactionTrigger.TargetedAttack|ReactionTrigger.AllyTargetedAttack|ReactionTrigger.EnemySpell,true));
                choices.Add(cfg.Configure());
            }
            if(!IsChannel(f)){
                var pick=AbilityConfigurator.New("QqyxIllumian."+rootKey+".Funding",IllumianRace.Id(rootKey+".Funding"))
                    .SetDisplayName(IllumianRace.L("Combat.Book.N","Funding spellbook","供能法术书"))
                    .SetDescription(IllumianRace.L("Combat.Book.D","Free: cycle through owned spellbooks or use automatic selection. A selected book is never silently replaced by another. No slot or daily use is spent by this setting.","自由动作：在持有的法术书与自动选择之间切换。指定后，所选法术书没有对应槽位时，绝不会扣用另一本法术书。切换不消耗法术位或每日次数。"))
                    .SetIcon(word.Icon).SetType(AbilityType.Extraordinary).SetActionType(UnitCommand.CommandType.Free).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
                    .AddComponent(new AbilityEffectRunAction{Actions=new ActionList{Actions=new GameAction[]{new IllumianSelectBook()}}})
                    .OnConfigure(b=>{b.SpellResistance=false;b.m_AutoUseIsForbidden=true;}).Configure();
                choices.Add(pick);BookPickers.Add(pick);
            }
            BlueprintAbility root;
            if(choices.Count==1)root=choices[0];else{
                root=AbilityConfigurator.New("QqyxIllumian."+rootKey+".Menu",IllumianRace.Id(rootKey+".Menu"))
                    .SetDisplayName(word.m_DisplayName).SetDescription(word.m_Description).SetIcon(word.Icon)
                    .SetType(AbilityType.Supernatural).SetActionType(UnitCommand.CommandType.Swift).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
                    .AddComponent(new AbilityVariants{m_Variants=choices.Select(b=>b.ToReference<BlueprintAbilityReference>()).ToArray()})
                    .OnConfigure(b=>{b.SpellResistance=false;b.m_AutoUseIsForbidden=true;}).Configure();
                foreach(var c in choices)c.m_Parent=root.ToReference<BlueprintAbilityReference>();
            }
            Actions[family.Key]=root;
            FeatureConfigurator.For(word).AddComponent(IllumianRace.Grant(root)).AddAbilityResources(resource:res,restoreAmount:true).Configure();
        }
    }
    internal static bool Ready(UnitEntityData unit,CombatWord w,int level)=>Owned(unit,w)&&
        (unit.Get<IllumianSlots>()?.Used??0)<2&&Daily.TryGetValue(Key(w),out var pool)&&unit.Resources.ContainsResource(pool)&&unit.Resources.GetResourceAmount(pool)>0&&
        TryQuote(unit,w,level)!=null;
    internal static bool Activate(UnitEntityData unit,CombatWord w,int level){
        if(!Ready(unit,w,level)||!Effects.TryGetValue((w,level),out var bp))return false;
        var payment=TryQuote(unit,w,level);
        if(payment==null||!payment.Spend())return false;
        var daily=Daily[Key(w)];var ledger=unit.Ensure<IllumianSlots>(); bool charged=false,ok=false;
        try{
            unit.Resources.Spend(daily,1);ledger.Used++;charged=true;
            var duration=w==CombatWord.Agility?TimeSpan.FromMinutes(level):
                (NineSwords.WhiteRaven.IsTb && unit.IsInCombat?(TimeSpan?)null:TimeSpan.FromSeconds(6));
            var buff=unit.Buffs.AddBuff(bp,unit,duration);
            if(buff==null)return false;
            // All variants and both channel polarities share a single non-stacking effect.
            foreach(var old in unit.Buffs.Enumerable.ToArray())
                if(old!=buff && old.Blueprint.GetComponent<IllumianCombatEffect>() is {} effect && Key(effect.Word)==Key(w))old.Remove();
            ok=true;return true;
        }finally{if(!ok){if(charged){unit.Resources.Restore(daily,1);ledger.Used--;}payment.Refund();}}
    }
}
[TypeId("7cc4088704cc491fa8becafb51a061e9")]
public sealed class IllumianWordRestriction:BlueprintComponent,IAbilityRestriction{
    public CombatWord Word;public int Level;
    public bool IsAbilityRestrictionPassed(AbilityData ability)=>IllumianCombat.Ready(ability?.Caster?.Unit,Word,Level);
    public string GetAbilityRestrictionUIText()=>IllumianRace.L("Combat.Unavailable","Requires active sigils, a daily use and an eligible fuel source.","需要已唤醒的符文、剩余每日次数及对应的引导次数或未准备法术的法术位。").ToString();
}
[TypeId("abc4cc2af7c641409598e03bc8af8d8d")]
public sealed class IllumianWordAction:ContextAction{
    public CombatWord Word;public int Level;
    public override string GetCaption()=>"Activate illumian word";
    public override void RunAction(){IllumianCombat.Activate(Context?.MaybeCaster,Word,Level);}
}

