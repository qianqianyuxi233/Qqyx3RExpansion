#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Qqyx3RExpansion.Psionics;
using UnityEngine;

namespace Qqyx3RExpansion.Polymorph3R;

internal enum ThreeRShapeTier { Alter, Polymorph, Draconic, Metamorphosis }
internal enum ThreeRCreatureKind {
    Unknown,Humanoid,Outsider,Aberration,Giant,Plant,MagicalBeast,Animal,Construct,Dragon,Elemental,Fey,
    MonstrousHumanoid,Ooze,Undead,Vermin
}
internal sealed record ThreeRFormSpec(string Id,string En,string Zh,int HD,ThreeRCreatureKind Kind,Size Size,
    int NaturalArmor,int SpeedFeet,string ProxyUnitGuid,bool KeepHands,
    int Strength=0,int Dexterity=0,int Constitution=0,
    int BiteCount=0,int BiteDice=1,int BiteDie=6,bool SecondaryBite=false,
    int ClawCount=0,int ClawDice=1,int ClawDie=6,
    int RakeCount=0,int RakeDice=1,int RakeDie=6,
    int SlamCount=0,int SlamDice=1,int SlamDie=6,bool Pounce=false,
    bool Winged=false,int FlyFeet=0,bool ImmuneElectricity=false,bool ImmunePetrification=false,
    int SneakDice=0,int ReachFeet=0);

[TypeId("1034d4dbeb5547aa9a469d27efb13079")]
public sealed class ThreeRFormIdentity : BlueprintComponent {
    public Size FormSize;
    public bool PreservePhysical;
    public bool Psionic;
}

internal static class ThreeRShapeRuntime {
    private static readonly Dictionary<(ThreeRShapeTier,string),BlueprintBuff> Buffs=new();
    private const string NativeIcons="icon_metabolism.png";
    internal static readonly ThreeRFormSpec[] ManifestForms = ThreeRHighForms.All.Concat(ThreeRTransferForms.Exclusive).ToArray();
    private static ThreeRFormSpec[] Choices(ThreeRShapeTier tier) => tier switch {
        ThreeRShapeTier.Alter => ThreeRAlterForms.All,
        ThreeRShapeTier.Metamorphosis => ManifestForms,
        _ => ThreeRHighForms.All,
    };
    internal static ThreeRFormSpec Find(ThreeRShapeTier tier,string id) =>
        Choices(tier).FirstOrDefault(f=>string.Equals(f.Id,id,StringComparison.Ordinal));

    // Fixed namespaces + a form ID, not list position. Save IDs survive insertion or reordering.
    internal static string StableGuid(string purpose,ThreeRShapeTier tier,string id) {
        var bytes=System.Text.Encoding.UTF8.GetBytes("Qqyx3R.Form."+purpose+"."+tier+"."+id);
        using var hash=System.Security.Cryptography.SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(bytes),0,16).Replace("-","").ToLowerInvariant();
    }

    private static bool legacyReady, transferReady;
    internal static bool TransferReady => transferReady;
    internal static void Configure() {
        if (legacyReady) return;
        // Old saves refer directly to these blueprints. No optional art, prefab or
        // ability for a new form may be a dependency of this registration pass.
        foreach (var tier in (ThreeRShapeTier[])Enum.GetValues(typeof(ThreeRShapeTier))) {
            var forms = tier==ThreeRShapeTier.Alter ? ThreeRAlterForms.All : ThreeRHighForms.All;
            foreach (var form in forms) RegisterShape(tier,form,false);
        }
        legacyReady=true;
        Main.Log?.Log($"[3R Polymorph] Registered {Buffs.Count} legacy shape buffs.");
    }

    internal static void ConfigureTransfer() {
        if (transferReady) return;
        Configure();
        ThreeRTransferForms.Configure();
        foreach (var form in ThreeRTransferForms.Exclusive)
            RegisterShape(ThreeRShapeTier.Metamorphosis,form,true);
        transferReady=true;
        Main.Log?.Log($"[3R Polymorph] Registered {ThreeRTransferForms.Exclusive.Length} Metamorphic Transfer forms.");
    }

    private static void RegisterShape(ThreeRShapeTier tier,ThreeRFormSpec form,bool transfer) {
        if(Buffs.ContainsKey((tier,form.Id)))return;
        var ix="ShapeBuff."+tier+"."+form.Id;
        var description=Describe(form,tier);
        var icon=ShapeIcon();
        var cfg=BuffConfigurator.New("Qqyx3R.Shape."+tier+"."+form.Id,StableGuid("buff",tier,form.Id))
            .SetDisplayName(PsionClass.L(ix+".Name",form.En,form.Zh))
            .SetDescription(PsionClass.L(ix+".Desc",description.en,description.zh))
            .SetIcon(icon)
            .OnConfigure(bp=>bp.Stacking=StackingType.Stack)
            .AddComponent(new SpellDescriptorComponent { Descriptor=SpellDescriptor.Polymorph })
            .AddComponent(new ThreeRFormIdentity { FormSize=form.Size,PreservePhysical=tier==ThreeRShapeTier.Alter,
                Psionic=tier==ThreeRShapeTier.Metamorphosis });
        ThreeRFormBodies.AddTo(cfg,form);
        if(tier==ThreeRShapeTier.Metamorphosis)
            cfg.AddComponent(new AddFacts { m_Facts=new[] {
                BlueprintCore.Utils.BlueprintTool.GetRef<BlueprintUnitFactReference>("2f53c5a1c01047a5a8d93404927cdafd"),
            } });
        if(tier!=ThreeRShapeTier.Alter) {
            var scores=Physical(tier,form.Strength,form.Dexterity,form.Constitution);
            cfg.AddComponent(new ThreeRPhysicalStats {
                Strength=scores.str,Dexterity=scores.dex,Constitution=scores.con,
            });
            AddTraits(cfg,form);
        }
        if (transfer) ThreeRTransferForms.Attach(cfg,form);
        Buffs.Add((tier,form.Id),cfg.Configure());
    }

    private static Sprite ShapeIcon() {
        // Only a spell icon is reused; the character's actual portrait stays intact.
        return IconLoader.Load("Psionics/"+NativeIcons) ?? IconLoader.Load("Psionics/icon_dispel_psionics.png") ??
            BlueprintCore.Utils.BlueprintTool.Get<Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility>("4aa7942c3e62a164387a73184bca3fc1")?.Icon;
    }

    private static void AddTraits(BuffConfigurator cfg,ThreeRFormSpec f) {
        if(f.Pounce)cfg.AddMechanicsFeature(AddMechanicsFeature.MechanicsFeatureType.Pounce);
        if(f.Winged)cfg.AddMechanicsFeature(AddMechanicsFeature.MechanicsFeatureType.Flying);
        if(f.ImmuneElectricity)cfg.AddComponent(new AddEnergyImmunity { Type=DamageEnergyType.Electricity });
        if(f.ImmunePetrification) {
            cfg.AddComponent(new AddConditionImmunity { Condition=UnitCondition.Petrified });
            cfg.AddBuffDescriptorImmunity(descriptor:SpellDescriptor.Petrified);
        }
        if(f.SneakDice>0)cfg.AddComponent(new AddStatBonus {
            Stat=StatType.SneakAttack,Descriptor=ModifierDescriptor.UntypedStackable,Value=f.SneakDice,
        });
    }

    internal static (int str,int dex,int con) Physical(ThreeRShapeTier tier,int str,int dex,int con)=>
        tier==ThreeRShapeTier.Draconic?(str+8,dex,con+2):(str,dex,con);

    internal static int HdLimit(ThreeRShapeTier tier,int cl,int hd)=>tier switch {
        ThreeRShapeTier.Alter=>Math.Min(5,Math.Min(cl,hd)),
        ThreeRShapeTier.Polymorph=>Math.Min(15,Math.Min(cl,hd)),
        ThreeRShapeTier.Draconic=>Math.Min(20,hd),
        ThreeRShapeTier.Metamorphosis=>Math.Min(15,cl),
        _=>0,
    };

    internal static bool WithinOneSize(Size original,Size shape)=>Math.Abs((int)original-(int)shape)<=1;

    private static bool ActiveShape(Buff b)=>b?.Active==true && b.Blueprint.GetComponent<Polymorph>()!=null;
    private static bool OurShape(Buff b)=>b?.Blueprint?.GetComponent<ThreeRFormIdentity>()!=null;

    private static Buff[] ActiveShapes(UnitEntityData unit)=>unit.Buffs.Enumerable.Where(ActiveShape).ToArray();

    internal static ThreeRFormIdentity GetActiveForm(UnitEntityData unit)=>unit?.Body?.IsPolymorphed==true
        ? unit.Buffs.Enumerable.Where(b=>b.Active && !b.IsSuppressed)
            .Select(b=>b.Blueprint.GetComponent<ThreeRFormIdentity>()).FirstOrDefault(f=>f!=null)
        : null;

    internal static bool ValidBodyTarget(UnitEntityData target) =>
        target?.IsInGame==true && !target.State.IsDead && target.View!=null && !target.Destroyed &&
        !target.Descriptor.IsUndead && !target.State.HasCondition(UnitCondition.Petrified) &&
        ThreeRAlterForms.OriginalType(target)!=ThreeRCreatureKind.Construct;

    internal static bool MayUse(ThreeRShapeTier tier,ThreeRFormSpec form,UnitEntityData caster,UnitEntityData target,int casterLevel) {
        if(form==null || caster==null || !ValidBodyTarget(target))return false;
        if(tier!=ThreeRShapeTier.Polymorph && caster!=target ||
            tier==ThreeRShapeTier.Polymorph && caster!=target && (!caster.IsAlly(target) || caster.IsEnemy(target)))return false;
        if(form.HD>HdLimit(tier,casterLevel,target.Descriptor.Progression.CharacterLevel))return false;
        if(tier==ThreeRShapeTier.Metamorphosis &&
            (!PsionL4Utility.MetamorphosisEnabled || !ThreeRTransferForms.CanSee(target,form)))return false;
        if(tier==ThreeRShapeTier.Alter && (ThreeRAlterForms.OriginalType(target)!=form.Kind ||
                !WithinOneSize(target.OriginalSize,form.Size)))return false;
        // Leave permanent racial/story forms alone, and don't try to tear down anatomy
        // imposed by a separate permanent feature rather than by an ordinary spell buff.
        if(target.Body.IsPolymorphed) {
            var previous=ActiveShapes(target);
            if(previous.Length==0 || previous.Any(b=>b.IsPermanent&&!OurShape(b)))return false;
        }
        return true;
    }

    internal static bool Apply(ThreeRShapeTier tier,ThreeRFormSpec form,AbilityExecutionContext context,UnitEntityData target,TimeSpan duration) {
        if(context?.MaybeCaster is not { } caster || duration<=TimeSpan.Zero ||
            !MayUse(tier,form,caster,target,context.Params.CasterLevel) ||
            !Buffs.TryGetValue((tier,form.Id),out var bp))return false;
        var buff=target.Descriptor.AddBuff(bp,context,duration);
        if(buff?.Active!=true || !ReferenceEquals(buff.Blueprint,bp) || !target.Body.IsPolymorphed)return false;
        buff.IsFromSpell=true;
        if(tier!=ThreeRShapeTier.Alter)ThreeRPhysicalStats.HealAsRest(target);
        return true;
    }

    private static IEnumerable<Buff> DismissibleBy(UnitEntityData caster,UnitEntityData target=null) {
        if(caster==null)yield break;
        var units=target!=null?(IEnumerable<UnitEntityData>)new[]{target}:Game.Instance?.State?.Units;
        if(units==null)yield break;
        foreach(var unit in units)
            if(unit?.IsInGame==true)
                foreach(var buff in unit.Buffs.Enumerable)
                    if(buff.Active && buff.Blueprint.GetComponent<ThreeRFormIdentity>() is { Psionic:false } &&
                        ReferenceEquals(buff.Context?.MaybeCaster,caster))yield return buff;
    }

    internal static bool HasDismissibleBy(UnitEntityData caster,UnitEntityData target=null)=>DismissibleBy(caster,target).Any();

    internal static bool DismissBy(UnitEntityData caster,UnitEntityData target=null) {
        var buff=DismissibleBy(caster,target).FirstOrDefault();
        if(buff==null)return false;
        buff.Remove();
        return true;
    }

    internal static bool DismissMetamorphosis(UnitEntityData caster) {
        var buff=caster?.Buffs.Enumerable.FirstOrDefault(b=>b.Active &&
            b.Blueprint.GetComponent<ThreeRFormIdentity>() is { Psionic:true });
        if(buff==null)return false;
        buff.Remove();
        return true;
    }

    internal static (string en,string zh) Describe(ThreeRFormSpec form,ThreeRShapeTier tier) {
        var en=new List<string>(); var zh=new List<string>();
        void Add(string e,string z) {en.Add(e);zh.Add(z);}
        string zhSize=form.Size switch {Size.Small=>"小型",Size.Medium=>"中型",Size.Large=>"大型",Size.Huge=>"超大型",_=>form.Size.ToString()};
        int travel=form.Winged&&form.FlyFeet>0?form.FlyFeet:form.SpeedFeet;
        Add($"{form.Size}; {form.HD} HD; +{form.NaturalArmor} natural armor; {travel} ft. speed",
            $"{zhSize}，{form.HD} HD，天生防御 +{form.NaturalArmor}，速度 {travel} 尺");
        if(tier!=ThreeRShapeTier.Alter) {
            var s=Physical(tier,form.Strength,form.Dexterity,form.Constitution);
            Add($"base Str {s.str}, Dex {s.dex}, Con {s.con}",$"基础力量 {s.str}、敏捷 {s.dex}、体质 {s.con}");
        } else Add("keeps ability scores","保留原本属性");
        if(form.KeepHands)Add("can wield equipment","可以持用武器");
        Add("retains spellcasting and psionics","保留施法与灵能");
        if(form.BiteCount>0)Add($"{form.BiteCount} {(form.SecondaryBite?"secondary ":"")}bite ({form.BiteDice}d{form.BiteDie})",
            $"{form.BiteCount} 次{(form.SecondaryBite?"次要":"")}啮咬（{form.BiteDice}d{form.BiteDie}）");
        if(form.ClawCount>0)Add($"{form.ClawCount} claws ({form.ClawDice}d{form.ClawDie})",$"{form.ClawCount} 次爪抓（{form.ClawDice}d{form.ClawDie}）");
        if(form.RakeCount>0)Add($"{form.RakeCount} rake ({form.RakeDice}d{form.RakeDie})",$"{form.RakeCount} 次耙抓（{form.RakeDice}d{form.RakeDie}）");
        if(form.SlamCount>0)Add($"{form.SlamCount} slams ({form.SlamDice}d{form.SlamDie})",$"{form.SlamCount} 次挥击（{form.SlamDice}d{form.SlamDie}）");
        if(form.ReachFeet>0)Add($"{form.ReachFeet} ft. reach",$"触及 {form.ReachFeet} 尺");
        if(form.Pounce)Add("pounce","猛扑");
        if(form.Winged)Add("native flight traits (no separate elevation)", "具有飞行特性（不单独控制高度）");
        if(form.ImmuneElectricity)Add("immune to electricity","电击免疫");
        if(form.ImmunePetrification)Add("immune to petrification","石化免疫");
        if(form.SneakDice>0)Add($"+{form.SneakDice}d6 sneak attack",$"偷袭 +{form.SneakDice}d6");
        return (string.Join("; ",en)+".",string.Join("；",zh)+"。");
    }

    [HarmonyPatch(typeof(BuffCollection),"PrepareFactForAttach")]
    private static class ShapeCompatibility {
        // This is after RuleCanApplyBuff but before the approved fact activates:
        // a rejected/stale cast must not strip a previously working form.
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BuffCollection __instance,Buff fact,ref Buff __result) {
            if(!ReferenceEquals(__result,fact) || fact?.Blueprint?.GetComponent<Polymorph>()==null ||
                __instance.Owner?.Unit is not { } unit)return;
            bool ours=OurShape(fact);
            var active=ActiveShapes(unit);
            if(!ours && !active.Any(OurShape))return;
            if(ours && ((unit.Body.IsPolymorphed && active.Length==0) ||
                        active.Any(b=>b.IsPermanent&&!OurShape(b)))) {
                __result=null;
                return;
            }
            if(ours && !ThreeRFormBodies.HasVisual(fact.Blueprint.GetComponent<Polymorph>(),unit)) {
                __result=null; // never swap only the mechanics when no proxy view can load
                return;
            }
            if(ours)ThreeRFormBodies.PrepareTarget(unit);
            foreach(var old in active)
                if(!ReferenceEquals(old,fact) && (ours||OurShape(old)))old.Remove();
            if(unit.Body.IsPolymorphed)__result=null;
        }
    }

    [HarmonyPatch(typeof(UnitPartSizeModifier),"UpdateSize")]
    private static class KeepFormSize {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(List<EntityFact> ___m_SizeChangeFacts) {
            if(___m_SizeChangeFacts==null)return;
            for(int i=___m_SizeChangeFacts.Count-1;i>=0;i--)
                if(___m_SizeChangeFacts[i] is Buff buff && buff.Blueprint.GetComponent<ThreeRFormIdentity>() is { } form) {
                    buff.Owner.State.Size=form.FormSize;
                    return;
                }
        }
    }
}
#endif
