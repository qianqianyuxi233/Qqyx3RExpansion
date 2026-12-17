using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Owlcat.Runtime.Visual.RenderPipeline.RendererFeatures.FogOfWar;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionL5 {
    internal const string Resistance = "power-resistance", Seeing = "true-seeing-psionic", Tower = "tower-of-iron-will",
        Hail = "hail-of-crystals", Baleful = "baleful-teleport", Temporal = "temporal-reiteration",
        Conduit = "celestial-conduit", Crush = "psychic-crush";
    internal const string Prefix = "8d29dbce60d3408aa49e687ef10d";
    internal const string ResistanceBuff = Prefix+"5101", SeeingBuff = Prefix+"5102", TowerBuff = Prefix+"5103";
    internal const string NativeAnchor = "e68d6527396a4383b4600f56fe7aa201";
    internal static readonly PsionLearning.Power[] Powers = {
        new(Resistance, Prefix+"5001", "Power Resistance", "异能抗力", 5, 9, 0),
        new(Seeing, Prefix+"5002", "Psionic True Seeing", "真实视域", 5, 9, 0),
        new(Tower, Prefix+"5003", "Tower of Iron Will", "意志钢塔", 5, 9, 1),
        new(Hail, Prefix+"5004", "Hail of Crystals", "晶雹术", 5, 9, 1, 1),
        new(Baleful, Prefix+"5005", "Baleful Teleport", "恶意传送术", 5, 9, 1, 4),
        new(Temporal, Prefix+"5006", "Temporal Reiteration", "时间反复", 5, 9, 4, 4),
        new(Conduit, Prefix+"5007", "Celestial Conduit", "天界甬道", 5, 9, 1),
        new(PsionL5Body.Body,Prefix+"5009","Crystal Body","水晶之躯",5,13,0),
        new(PsionL5Body.Revive,Prefix+"5010","Psionic Revivify","灵能复活术",5,9,0,3),
        new(PsionL5Break.Id,Prefix+"5011","Psychotic Break","粉碎心智",5,9,2),
        new(PsionL5Delayed.Id,Prefix+"5012","Cranial Deluge","爆头术",5,9,2),
        new(PsionL5Feedback.Id,Prefix+"5013","Psychofeedback","心力回馈",5,9,0,3),
        new(PsionL5Current.Id,PsionL5Current.Bp,"Energy Current","能量乱流",5,9,1,2),
        new(PsionL5Shambler.Id,Prefix+"5015","Ectoplasmic Shambler","星质蔓生怪",5,9,0),
        new(PsionL5Buffer.Id,PsionL5Buffer.Bp,"Telekinetic Buffer","念控阻滞",5,9,4),
        new(Crush, Prefix+"5008", "Psychic Crush", "心灵碾压", 5, 9, 2),
    };
    internal static void VerifyRegistration() {
        var ranks=PsionLearning.Catalog.Where(x=>x.Rank==5).ToArray();
        if(ranks.Length!=16 || ranks.Count(x=>x.Discipline<0)!=10 ||
            !Enumerable.Range(0,6).Select(d=>ranks.Count(p=>p.Discipline==d)).SequenceEqual(new[]{0,1,1,2,2,0}))
            throw new InvalidOperationException("Unexpected fifth-rank catalog.");
        if(PsionLearning.Catalog.Select(x=>x.Guid).Distinct(StringComparer.Ordinal).Count()!=PsionLearning.Catalog.Length)
            throw new InvalidOperationException("Duplicate power GUID.");
        var missing=ranks.Where(x=>!x.TryAbility(out _)).Select(x=>x.Id).ToArray();
        if(missing.Length>0)throw new InvalidOperationException("Unregistered fifth-rank powers: "+string.Join(", ",missing));
        Main.Log?.Log("[Psionics] Fifth rank: 16 registrations; Anticipatory Strike remains unavailable.");
    }
    internal static Sprite Icon(string id) => PsionPowers.RequireIcon("icon_"+id.Replace('-','_')+".png");
    internal static BuffConfigurator Buff(string id, string guid, string variant = null) {
        var power = Powers.Single(x => x.Id == id);
        return BuffConfigurator.New("QqyxPsionL5Buff."+id+(variant == null ? "" : "."+variant), guid)
            .SetDisplayName(PsionClass.L("L5.Buff."+id, power.En, power.Zh)).SetIcon(Icon(id))
            .OnConfigure(bp => bp.Stacking = StackingType.Replace);
    }
    internal static void Configure() {
        foreach (var power in Powers.Where(power=>power.Id is not (PsionL5Body.Body or PsionL5Body.Revive or PsionL5Break.Id or PsionL5Delayed.Id or PsionL5Feedback.Id or PsionL5Current.Id or PsionL5Shambler.Id or PsionL5Buffer.Id))) ConfigureOne(power);
    }
    private static void ConfigureOne(PsionLearning.Power p) {
        string id=p.Id;
        switch(id) {
            case Resistance:
                Buff(id, ResistanceBuff).AddComponent(new AddSpellResistance { Value = new ContextValue {
                    ValueType = ContextValueType.Shared, ValueShared = AbilitySharedValue.StatBonus,
                }}).Configure();
                break;
            case Seeing:
                Buff(id, SeeingBuff).CopyFrom("09b4b69169304474296484c74aa12027", _=>true).Configure();
                break;
            case Tower: Buff(id, TowerBuff).Configure(); break;
        }
        PsionicAbilityAdapter.RegisterPower(new PsionicPowerDefinition(id, p.Cost, false,
            id is Resistance or Seeing or Tower or Temporal,
            (int extra, out PsionicEffect effect) => {
                int dice=id switch { Hail or Baleful or Conduit => 9+extra, Crush=>3+extra/2, _=>0 };
                int dc=id==Conduit? extra : id==Baleful? extra/2 : 0;
                effect=new PsionicEffect(dice, 1+extra, 0, dc, id);
                return extra>=0 && (p.Step==0? extra==0 : extra%p.Step==0);
            }));
        var (en,zh,range,save)=id switch {
            Resistance=>("Touch a creature to grant spell resistance 12 + ML for 1 minute per ML.", "接触一个生物，使其获得 12＋ML 点法抗，每 ML 持续 1 分钟。",AbilityRange.Touch,SavingThrowType.Unknown),
            Seeing=>("Gain true seeing for 1 minute per ML.", "获得真实视域，每 ML 持续 1 分钟。",AbilityRange.Personal,SavingThrowType.Unknown),
            Tower=>("For 1 round, creatures within 10 feet gain SR 19 against mind-affecting spells and powers. Each extra PP adds 1 SR and 1 round. Own-turn swift action.", "10 英尺内的生物获得 19 点对影响心灵效果的法抗，持续 1 轮。每额外投入 1 PP，法抗与轮数各加 1。限自己回合的迅捷动作。",AbilityRange.Personal,SavingThrowType.Unknown),
            Hail=>("Deal 9d4 slashing damage in a 20-foot burst (Reflex half). A selected creature also takes 5d4 bludgeoning damage on a ranged touch hit; a miss never stops the burst. Each extra PP adds 1d4 to the burst.", "20 英尺爆发造成 9d4 挥砍伤害（反射减半）。若直接选中生物，远程接触命中时另造成 5d4 钝击伤害；失手仍会爆发。每额外投入 1 PP，爆发增加 1d4。",AbilityRange.Medium,SavingThrowType.Reflex),
            Baleful=>("Deal 9d6 damage without moving the target. Fortitude halves. Incorporeal or dimensionally anchored targets are not valid. Each extra PP adds 1d6; every two also add 1 DC and 1 penetration.", "造成 9d6 伤害，不搬动目标；强韧减半。虚体或受次元锚保护的目标无效。每额外投入 1 PP 增加 1d6，每 2 PP 同时增加 1 DC 和 1 穿抗。",AbilityRange.Close,SavingThrowType.Fortitude),
            Temporal=>("Extend timed beneficial and harmful personal effects by one round without changing their tick times. Each additional 4 PP includes one eligible ally within 30 feet.", "令自身正在计时的附身增益和减益延长 1 轮，不改变跳伤节拍。每额外投入 4 PP，可同时使 30 英尺内一名盟友获益。",AbilityRange.Close,SavingThrowType.Unknown),
            Conduit=>("A 120-foot line deals 9d6 positive energy damage, +2 per die to undead; constructs take 5d6 instead. Reflex halves without stopping the line. Each extra PP adds 1d6 and 1 DC.", "120 英尺直线造成 9d6 点正能量伤害，不死生物每骰额外受 2 点，构装体改为 5d6。反射减半且不截断射线。每额外投入 1 PP，增加 1d6 和 1 DC。",AbilityRange.Projectile,SavingThrowType.Reflex),
            _=>("A target that fails Will is reduced to −1 HP and falls dying; it gets +4 to the save. Success instead deals 3d6, increasing by 1d6 per 2 extra PP.", "目标以 +4 加值进行意志豁免。失败降到 −1 HP 并进入濒死；成功仍受 3d6 点伤害，每额外投入 2 PP 增加 1d6。",AbilityRange.Close,SavingThrowType.Will),
        };
        var ability=PsionL4Attack.Ability(id,p.Guid,p.En,p.Zh,en,zh,Icon(id),range,id is Baleful or Conduit or Crush,
                id is Temporal or Tower ? UnitCommand.CommandType.Swift : UnitCommand.CommandType.Standard)
            .SetCanTargetSelf(id is Seeing or Resistance or Tower or Temporal or Hail)
            .SetCanTargetPoint(id is Hail or Conduit)
            .SetCanTargetEnemies(id is Baleful or Conduit or Hail or Crush or Resistance)
            .SetCanTargetFriends(id is Temporal or Baleful or Conduit or Hail or Crush or Resistance)
            .AddComponent(PsionL4Attack.Mark(id))
            .AddComponent(PsionL4Attack.Run(new QqyxL5Action(), id is Baleful or Conduit ? save : SavingThrowType.Unknown));
        if(id==Crush) ability.SetSpellDescriptor(SpellDescriptor.MindAffecting);
        if(id==Conduit) ability.AddComponent(new PsionL3EnergyLine {
            Type=AbilityProjectileType.Line, m_Length=120.Feet(), m_LineWidth=5.Feet(),
            m_Projectiles=new[]{BlueprintTool.GetRef<BlueprintProjectileReference>("8cc159ce94d29fe46a94b80ce549161f")},
        });
        if(save!=SavingThrowType.Unknown) ability.OnConfigure(bp=>bp.LocalizedSavingThrow=PsionClass.L("L5."+id+".Save",
            id==Crush?"Will partial":save==SavingThrowType.Reflex?"Reflex half":"Fortitude half",
            id==Crush?"意志部分":save==SavingThrowType.Reflex?"反射减半":"强韧减半"));
        ability.Configure();
    }
    internal static bool TargetValid(ManifestPlan plan, UnitEntityData caster, TargetWrapper target) {
        var unit=target.Unit;
        return plan.Power.Id switch {
            Hail=>PsionL4Backfill.Finite(target.Point),
            Conduit=>PsionL3Attack.ValidTarget(plan,target,caster),
            Seeing or Tower=>unit==caster,
            Temporal=>plan.Cost==9 ? unit==caster : unit!=null && unit!=caster && caster.IsAlly(unit),
            Baleful=>unit is { IsInGame:true } && unit!=caster && !unit.State.IsDead &&
                !unit.HasFact(BlueprintTool.Get<BlueprintUnitFact>("c4a7f98d743bc784c9d4cf2105852c39")) &&
                !PsionL4Utility.IsAnchored(unit),
            Crush=>unit is { IsInGame:true } && unit!=caster && !unit.State.IsDead,
            Resistance=>unit is { IsInGame:true } && !unit.State.IsDead,
            _=>false,
        };
    }
    internal static IEnumerable<UnitEntityData> ShareCandidates(UnitEntityData caster) =>
        Game.Instance.State.Units.Where(u=>u!=caster && u.IsInGame && !u.State.IsDead && caster.IsAlly(u)
            && caster.DistanceTo(u)<=30.Feet().Meters && caster.HasLOS(u)).OrderBy(u=>caster.DistanceTo(u)).ThenBy(u=>u.UniqueId);
}

public sealed class QqyxL5Action : ContextAction {
    private static readonly DamageTypeDescription Direct = new() { Type=DamageType.Direct };
    public override string GetCaption()=> "Resolve fifth-rank manifestation";
    public override void RunAction() {
        var source=Context?.SourceAbilityContext;
        var caster=source?.MaybeCaster;
        var unit=Target?.Unit;
        if(caster==null || !PsionicHarmonyPatches.TryGetPlan(source,out var plan)) return;
        int ml=plan.Source.ManifesterLevel, extra=plan.Cost-plan.Power.BaseCost;
        switch(plan.Power.Id) {
            case PsionL5.Resistance:
                Context[AbilitySharedValue.StatBonus]=12+ml;
                Apply(PsionL5.ResistanceBuff,60*ml,plan); return;
            case PsionL5.Seeing: Apply(PsionL5.SeeingBuff,60*ml,plan); return;
            case PsionL5.Tower:
                Context[AbilitySharedValue.StatBonus]=19+extra;
                Apply(PsionL5.TowerBuff,6*(1+extra),plan); return;
            case PsionL5.Baleful:
                if(PsionL5.TargetValid(plan,caster,Target)) PsionL4Attack.Deal(Direct,9+extra,DiceType.D6,0,true,false,Context);
                return;
            case PsionL5.Temporal:
                Extend(caster);
                foreach(var ally in PsionL2Targeting.Targets(source).Where(x=>x!=caster)) Extend(ally);
                return;
            case PsionL5.Hail: Hail(source,caster,unit,extra); return;
            case PsionL5.Crush: CrushTarget(caster,unit,plan,extra); return;
            case PsionL5.Conduit:
                if(unit==null || unit.State.IsDead) return;
                bool undead=unit.Descriptor.IsUndead;
                int dice=(unit.HasFact(BlueprintTool.Get<BlueprintUnitFact>("fd389783027d63343b4a5634bd81645f"))?5:9)+extra;
                PsionL4Attack.Deal(new DamageTypeDescription{Type=DamageType.Energy,Energy=DamageEnergyType.PositiveEnergy},
                    dice,DiceType.D6,undead?2*dice:0,true,true,Context);
                return;
        }
    }
    private void Apply(string id,int seconds,ManifestPlan plan) =>
        PsionicTransparency.MarkForDispel(new ContextActionApplyBuff {
            m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(id),UseDurationSeconds=true,DurationSeconds=seconds,
        },plan.Power).RunAction();

    private void Extend(UnitEntityData unit) {
        var now=Game.Instance.TimeController.GameTime;
        var active=unit.Buffs.Enumerable.Where(b=>b.Active && !b.IsSuppressed).ToArray();
        foreach(var buff in active) {
            if(!buff.Active || buff.EndTime<=now || buff.EndTime>=TimeSpan.MaxValue-TimeSpan.FromSeconds(6)
                || buff.Context==null || buff.Context.AssociatedBlueprint is BlueprintAbilityAreaEffect
                || buff.Blueprint.AssetGuid.ToString().StartsWith(PsionL5.Prefix,StringComparison.Ordinal)) continue;
            var context=buff.Context;
            if (active.Any(parent=>parent!=buff && parent.EndTime==buff.EndTime && ReferenceEquals(parent.Context,context.ParentContext)))continue;
            if (buff.IsNotDispelable && context.SourceAbility==null &&
                buff.Blueprint.name.IndexOf("Rage",StringComparison.OrdinalIgnoreCase)<0 &&
                (context.SpellDescriptor & SpellDescriptor.Poison)==0)continue;
            buff.SetEndTime(buff.EndTime+TimeSpan.FromSeconds(6));
        }
    }
    private void Hail(AbilityExecutionContext source,UnitEntityData caster,UnitEntityData unit,int extra) {
        Vector3 center=Target.Point;
        if(unit!=null && !unit.State.IsDead) {
            var weapon=new ItemEntityWeapon(BlueprintTool.Get<BlueprintItemWeapon>("f6ef95b1f7bb52b408a5b345a330ffe8"));
            var check=Context.TriggerRule(new RuleAttackRoll(caster,unit,weapon,0) {
                AttackType=AttackType.RangedTouch,DoNotProvokeAttacksOfOpportunity=true,
            });
            check.ConsumeMirrorImageIfNecessary();
            if(check.IsHit)
                PsionL4Attack.Deal(PsionL4Attack.Physical(PhysicalDamageForm.Bludgeoning),5,DiceType.D4,0,false,false,Context);
        }
        foreach(var foe in Game.Instance.State.Units.Where(u=>u.IsInGame && !u.State.IsDead &&
            Vector3.Distance(u.Position,center)<=20.Feet().Meters+u.Corpulence && Mathf.Abs(u.Position.y-center.y)<2f
            && !LineOfSightGeometry.Instance.HasObstacle(center+Vector3.up, u.EyePosition,0f)).ToArray()) {
            using(Context.GetDataScope(new TargetWrapper(foe)))
                new ContextActionSavingThrow { Type=SavingThrowType.Reflex, Actions=new Kingmaker.ElementsSystem.ActionList {
                    Actions=new Kingmaker.ElementsSystem.GameAction[]{new QqyxL5HailBurst { Dice=9+extra }},
                }}.RunAction();
        }
    }
    private void CrushTarget(UnitEntityData caster,UnitEntityData unit,ManifestPlan plan,int extra) {
        if(unit==null || unit.State.IsDead) return;
        var roll=new RuleSavingThrow(unit,SavingThrowType.Will,plan.DifficultyClass){Reason=Context};
        if(Context.SourceAbilityContext?.Ability?.Fact is { } fact)roll.AddModifier(4,fact,ModifierDescriptor.UntypedStackable);
        else roll.AddBonusDC(-4);
        if(Context.TriggerRule(roll).IsPassed)
            PsionL4Attack.Deal(Direct,3+extra/2,DiceType.D6,0,false,false,Context);
        else if(unit.HPLeft>-1 && !Kingmaker.Designers.GameHelper.IsAttackingGreenNPC(caster,unit)) {
            PsionL5Body.Dying(unit,Context);
        }
    }
}

public sealed class QqyxL5HailBurst : ContextAction {
    public int Dice;
    public override string GetCaption()=> "Deal crystalline burst damage";
    public override void RunAction()=>PsionL4Attack.Deal(PsionL4Attack.Physical(PhysicalDamageForm.Slashing),Dice,DiceType.D4,0,true,true,Context);
}

[HarmonyPatch(typeof(RuleSpellResistanceCheck),nameof(RuleSpellResistanceCheck.OnTrigger))]
internal static class QqyxTowerResistance {
    // Native rules retain immunity, penetration, visibility and no-SR behavior.
    private static readonly System.Reflection.MethodInfo SetResistance =
        AccessTools.PropertySetter(typeof(RuleSpellResistanceCheck),nameof(RuleSpellResistanceCheck.SpellResistance));
    private static void Postfix(RuleSpellResistanceCheck __instance) {
        var context=__instance.Context;
        var target=__instance.Target;
        if(__instance.Ability?.SpellResistance!=true || __instance.IgnoreSpellResistance || __instance.TargetIsImmune
            || context==null || (context.SpellDescriptor & SpellDescriptor.MindAffecting)==0
            || target==null || !target.IsInGame || target.State.IsDead) return;
        int resistance=0;
        foreach(var source in Game.Instance.State.Units) {
            if(!source.IsInGame || source.State.IsDead || source.Suppressed
                || source.HoldingState!=target.HoldingState || source.DistanceTo(target)>10.Feet().Meters
                || (source!=target && !source.HasLOS(target))) continue;
            var buff=PsionL4Buffs.Find(source,PsionL5.TowerBuff);
            if(buff?.Active==true && !buff.IsSuppressed)
                resistance=Math.Max(resistance,buff.Context?[AbilitySharedValue.StatBonus] ?? 0);
        }
        if(resistance>0 && context.HasMetamagic(Metamagic.Piercing)) resistance-=5;
        if(resistance>__instance.SpellResistance) SetResistance.Invoke(__instance,new object[]{resistance});
    }
}
