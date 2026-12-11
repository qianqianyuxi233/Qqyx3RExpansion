#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;
using TurnBased.Controllers;
using UnityEngine;

namespace Qqyx3RExpansion.Polymorph3R;

internal static class ThreeRTransferForms {
    internal const string Choker = "choker", Beholder = "beholder";
    private const int Range = 150, EyeCL = 11;
    internal const int Enable = 10, Standard = 11, Move = 12, OpenCone = 13, CloseCone = 14;
    private const int Rays = 20;
    private const string Slow = "0bc608c3f2b548b44b7146b7530613ac", Fear = "9bd6fd2dcf313c742867c505cb3b8726",
        Shaken = "25ec6cb6ab1845c48a95f9c20b034220", Sleep = "c9937d7846aa9ae46991e9f298be644a";
    private const string DisintegrateProjectile = "467caea41e0c2144b9e78c31f49bb288";
    internal static readonly ThreeRFormSpec[] Exclusive = {
        new(Choker, "Choker", "锁喉怪", 3, ThreeRCreatureKind.Aberration, Size.Small, 4, 20,
            "b80f9014b742ea04ba27f897177bafc4", false, Strength:16, Dexterity:14, Constitution:13,
            SlamCount:2, SlamDice:1, SlamDie:3, ReachFeet:10),
        new(Beholder, "Beholder", "眼魔", 11, ThreeRCreatureKind.Aberration, Size.Large, 15, 20,
            "5eb5e9a5036ea8645af88f37fafb3aff", false, Strength:10, Dexterity:14, Constitution:18,
            BiteCount:1, BiteDice:2, BiteDie:4, Winged:true, FlyFeet:20),
    };
    private sealed record Ray(string Key,string En,string Zh,string EnDetail,string ZhDetail,SpellDescriptor Descriptor);
    private static readonly Ray[] EyeRays = {
        new("CharmMonster","Charm Monster","魅惑怪物","Will negates. The target becomes non-hostile toward your party for 11 days. Hostility breaks the charm.","意志通过无效。目标在 11 天内不再敌视你的队伍；敌对行动会解除魅惑。",SpellDescriptor.MindAffecting|SpellDescriptor.Charm),
        new("CharmPerson","Charm Person","魅惑人类","Will negates. A humanoid becomes non-hostile toward your party for 11 hours. Hostility breaks the charm.","意志通过无效。一名类人生物在 11 小时内不再敌视你的队伍；敌对行动会解除魅惑。",SpellDescriptor.MindAffecting|SpellDescriptor.Charm),
        new("Disintegrate","Disintegrate","解离术","Deal 22d6 damage; Fortitude reduces this to 5d6.","造成 22d6 点伤害；强韧通过则改为 5d6。",SpellDescriptor.None),
        new("Fear","Fear","恐惧","Will negates the fright. A failed save frightens the target for 11 rounds; a successful save still shakes it for 1 round.","意志失败则恐慌 11 轮；成功则仅战栗 1 轮。",SpellDescriptor.MindAffecting|SpellDescriptor.Fear),
        new("Death","Finger of Death","死亡一指","A living target dies unless it succeeds at a Fortitude save, in which case it takes 3d6 + 13 damage.","一个活物须通过强韧豁免，否则死亡；成功则改受 3d6+13 点伤害。",SpellDescriptor.Death),
        new("Stone","Petrification","石化","Fortitude negates. The target is permanently petrified.","强韧通过无效。目标被永久石化。",SpellDescriptor.Petrified),
        new("Inflict","Inflict Moderate Wounds","造成中度伤","Deal 2d8 + 10 negative energy damage, Will half. Heals undead instead.","造成 2d8+10 点负能量伤害，意志通过减半；对不死生物则改为治疗。",SpellDescriptor.None),
        new("Sleep","Sleep","睡眠","Will negates. Put a single target to sleep for 11 minutes. No HD limit.","意志通过无效。让单个目标睡眠 11 分钟；没有 HD 上限。",SpellDescriptor.MindAffecting|SpellDescriptor.Sleep),
        new("Slow","Slow","缓慢","Will negates. Slow a single creature for 11 rounds.","意志通过无效。使单个生物缓慢 11 轮。",SpellDescriptor.None),
    };
    private static readonly HashSet<QqyxTransferShape> Projectors = new();
    private static bool ready;
    private static BlueprintBuff charmBuff;

    private static string Id(string name)=> ThreeRShapeRuntime.StableGuid("transfer",ThreeRShapeTier.Metamorphosis,name);
    private static Sprite Icon(string file)=>IconLoader.Load("Psionics/"+file)
        ?? IconLoader.Load("Psionics/icon_metamorphosis.png")
        ?? BlueprintTool.Get<BlueprintAbility>("4aa7942c3e62a164387a73184bca3fc1")?.Icon;
    private static BlueprintAbilityReference Ref(string key)=>BlueprintTool.GetRef<BlueprintAbilityReference>(Id(key));
    private static BlueprintUnitFactReference Fact(string key)=>BlueprintTool.GetRef<BlueprintUnitFactReference>(Id(key));

    internal static bool CanSee(UnitEntityData unit,ThreeRFormSpec form) =>
        (form.Id!=Choker && form.Id!=Beholder) || (PsionL4Utility.MetamorphosisEnabled && ThreeRShapeRuntime.TransferReady &&
            ThreeRShapeTransfer.CanGrantSupernatural(unit,false));
    internal static string MenuSuffix(ThreeRFormSpec form) => form.Id switch {
        Choker => PsionClass.Text(" · Quickness", " · 加速"),
        Beholder => PsionClass.Text(" · Eye rays / antimagic", " · 眼球射线／反魔场"),
        _ => "",
    };

    internal static void Configure() {
        if (ready) return;
        ThreeRShapeTransfer.Configure();
        var choker = Icon("icon_metamorphosis.png");
        var eye = Icon("icon_eyes_of_basilisk.png");
        var antimagic = Icon("icon_arcane_antimagic_field.png");
        charmBuff = BuffConfigurator.New("Qqyx3R.Transfer.EyeCharmBuff",Id("EyeCharmBuff"))
            .SetDisplayName(PsionClass.L("Morph.Eye.CharmBuff","Charmed by Eye Ray","眼球射线：魅惑"))
            .SetDescription(PsionClass.L("Morph.Eye.CharmBuff.Desc","Non-hostile toward the ray's caster and party until they act against this creature.","暂时不再敌视射线使用者及其队伍。受到该队伍的敌对行动时解除。"))
            .SetIcon(eye)
            .AddComponent(new SpellDescriptorComponent { Descriptor=SpellDescriptor.MindAffecting|SpellDescriptor.Charm })
            .AddComponent(new NeutralToFaction { m_Faction=BlueprintTool.GetRef<BlueprintFactionReference>("72f240260881111468db610b6c37c099") })
            .AddComponent(new PsionL1CharmBreak()).Configure();
        Add("Quickness","Choker Quickness","锁喉怪：加速",
            "Activate for one use until this transformation ends. Each turn in turn-based combat you can take one extra standard action or one extra move action.",
            "消耗 1 次共享次数开启，持续至变形结束。回合制战斗中，每轮可以额外执行一个标准动作或一个移动动作。",
            choker,Enable).Configure();
        Add("QuicknessStandard","Quickness: Standard Action","加速：额外标准动作",
            "Use this turn's Quickness for one additional standard action.","使用本轮的加速，额外获得一个标准动作。",
            choker,Standard).Configure();
        Add("QuicknessMove","Quickness: Move Action","加速：额外移动动作",
            "Use this turn's Quickness for one additional move action.","使用本轮的加速，额外获得一个移动动作。",
            choker,Move).Configure();

        Add("OpenCone","Open the Antimagic Cone","开启反魔锥",
            "Spend one shared use and select a direction. A 150-ft. antimagic cone (CL 13) follows you in that direction until closed or this form ends.",
            "消耗 1 次共享次数并选择方向。开启施法者等级 13、长 150 尺的反魔锥，以所选方向跟随你移动，直到主动关闭或变形结束。",
            antimagic,OpenCone,AbilityRange.Custom)
            .SetCustomRange(Range.Feet()).SetCanTargetPoint(true)
            .AddComponent(new QqyxTransferTarget { Kind=OpenCone }).Configure();
        Add("CloseCone","Close the Antimagic Cone","关闭反魔锥",
            "Close your cone without spending a use. Reopening spends another use.",
            "免费关闭反魔锥。重新开启时再消耗 1 次共享次数。",
            antimagic,CloseCone).Configure();

        for (int i=0;i<EyeRays.Length;i++) {
            var x=EyeRays[i];
            var c=Add(x.Key,x.En,x.Zh,x.EnDetail+" Range: 150 ft. One shared use.",x.ZhDetail+" 射程 150 尺，消耗 1 次共享次数。",
                eye,Rays+i,AbilityRange.Custom)
                .SetCustomRange(Range.Feet()).SetCanTargetEnemies(true).SetCanTargetFriends(i==6)
                .OnConfigure(b=> { b.m_Parent=Ref("EyeRays"); b.EffectOnEnemy=AbilityEffectOnUnit.Harmful; })
                .AddComponent(new QqyxTransferTarget { Kind=Rays+i })
                .AddComponent(new AbilityDeliverProjectile {
                    m_Projectiles=new[]{BlueprintTool.GetRef<BlueprintProjectileReference>(DisintegrateProjectile)},
                    Type=AbilityProjectileType.Simple, NeedAttackRoll=false,
                    m_Weapon=BlueprintTool.GetRef<BlueprintItemWeaponReference>("f6ef95b1f7bb52b408a5b345a330ffe8"),
                });
            if (x.Descriptor!=SpellDescriptor.None) c.SetSpellDescriptor(x.Descriptor);
            c.Configure();
        }
        AbilityConfigurator.New("Qqyx3R.Transfer.EyeRays",Id("EyeRays"))
            .SetDisplayName(PsionClass.L("Morph.Eye.Rays","Beholder Eye Rays","眼魔：眼球射线"))
            .SetDescription(PsionClass.L("Morph.Eye.Rays.Desc",
                "Choose one of nine rays. Each is a free action with a 150-ft. range and spends one shared use. DC = 10 + your Charisma modifier + half your HD.",
                "选择九种射线之一。每道射线为自由动作，射程 150 尺，消耗 1 次共享次数。豁免 DC＝10＋你的魅力调整值＋你的一半 HD。"))
            .SetIcon(eye).SetType(AbilityType.Supernatural).SetActionType(UnitCommand.CommandType.Free)
            .SetRange(AbilityRange.Custom).SetCustomRange(Range.Feet()).SetCanTargetEnemies(true).SetCanTargetFriends(true)
            .OnConfigure(b=>{ b.m_AutoUseIsForbidden=true; b.Hidden=!PsionL4Utility.MetamorphosisEnabled; })
            .AddComponent(new AbilityVariants { m_Variants=EyeRays.Select(r=>Ref(r.Key)).ToArray() }).Configure();
        ready=true;
    }

    private static AbilityConfigurator Add(string key,string en,string zh,string desc,string zhDesc,Sprite icon,int kind,
        AbilityRange range=AbilityRange.Personal) =>
        AbilityConfigurator.New("Qqyx3R.Transfer."+key,Id(key))
            .SetDisplayName(PsionClass.L("Morph.Transfer."+key,en,zh))
            .SetDescription(PsionClass.L("Morph.Transfer."+key+".Desc",desc,zhDesc)).SetIcon(icon)
            .SetType(kind==CloseCone ? AbilityType.Special : AbilityType.Supernatural)
            .SetActionType(UnitCommand.CommandType.Free).SetRange(range).SetCanTargetSelf(range==AbilityRange.Personal)
            .OnConfigure(b=>{ b.m_AutoUseIsForbidden=true; b.SpellResistance=false; b.Hidden=!PsionL4Utility.MetamorphosisEnabled; })
            .AddComponent(new QqyxTransferUse { Kind=kind })
            .AddComponent(PsionL4Attack.Run(new QqyxTransferAction { Kind=kind }));

    internal static void Attach(BuffConfigurator cfg,ThreeRFormSpec form) {
        if(form.Id!=Choker && form.Id!=Beholder) return;
        string[] granted=form.Id==Choker ? new[]{"Quickness","QuicknessStandard","QuicknessMove"}
            : new[]{"EyeRays","OpenCone","CloseCone"};
        cfg.AddComponent(new AddFacts { m_Facts=granted.Select(Fact).ToArray() })
            .AddComponent(new QqyxTransferShape { IsEye=form.Id==Beholder });
    }

    internal static QqyxTransferShape Active(UnitEntityData unit) {
        if (unit?.Body?.IsPolymorphed!=true) return null;
        foreach(var b in unit.Buffs.Enumerable)
            if(b.Active && !b.IsSuppressed && b.GetComponent<QqyxTransferShape>() is { } shape) return shape;
        return null;
    }

    internal static void Track(QqyxTransferShape shape,bool on) {
        if(on && PsionL4Utility.MetamorphosisEnabled) Projectors.Add(shape); else Projectors.Remove(shape);
    }
    internal static bool HasCones => Projectors.Count>0;
    internal static bool CoveredByCone(Vector3 point, UnitEntityData excludeOwner=null) {
        foreach(var shape in Projectors)
            if (shape.Covers(point,excludeOwner)) return true;
        return false;
    }
    internal static bool WithinCone(Vector3 delta,Vector3 facing,float radius) {
        var dist=delta.sqrMagnitude;
        if (!(dist<=radius*radius && dist>.0001f)) return false;
        return Vector3.Dot(delta,facing) >= Mathf.Sqrt(dist)*.70710677f; // 90-degree total arc
    }
    internal static bool Aim(UnitEntityData caster,TargetWrapper target) {
        if(caster==null || target==null) return false;
        var delta=target.Point-caster.Position; delta.y=0;
        return delta.sqrMagnitude>.04f && delta.sqrMagnitude<=Range.Feet().Meters*Range.Feet().Meters;
    }
    internal static bool ValidRay(int kind,UnitEntityData caster,UnitEntityData target) {
        if(caster==null || target==null || target==caster || !target.IsInGame || target.Destroyed || target.State.IsDead
            || PsionL6Null.Inside(target) || !caster.HasLOS(target)
            || caster.DistanceTo(target)>Range.Feet().Meters+caster.Corpulence+target.Corpulence) return false;
        int ray=kind-Rays;
        if(ray==0 || ray==1) return PsionL1Charm.ValidTarget(ray==0?2:0,target,caster);
        if(ray==4 && !PsionL4Attack.Living(target)) return false;
        return caster.IsEnemy(target) || ray==6 && target.Descriptor.IsUndead && caster.IsAlly(target);
    }
    internal static bool IsRay(int kind) => kind>=Rays && kind<Rays+EyeRays.Length;

    internal static void ResolveRay(int kind,UnitEntityData caster,UnitEntityData target,MechanicsContext context) {
        int i=kind-Rays;
        var ability=context.SourceAbility;
        if (target.Get<UnitPartSpellResistance>()?.IsImmune(ability,caster)==true) return;
        if(i==6 && target.Descriptor.IsUndead) {
            context.TriggerRule(new RuleHealDamage(caster,target,RulebookEvent.Dice.D8+RulebookEvent.Dice.D8+10));
            return;
        }
        var type=i is 2 or 4 or 5 ? SavingThrowType.Fortitude : SavingThrowType.Will;
        int dc=ThreeRShapeTransfer.SaveDC(caster.Stats.Charisma.Bonus,caster.Descriptor.Progression.CharacterLevel);
        var rule=new RuleSavingThrow(target,type,dc){Reason=context};
        if(i is 0 or 1 && context.SourceAbilityContext?.Ability?.Fact is { } fact && PsionL1Charm.Threatened(caster,target))
            rule.AddModifier(5,fact,ModifierDescriptor.UntypedStackable);
        bool saved=context.TriggerRule(rule).IsPassed;
        void Buff(string guid,int seconds,bool permanent=false) {
            using(context.GetDataScope(target))
                new ContextActionApplyBuff { m_Buff=BlueprintTool.GetRef<BlueprintBuffReference>(guid),
                    Permanent=permanent,UseDurationSeconds=!permanent,DurationSeconds=seconds }.RunAction();
        }
        void Hit(BaseDamage raw,bool half=false) =>
            context.TriggerRule(new RuleDealDamage(caster,target,raw) {
                SourceAbility=ability,HalfBecauseSavingThrow=half,DisableSneakDamage=true,DisablePrecisionDamage=true,
            });
        switch(i) {
            case 0: case 1:
                if(!saved) Buff(charmBuff.AssetGuid.ToString(),EyeCL*(i==0?86400:3600));
                break;
            case 2:
                Hit(new DirectDamage(new DiceFormula(saved?5:2*EyeCL,DiceType.D6)));
                break;
            case 3: Buff(saved?Shaken:Fear,saved?6:6*EyeCL); break;
            case 4:
                if(saved || target.Descriptor.IsEssentialForGame)
                    Hit(new DirectDamage(new DiceFormula(3,DiceType.D6),13));
                else using(context.GetDataScope(target)) new ContextActionKill().RunAction();
                break;
            case 5: if(!saved) Buff(PsionL7.Petrified,0,true); break;
            case 6: Hit(new EnergyDamage(new DiceFormula(2,DiceType.D8),10,DamageEnergyType.NegativeEnergy),saved); break;
            case 7: if(!saved) Buff(Sleep,60*EyeCL); break;
            case 8: if(!saved) Buff(Slow,6*EyeCL); break;
        }
    }

    [HarmonyPatch(typeof(UnitUseAbility),"OnStart")]
    private static class SkipIncompatibleAnimation {
        private static void Prefix(UnitUseAbility __instance) {
            if(__instance.Ability?.Blueprint?.GetComponent<QqyxTransferUse>()!=null)
                __instance.ShouldSkipAnimation=true;
        }
    }
}

[TypeId("ba1d6c916f934728ba880e81b3214a10")]
public sealed class QqyxTransferShape : UnitBuffComponentDelegate<QqyxTransferShape.Memory>, ITurnBasedUnitTurnEndedHandler, IGlobalSubscriber {
    public sealed class Memory {
        [JsonProperty] public int Spent;
        [JsonProperty] public bool Quick;
        [JsonProperty] public bool ChokerActionSpentThisTurn;
        [JsonProperty] public bool Cone;
        [JsonProperty] public float ConeX, ConeZ;
    }
    public bool IsEye;
    internal bool Available => ThreeRShapeTransfer.CanGrantSupernatural(Owner,false) && ThreeRShapeTransfer.CanSpend(Data.Spent);
    private static TurnActionCredit.Kind Credit(int kind) => kind==ThreeRTransferForms.Move ? TurnActionCredit.Kind.Move : TurnActionCredit.Kind.Standard;
    internal bool CanUse(int kind) {
        if(!PsionL4Utility.MetamorphosisEnabled || Owner?.IsInGame!=true || Owner.State.IsDead || !Owner.State.CanAct ||
            !ThreeRShapeTransfer.CanGrantSupernatural(Owner,false)) return false;
        if(kind==ThreeRTransferForms.CloseCone) return IsEye && Data.Cone;
        if(PsionL6Null.Inside(Owner)) return false;
        if(IsEye) return kind==ThreeRTransferForms.OpenCone ? !Data.Cone && Available : ThreeRTransferForms.IsRay(kind) && Available;
        if(kind==ThreeRTransferForms.Enable)
            return !Data.Quick && Available && (TurnActionCredit.CanGrant(Owner,TurnActionCredit.Kind.Standard) ||
                TurnActionCredit.CanGrant(Owner,TurnActionCredit.Kind.Move));
        return (kind==ThreeRTransferForms.Standard || kind==ThreeRTransferForms.Move) && Data.Quick
            && !Data.ChokerActionSpentThisTurn && TurnActionCredit.CanGrant(Owner,Credit(kind));
    }
    internal void Run(int kind,TargetWrapper target,MechanicsContext context) {
        if(!CanUse(kind)) return;
        switch(kind) {
            case ThreeRTransferForms.Enable:
                Data.Spent++; Data.Quick=true; break;
            case ThreeRTransferForms.Standard: case ThreeRTransferForms.Move:
                if(TurnActionCredit.Grant(Owner,Credit(kind))) Data.ChokerActionSpentThisTurn=true;
                break;
            case ThreeRTransferForms.OpenCone:
                if(!ThreeRTransferForms.Aim(Owner,target)) return;
                var delta=target.Point-Owner.Position; delta.y=0; delta.Normalize();
                Data.Spent++; Data.Cone=true; Data.ConeX=delta.x; Data.ConeZ=delta.z;
                ThreeRTransferForms.Track(this,true);
                PsionL6Null.Resynchronize(true);
                break;
            case ThreeRTransferForms.CloseCone:
                Data.Cone=false;
                ThreeRTransferForms.Track(this,false);
                PsionL6Null.Resynchronize(true);
                break;
            default:
                if(ThreeRTransferForms.IsRay(kind) && ThreeRTransferForms.ValidRay(kind,Owner,target?.Unit)) {
                    Data.Spent++;
                    ThreeRTransferForms.ResolveRay(kind,Owner,target.Unit,context);
                }
                break;
        }
    }
    internal bool Covers(Vector3 point, UnitEntityData exclude) {
        if(!IsEye || !Data.Cone || Owner==null || Owner==exclude || !Buff.Active || Buff.IsSuppressed ||
            Owner.Descriptor?.State is not {IsDead:false} || Owner.Destroyed || Owner.IsDisposed || Owner.Suppressed ||
            !Owner.IsInGame || Owner.View==null || !Owner.Body.IsPolymorphed) return false;
        var origin=Owner.Position;
        return ThreeRTransferForms.WithinCone(point-origin,new Vector3(Data.ConeX,0,Data.ConeZ),150.Feet().Meters) &&
            PsionL6Null.ClearAntimagicLine(origin,point);
    }
    public override void OnTurnOn() { if(IsEye && Data.Cone) ThreeRTransferForms.Track(this,true); }
    public override void OnPostLoad() { if(Buff.Active && !Buff.IsSuppressed) OnTurnOn(); }
    public override void OnTurnOff() { if(IsEye) ThreeRTransferForms.Track(this,false); }
    public void HandleUnitTurnEnded(UnitEntityData unit) { if(unit==Owner) Data.ChokerActionSpentThisTurn=false; }
}

[TypeId("ba1d6c916f934728ba880e81b3214a11")]
public sealed class QqyxTransferUse : BlueprintComponent,IAbilityRestriction {
    public int Kind;
    public bool IsAbilityRestrictionPassed(AbilityData ability) => ThreeRTransferForms.Active(ability?.Caster?.Unit)?.CanUse(Kind)==true;
    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("Needs the matching active form, a use or the appropriate action window.","需要对应形态及剩余次数，或须在可执行该动作的回合内使用。");
}
[TypeId("ba1d6c916f934728ba880e81b3214a12")]
public sealed class QqyxTransferTarget : BlueprintComponent,IAbilityTargetRestriction {
    public int Kind;
    public bool IsTargetRestrictionPassed(UnitEntityData caster,TargetWrapper target) => Kind==ThreeRTransferForms.OpenCone
        ? ThreeRTransferForms.Aim(caster,target) : ThreeRTransferForms.ValidRay(Kind,caster,target?.Unit);
    public string GetAbilityTargetRestrictionUIText(UnitEntityData caster,TargetWrapper target) =>
        PsionClass.Text("Choose a valid target within 150 feet, outside antimagic.","请选择 150 尺内、反魔范围外的有效目标。");
}
[TypeId("ba1d6c916f934728ba880e81b3214a13")]
public sealed class QqyxTransferAction : ContextAction {
    public int Kind;
    public override string GetCaption() => "Spend a supernatural use from the current metamorphosis";
    public override void RunAction() => ThreeRTransferForms.Active(Context?.MaybeCaster)?.Run(Kind,Target,Context);
}
#endif
