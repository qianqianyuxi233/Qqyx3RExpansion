using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
namespace Qqyx3RExpansion.Illumian;

[TypeId("a81d84b68e724b25bea253d17618b601")]
public sealed class IllumianCombatEffect:UnitBuffComponentDelegate,
 IInitiatorRulebookHandler<RuleCalculateWeaponStats>,ITargetRulebookHandler<RuleCalculateAC>,
 IInitiatorRulebookHandler<RuleHealDamage>,IInitiatorRulebookHandler<RulePrepareDamage>,
 IInitiatorRulebookHandler<RuleSavingThrow>,IInitiatorRulebookHandler<RuleSpellResistanceCheck>,
 IInitiatorRulebookHandler<RuleCalculateAttackBonus>,
 ITurnBasedModeHandler,IUnitCombatHandler,ITurnBasedModeEnabledHandler {
    static readonly Func<TurnBased.Controllers.TurnController,bool> IsPrivateTurn=HarmonyLib.AccessTools.MethodDelegate<Func<TurnBased.Controllers.TurnController,bool>>(HarmonyLib.AccessTools.Method(typeof(Psionics.PsionL6Temporal),"IsPrivate"));
    static readonly Lazy<Kingmaker.Blueprints.Classes.BlueprintFeature> Focus=new(()=>BlueprintCore.Utils.BlueprintTool.Get<Kingmaker.Blueprints.Classes.BlueprintFeature>(BlueprintCore.Blueprints.References.ParametrizedFeatureRefs.WeaponFocus.ToString()));
    static bool Focused(UnitEntityData owner,WeaponCategory cat)=>Focus.Value!=null&&owner.Descriptor.Progression.Features.Enumerable.Any(f=>f.IsActive&&f.Blueprint==Focus.Value&&f.Param.WeaponCategory==cat);
    public CombatWord Word;public int Level;
    bool Allowed=>!Buff.IsSuppressed&&IllumianCombat.Owned(Owner,Word);
    // Native turn start, not global round tick (initiative matters); live-clock expiry set on application.
    public void HandleTurnStarted(UnitEntityData unit){
        if(Word==CombatWord.Agility||unit!=Owner)return;
        var turn=Kingmaker.Game.Instance?.TurnBasedCombatController?.CurrentTurn;
        if(turn!=null&&(QqyxCore.Reactions.ReactionApi.IsControlTurn(turn)||Reactions.ReactionRuntime.IsControlTurn(turn)||IsPrivateTurn(turn)))return;
        Buff.Remove();
    }
    public void HandleUnitLeaveCombat(UnitEntityData u){if(u==Owner&&Word!=CombatWord.Agility)Buff.Remove();}
    public void HandleUnitJoinCombat(UnitEntityData u){}
    public void HandleTurnBasedModeStateChanged(bool enabled){if(!enabled&&Word!=CombatWord.Agility)Buff.Remove();}
    public void UpdateMandatoryTurnBasedModeState(){}
    public void HandleSurpriseRoundStarted(){}
    public void HandleRoundStarted(int round){}
    public void HandleUnitControlChanged(UnitEntityData u){}
    public void HandleUnitNotSurprised(UnitEntityData u,RuleSkillCheck check){}

    public void OnEventAboutToTrigger(RuleCalculateWeaponStats e){
        if(Word is not (CombatWord.FocusWis or CombatWord.Insight)||!Allowed||e.Weapon==null||
            !Focused(Owner,e.Weapon.Blueprint.Category))return;
        if(Word==CombatWord.FocusWis)e.AddDamageModifier(Owner.Stats.Wisdom.Bonus,Fact,ModifierDescriptor.UntypedStackable);
        else e.AddDamageModifier(Level,Fact,ModifierDescriptor.Insight);
    }
    public void OnEventDidTrigger(RuleCalculateWeaponStats e){}
    public void OnEventAboutToTrigger(RuleCalculateAC e){if(Word==CombatWord.Insight&&Allowed)e.AddModifier(Level,Fact,ModifierDescriptor.Insight);}
    public void OnEventDidTrigger(RuleCalculateAC e){}
    public void OnEventAboutToTrigger(RuleSavingThrow e){
        if(Word!=CombatWord.Agility||!Allowed||Owner.State.IsDead)return;
        if(e.Type==SavingThrowType.Reflex)e.AddModifier(Owner.Stats.Wisdom.Bonus,Fact,ModifierDescriptor.Insight);
    }
    public void OnEventDidTrigger(RuleSavingThrow e){}
    public void OnEventAboutToTrigger(RuleSpellResistanceCheck e){if(Word!=CombatWord.Agility||!Allowed||e.Context?.MaybeCaster!=Owner||e.Context.SourceAbilityContext?.Ability is not {} a||a.Blueprint.Type!=AbilityType.Spell||a.SourceItem!=null||Psionics.PsionicAbilityAdapter.Mark(a)!=null)return;
        var replacement=Owner.Get<Kingmaker.UnitLogic.Parts.UnitPartSpellResistanceCheckReplace>();
        if(replacement!=null&&replacement.Progression.CalculateValue(Owner.Stats.GetStat(replacement.StatType).ModifiedValue)>e.Context.Params.CasterLevel)return;
        e.AddSpellPenetration(Owner.Stats.Dexterity.Bonus,ModifierDescriptor.Insight);}
    public void OnEventDidTrigger(RuleSpellResistanceCheck e){}

    internal static bool SpellFamily(MechanicsContext ctx,bool cure){
        var cast=ctx?.SourceAbilityContext?.Ability;
        if(cast==null||cast.SourceItem!=null||cast.SourceItemForTouch!=null||cast.Blueprint.Type!=AbilityType.Spell||
            Psionics.PsionicAbilityAdapter.Mark(cast)!=null)return false;
        var ids=cure?IllumianCombat.CureSpells:IllumianCombat.InflictSpells;
        return ids.Contains(cast.Blueprint.AssetGuid.ToString())||ctx.SourceAbility!=null&&ids.Contains(ctx.SourceAbility.AssetGuid.ToString());
    }
    public void OnEventAboutToTrigger(RuleHealDamage e){
        if(Word is not(CombatWord.Cure or CombatWord.Inflict)||!Allowed||!SpellFamily(e.Reason.Context,Word==CombatWord.Cure))return;
        var dice=e.HealFormula.ModifiedValue;
        if(dice.Dice==DiceType.D8)e.HealFormula.Modify(new DiceFormula(dice.Rolls+1,DiceType.D8),Fact);
        else e.AdditionalBonus.Add(ModifierDescriptor.UntypedStackable,RulebookEvent.Dice.D(new DiceFormula(1,DiceType.D8)));
    }
    public void OnEventDidTrigger(RuleHealDamage e){}
    public void OnEventAboutToTrigger(RulePrepareDamage e){
        if(Word is not (CombatWord.Cure or CombatWord.Inflict or CombatWord.Smite)||!Allowed||e.ParentRule.IsFake)return;
        if(Word is (CombatWord.Cure or CombatWord.Inflict) && SpellFamily(e.ParentRule.Reason.Context,Word==CombatWord.Cure)){
            var energy=Word==CombatWord.Cure?DamageEnergyType.PositiveEnergy:DamageEnergyType.NegativeEnergy;
            var dmg=e.DamageBundle.OfType<EnergyDamage>().FirstOrDefault(x=>x.EnergyType==energy);
            if(dmg!=null){var dice=dmg.Dice.ModifiedValue;
                if(dice.Dice==DiceType.D8)dmg.Dice.Modify(new DiceFormula(dice.Rolls+1,DiceType.D8),Fact);
                else e.Add(new EnergyDamage(new DiceFormula(1,DiceType.D8),0,energy){SourceFact=Fact});}
        }else if(Word==CombatWord.Smite&&e.DamageBundle.WeaponDamage!=null&&
            IllumianCombat.Smiting(Owner,e.Target,e.DamageBundle.Weapon,true,e.ParentRule.AttackRoll))
            e.DamageBundle.WeaponDamage.AddModifierTargetRelated(Level,Fact);
    }
    public void OnEventDidTrigger(RulePrepareDamage e){
        if(Word!=CombatWord.Strike||!Allowed||e.ParentRule.IsFake)return;
        var attack=e.ParentRule.AttackRoll;
        // Native sneak packet only exists after RulePrepareDamage.OnTrigger. Never infer sneak from flanking.
        var sneak=e.ParentRule.DisablePrecisionDamage||attack?.FortificationNegatesSneakAttack==true?
            null:e.DamageBundle.FirstOrDefault(d=>d.Sneak&&d.Precision);
        var fist=e.DamageBundle.Weapon?.Blueprint.Category==WeaponCategory.UnarmedStrike && e.DamageBundle.WeaponDamage!=null &&
            attack is {IsHit:true,IsFake:false}&&attack.Target==e.Target;
        if(!fist&&sneak==null)return;
        var baseD=fist?e.DamageBundle.WeaponDamage:sneak;
        var added=baseD.CreateTypeDescription().CreateDamage(new DiceFormula(Level,DiceType.D6),0);
        added.SourceFact=Fact;added.Precision=!fist;added.Sneak=!fist;added.CriticalModifier=1;e.Add(added);
    }
    public void OnEventAboutToTrigger(RuleCalculateAttackBonus e){if(Word==CombatWord.Smite&&Allowed&&
        IllumianCombat.Smiting(Owner,e.Target,e.Weapon,false,Rulebook.CurrentContext?.PreviousEvent as RuleAttackRoll))e.AddModifier(Level,Fact,ModifierDescriptor.UntypedStackable);}
    public void OnEventDidTrigger(RuleCalculateAttackBonus e){}
}
internal static partial class IllumianCombat {
    // Native PF turning has neither the 3.5 turning check nor turning HD; never invent extra DC.
    internal static bool Smiting(UnitEntityData u,UnitEntityData target,Kingmaker.Items.ItemEntityWeapon weapon,bool damage,RuleAttackRoll roll){
        if(u==null||target==null||weapon==null)return false;
        if(damage&&u.Get<Kingmaker.UnitLogic.Parts.UnitPartDisableBonusForDamage>()?.DisableAdditionalDamage==true)return false;
        // Crusader smite is consumed on initiating the attack and has no target buff. Consult
        // its actual committed native attack record, not an "armed" guess or a character name.
        if(roll is {IsFake:false} &&roll.Initiator==u&&roll.Target==target&&roll.Weapon==weapon&&
            roll.RuleAttackWithWeapon is {} swing && CrusaderSmite(swing))return true;
        foreach(var buff in target.Buffs.Enumerable){
            if(buff.IsSuppressed||!buff.IsActive||!SmiteBuffs.Contains(buff.Blueprint.AssetGuid.ToString())||buff.Context?.MaybeCaster is not {} source)continue;
            if(damage){
                var x=buff.Blueprint.GetComponent<Kingmaker.Designers.Mechanics.Buffs.DamageBonusAgainstTarget>();
                if(x!=null&&(x.CheckCaster&&source==u))return true;
            }else{
                var x=buff.Blueprint.GetComponent<Kingmaker.Designers.Mechanics.Buffs.AttackBonusAgainstTarget>();
                if(x!=null&&(x.CheckCaster&&source==u)&&
                    (!x.CheckRangeType||x.RangeType.IsSuitableWeapon(weapon.Blueprint)))return true;
            }
        }
        return false;
    }
    static readonly Lazy<Func<RuleAttackWithWeapon,bool>> CrusaderLookup=new(()=>{
        var field=typeof(NineSwords.CrusaderCareerFeatures).GetField("Marked",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        if(field==null)return _=>false;
        var member=field.FieldType.GetMethod("TryGetValue");
        var arg=System.Linq.Expressions.Expression.Parameter(typeof(RuleAttackWithWeapon),"attack");
        var mark=System.Linq.Expressions.Expression.Variable(field.FieldType.GetGenericArguments()[1],"mark");
        var read=System.Linq.Expressions.Expression.Call(System.Linq.Expressions.Expression.Field(null,field),member,arg,mark);
        return System.Linq.Expressions.Expression.Lambda<Func<RuleAttackWithWeapon,bool>>(
            System.Linq.Expressions.Expression.Block(new[]{mark},read),arg).Compile();
    });
    static bool CrusaderSmite(RuleAttackWithWeapon attack)=>CrusaderLookup.Value(attack);
    static readonly HashSet<string> SmiteBuffs=new(){"b6570b8cbb32eaf4ca8255d0ec3310b0","dcca80992e4140d4bf47029ad101a10a","161051816b1530843a8096167be9b8a7","db4abdd3a772eec4c97048c1cf4b7417","a9035e49d6d79a64eaec321f2cb629a8","114af78efc58e5a4c86bb12ee1d907cc","ac3c66782859eb84692a8782320ffd2c","c09d87fb8a5742499d6b820a0e700504"};
    // Identifiers of native cast, sticky delivery, normal and mass family members, not Heal/Harm,
    // potions, channelling, unrelated regeneration, or an arbitrary negative energy source.
    internal static readonly HashSet<string> CureSpells=new(){"0d657aa811b310e4bbd8586e60156a2d","41c9016596fe1de4faf67425ed691203","7d626a2c5eee30b47bbf7fee36d05309","1f173a16120359e41a20fc75bb53d449","0cce61a5e5108114092f9773572c78b8","47808d23c67033d4bbab86a1070fd62f","5590652e1c2225c4ca30c4a699ab3649","1edd1e201a608a24fa1de33d57502244","5d3d689392e4ff740a761ef346815074","fb7e5fe8b5750f9408398d9659b0f98f","1c1ebf5370939a9418da93176cc44cd9","6b90c773a6543dc49b2505858ce33db5","148673963b23fae4f9fcdcc5d67a91cc","571221cc141bc21449ae96b3944652aa","638363b5afb817d4684c021d36279904","6e81a6679a0889a429dec9cedcf3729c","3361c5df793b4c8448756146a88026ad","dd5d65e25a4e8b54a87d976c0a80f5b6","0cea35de4d553cc439ae80b3a8724397","21d02c685b2e64b4f852b3efcb0b5ca6","e84cb97373ca6174397bfe778a039eab","22a5d013be997dd479c19421343cfb00","83d6d8f4c4d296941838086f60485fb7","d43c22896b9ef094fbd5b67689b5410e","44cf8a9f080a23f4689b4bb51e3bdb64","4d616f08e68288f438c8e6ce57672a56","1203e2dab8a593a459c0cc688f568052","586e964c75e0c6a46884a1bea3e05cdf"};
    internal static readonly HashSet<string> InflictSpells=new(){"3cf05ef7606f06446ad357845cb4d430","651110ed4f117a948b41c05c5c7624c0","2737152467af53b4f9800e7a60644bb6","5ee395a2423808c4baf342a4f8395b19","e05c263048e835043bb2784601dca339","e5cb4c4459e437e49a4cd73fde6b9063","e5af3674bb241f14b9a9f6b0c7dc3d27","f6ff156188dc4e44c850179fb19afaf5","9da37873d79ef0a468f969e4e5116ad2","b70d903464a738148a19bed630b91f8c","14d749ecacca90a42b6bf1c3f580bb0c","65f0b63c45ea82a4f8b8325768a3832d","e55f5a1b875a5f242be5b92cf027b69a","03944622fbe04824684ec29ff2cec6a7","89ddb1b4dafc5f541a3dacafbf9ea2dd","b0b8a04a3d74e03489862b03f4e467a6","bd5da98859cf2b3418f6d68ea66cabbe","095eaa846e2a8c343a54e927816e00af","820170444d4d2a14abc480fcbdb49535","aba480ce9381684408290f5434402a32"};
}





