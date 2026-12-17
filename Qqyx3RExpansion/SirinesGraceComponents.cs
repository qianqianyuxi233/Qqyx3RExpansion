using System;
using System.Runtime.CompilerServices;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;

namespace Qqyx3RExpansion;

// A real, sourced Deflection modifier is used by both the character sheet and
// attack rolls. Track modified Charisma, including this buff's own enhancement.
[AllowedOn(typeof(BlueprintUnitFact), false)]
[TypeId("ac7c5564152c4e528632744d5cad48a2")]
public class SirinesGraceCharismaToAC : UnitFactComponentDelegate {
    public ModifierDescriptor Descriptor = ModifierDescriptor.Deflection;

    private sealed class Subscription {
        public ModifiableValue Attribute;
        public Action<ModifiableValue,int> Refresh;
    }

    // Blueprint component objects are shared; callbacks belong to a runtime fact.
    private static readonly ConditionalWeakTable<object,Subscription> Active = new();

    public override void OnTurnOn() {
        var attribute = Owner?.Stats.Charisma;
        var ac = Owner?.Stats.AC;
        if (attribute == null || ac == null) return;
        var runtime = Runtime;
        StopWatching(runtime);
        void Refresh(ModifiableValue _, int __) {
            ac.RemoveModifiersFrom(runtime);
            int bonus = Math.Max(0,attribute.Bonus);
            if (bonus > 0) ac.AddModifierUnique(bonus,runtime,Descriptor);
        }
        Active.Add(runtime,new Subscription { Attribute=attribute, Refresh=Refresh });
        attribute.OnChanged += Refresh;
        Refresh(attribute,0);
    }

    public override void OnTurnOff() {
        var runtime = Runtime;
        StopWatching(runtime);
        Owner?.Stats.AC.RemoveModifiersFrom(runtime);
    }

    public override void OnPostLoad() {
        if (Fact is Buff { Active:true, IsSuppressed:false }) OnTurnOn();
    }

    private static void StopWatching(object runtime) {
        if (!Active.TryGetValue(runtime,out var subscription)) return;
        subscription.Attribute.OnChanged -= subscription.Refresh;
        Active.Remove(runtime);
    }
}
