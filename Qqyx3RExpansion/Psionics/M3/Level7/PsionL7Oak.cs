using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using System.Runtime.CompilerServices;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL7Oak {
    private const string ImprovedUnarmedStrike="7812ad3672a4b9a4fb894ea402095167";
    internal static void Configure(BuffConfigurator buff) => buff
        .AddComponent(new SpellImmunityToSpellDescriptor { Descriptor=SpellDescriptor.Blindness | SpellDescriptor.Disease | SpellDescriptor.Poison | SpellDescriptor.Stun })
        .AddComponent(new BuffDescriptorImmunity { Descriptor=SpellDescriptor.Blindness | SpellDescriptor.Disease | SpellDescriptor.Poison | SpellDescriptor.Stun })
        .AddComponent(new AddConditionImmunity { Condition=UnitCondition.Blindness })
        .AddComponent(new AddConditionImmunity { Condition=UnitCondition.Stunned })
        .AddComponent(new AddImmunityToAbilityScoreDamage { Drain=false,StatTypes=Array.Empty<StatType>() })
        .AddComponent(new AddDamageResistancePhysical { Value=10, BypassedByForm=true, Form=PhysicalDamageForm.Slashing })
        .AddComponent(new QqyxOakNaturalArmor())
        .AddComponent(new AddStatBonus { Stat=StatType.Strength, Descriptor=ModifierDescriptor.Enhancement,Value=4 })
        .AddComponent(new AddStatBonus { Stat=StatType.Dexterity, Descriptor=ModifierDescriptor.UntypedStackable,Value=-2 })
        .AddComponent(new PsionDecelerationSpeedRefresh())
        .AddComponent(new ArmorCheckPenaltyIncrease { Bonus=4 })
        .AddComponent(new ArcaneSpellFailureIncrease { Bonus=25,Universal=true })
        .AddComponent(new AddEnergyVulnerability { Type=DamageEnergyType.Fire })
        .AddComponent(new QqyxOakCold())
        .AddComponent(new AddFacts { m_Facts=new[] { BlueprintTool.GetRef<BlueprintUnitFactReference>(ImprovedUnarmedStrike) } })
        .Configure();

    [HarmonyPatch(typeof(AbilityData),nameof(AbilityData.CanTarget),typeof(TargetWrapper))]
    private static class OakCannotDrink {
        private static void Postfix(AbilityData __instance,ref bool __result) {
            if(__result && __instance.SourceItemUsableBlueprint?.Type==UsableItemType.Potion &&
                PsionL7.Active(__instance.Caster?.Unit,PsionL7.OakBuff))__result=false;
        }
    }
    [HarmonyPatch(typeof(RuleCalculateWeaponStats),nameof(RuleCalculateWeaponStats.OnTrigger))]
    private static class OakFists {
        private static void Postfix(RuleCalculateWeaponStats __instance) {
            var unit=__instance.Initiator;
            if(__instance.Weapon?.Blueprint.Category!=WeaponCategory.UnarmedStrike || __instance.DamageDescription.Count==0 ||
                !PsionL7.Active(unit,PsionL7.OakBuff))return;
            var main=__instance.DamageDescription[0];
            main.TypeDescription.Physical.Form=PhysicalDamageForm.Bludgeoning;
            var dice=unit.State.Size switch {
                Size.Fine or Size.Diminutive=>new DiceFormula(1,DiceType.D2),
                Size.Tiny=>new DiceFormula(1,DiceType.D3),
                Size.Small=>new DiceFormula(1,DiceType.D4),
                Size.Large=>new DiceFormula(1,DiceType.D8),
                Size.Huge=>new DiceFormula(2,DiceType.D6),
                Size.Gargantuan=>new DiceFormula(3,DiceType.D6),
                Size.Colossal=>new DiceFormula(4,DiceType.D6),
                _=>new DiceFormula(1,DiceType.D6),
            };
            main.SetDice(new ModifiableDiceFormula(dice));
        }
    }
}

public sealed class QqyxOakCold : UnitFactComponentDelegate,ITargetRulebookHandler<RuleCalculateDamage>,IRulebookHandler<RuleCalculateDamage>,
    ISubscriber,ITargetRulebookSubscriber {
    public void OnEventAboutToTrigger(RuleCalculateDamage evt) {
        foreach(var damage in evt.DamageBundle)
            if(damage is EnergyDamage energy && energy.EnergyType==DamageEnergyType.Cold)damage.Durability=.5f;
    }
    public void OnEventDidTrigger(RuleCalculateDamage evt) { }
}
public sealed class QqyxOakNaturalArmor : UnitFactComponentDelegate {
    // Callbacks belong to the runtime fact, not the shared blueprint delegate.
    private sealed class Subscription {
        internal ModifiableValue AC;
        internal Action<ModifiableValue,int> Handler;
    }
    private static readonly ConditionalWeakTable<Kingmaker.EntitySystem.EntityFactComponent,Subscription> subscriptions = new();
    [ThreadStatic] private static bool refreshing;
    public override void OnTurnOn() {
        var runtime=Runtime;
        var ac=Owner.Stats.AC;
        if(subscriptions.TryGetValue(runtime,out var prior)) {
            prior.AC.OnChanged-=prior.Handler;
            subscriptions.Remove(runtime);
        }
        Action<ModifiableValue,int> handler=(value,previous)=>{
            using(runtime.RequestEventContext()) Changed(value,previous);
        };
        subscriptions.Add(runtime,new Subscription { AC=ac,Handler=handler });
        ac.OnChanged+=handler;
        Changed(ac,0);
    }
    public override void OnTurnOff() {
        var runtime=Runtime;
        if(subscriptions.TryGetValue(runtime,out var prior)) {
            prior.AC.OnChanged-=prior.Handler;
            subscriptions.Remove(runtime);
        }
        Owner.Stats.AC.RemoveModifiersFrom(runtime);
    }
    private void Changed(ModifiableValue value,int previous) {
        if(refreshing)return;
        refreshing=true;
        try {
            var native=value.GetModifiers(ModifierDescriptor.NaturalArmor) ?? Array.Empty<ModifiableValue.Modifier>();
            int existing=native.Where(x=>x.Source!=Fact && x.ModValue>0).Sum(x=>x.ModValue)
                +(value.GetModifiers(ModifierDescriptor.NaturalArmorForm) ?? Array.Empty<ModifiableValue.Modifier>()).Select(x=>x.ModValue).DefaultIfEmpty().Max();
            int needed=Math.Max(0,5-existing);
            int current=native.Where(x=>x.Source==Fact).Sum(x=>x.ModValue);
            if(needed==current)return;
            value.RemoveModifiersFrom(Runtime);
            if(needed>0)value.AddModifierUnique(needed,Runtime,ModifierDescriptor.NaturalArmor);
        } finally { refreshing=false; }
    }
}

