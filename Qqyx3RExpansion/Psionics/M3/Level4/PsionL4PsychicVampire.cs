using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static partial class PsionL4Control {
    private static void ConfigureVampire(Sprite icon) {
        Charge = Buff(ChargeBp, Vampire, "Psychic Vampire Charge", "灵能汲取蓄能", icon, new PsionL4VampireCharge());
        const string en = "Charge your hand for a melee touch attack, or charge one equipped natural weapon and deliver it on that weapon's next hit. Fortitude negates. Drain up to 2 PP per ML, destroying those points. If the target has no PP, instead deal 2 damage to the Intelligence, Wisdom or Charisma score you chose.";
        const string zh = "为手掌或一件已装备的天生武器蓄能。手掌通过近战接触命中释放，天生武器通过其下一次攻击命中释放。强韧成功则无效。摧毁目标最多每 ML 2 PP；目标没有 PP 时，改为造成预选的智力、感知或魅力2点属性伤害。";
        Ability(Vampire + ".delivery", VampireTouchBp, "Psychic Vampire: Discharge", "灵能汲取：释放",
            en, zh, icon, AbilityRange.Touch, false).SetType(AbilityType.SpellLike)
            .SetCanTargetEnemies(true).SetLocalizedSavingThrow(SavingThrow.FortNegates)
            .AddComponent(new AbilityDeliverTouch {
                m_TouchWeapon = BlueprintTool.GetRef<BlueprintItemWeaponReference>("bb337517547de1a4189518d404ec49d4"),
            }).AddComponent(Action(new PsionL4VampireDischarge())).Configure();
        Power(Vampire, VampireBp, "Psychic Vampire", "灵能汲取", en, zh, icon, AbilityRange.Touch, false)
            .SetCanTargetEnemies(true).SetCanTargetSelf(true).SetLocalizedSavingThrow(SavingThrow.FortNegates)
            .AddComponent(new PsionL4TargetRestriction { Power = Vampire })
            .AddComponent(Action(new PsionL4VampireArm())).Configure();
    }
}

public sealed class PsionL4VampireArm : ContextAction {
    public override string GetCaption() => "Prepare a native touch charge or charge one natural weapon";
    public override void RunAction() {
        var cast = Context?.SourceAbilityContext; var caster = cast?.MaybeCaster;
        if (caster == null || !PsionicHarmonyPatches.TryGetPlan(cast, out var plan) || plan.MenuOption is < 0 or > 5) return;
        var weapon = plan.MenuOption >= 3 ? PsionL4VampireCharge.NaturalWeapon(caster) : null;
        if (plan.MenuOption >= 3 && weapon == null) return;
        var buff = PsionL4Control.ApplyBuff(caster, PsionL4Control.Charge, Context, null, true);
        var state = buff?.GetComponent<PsionL4VampireCharge>();
        if (state == null) return;
        buff.CallComponents<PsionL4VampireCharge>(charge => charge.Arm(plan.MenuOption % 3, plan.Source.ManifesterLevel, plan.DifficultyClass, weapon?.UniqueId));
        if (weapon != null) {
            if (caster.Get<UnitPartTouch>()?.Ability?.Blueprint.AssetGuid.ToString() == PsionL4Control.VampireTouchBp)
                caster.Remove<UnitPartTouch>();
            return;
        }
        if (Target?.Unit == caster) {
            var delivery = BlueprintTool.Get<BlueprintAbility>(PsionL4Control.VampireTouchBp);
            caster.Ensure<UnitPartTouch>().Init(delivery, cast.Ability, cast);
            return;
        }
        new AbilityEffectStickyTouch {
            m_TouchDeliveryAbility = BlueprintTool.GetRef<BlueprintAbilityReference>(PsionL4Control.VampireTouchBp),
        }.Apply(cast, Target);
    }
}
public sealed class PsionL4VampireDischarge : ContextAction {
    public override string GetCaption() => "Drain points or damage a chosen mental score";
    public override void RunAction() {
        var caster = Context?.MaybeCaster;
        var target = Target?.Unit;
        var buff = caster?.Buffs.GetBuff(PsionL4Control.Charge);
        if (target != null && buff is { IsSuppressed: false })
            buff.CallComponents<PsionL4VampireCharge>(charge => { if (!charge.Natural) charge.Release(target, true); });
    }
}
public sealed class PsionL4VampireMemory {
    [JsonProperty] public int Score, ML, DC;
    [JsonProperty] public string Weapon;
}
public sealed class PsionL4VampireCharge : UnitBuffComponentDelegate<PsionL4VampireMemory>,
    IInitiatorRulebookHandler<RuleAttackWithWeapon>, IRulebookHandler<RuleAttackWithWeapon>, IInitiatorRulebookSubscriber, ISubscriber {
    private bool releasing;
    internal bool Natural => Data.Weapon != null;
    internal static ItemEntityWeapon NaturalWeapon(UnitEntityData unit) {
        var body = unit?.Body;
        if (body == null) return null;
        return body.Hands.Select(s => s.MaybeWeapon).Concat(body.AdditionalLimbs.Select(s => s.MaybeWeapon))
            .FirstOrDefault(w => w?.Blueprint.IsNatural == true && !w.Blueprint.IsRanged);
    }
    internal void Arm(int stat, int ml, int dc, string weapon) {
        Data.Score = stat; Data.ML = ml; Data.DC = dc; Data.Weapon = weapon;
    }
    internal void Release(UnitEntityData target, bool checkResistance) {
        if (releasing || Data.ML <= 0 || target == Owner || target.State.IsDead) return;
        releasing = true;
        try {
            if (checkResistance) {
                var resist = Buff.Context.TriggerRule(new RuleSpellResistanceCheck(Buff.Context, target));
                if (resist.TargetIsImmune || resist.IsSpellResisted) return;
            }
            if (PsionL4Control.Save(Buff.Context, target, SavingThrowType.Fortitude, Data.DC)) return;
            var pool = target.Get<UnitPartPsionicPool>();
            if (pool?.Current > 0) {
                int drained = pool.Drain(2 * Data.ML);
                if (drained > 0) Main.Log?.Log("[Psionics] Psychic Vampire dissipated " + drained + " PP");
            }
            else {
                var stat = Data.Score switch { 1 => StatType.Wisdom, 2 => StatType.Charisma, _ => StatType.Intelligence };
                Buff.Context.TriggerRule(new RuleDealStatDamage(Owner, target, stat, DiceFormula.Zero, 2));
            }
        } finally { Buff.Remove(); releasing = false; }
    }
    public void OnEventAboutToTrigger(RuleAttackWithWeapon evt) { }
    public void OnEventDidTrigger(RuleAttackWithWeapon evt) {
        if (!Natural || evt.AttackRoll?.IsHit != true || evt.Weapon?.UniqueId != Data.Weapon || evt.Target == null) return;
        Release(evt.Target, true);
    }
}

