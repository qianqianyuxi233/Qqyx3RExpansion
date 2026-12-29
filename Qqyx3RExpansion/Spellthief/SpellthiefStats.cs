using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Utils;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using Method=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Method;
using Basic=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Basic;
using Element=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Element;
using Hand=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Hand;
using Loot=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Loot;
using Bucket=Qqyx3RExpansion.Spellthief.SpellthiefPanel.Bucket;

namespace Qqyx3RExpansion.Spellthief;

[TypeId("1937ced7518447209b8d05a6c396c745")]
public sealed class SpellthiefStatPart:UnitPart {
    public sealed class Transfer {
        [JsonProperty] internal string Id, Name, SourceName, DonorId, RecipientFact, DonorFact;
        [JsonProperty] internal Method Kind;
        [JsonProperty] internal bool Cancelled;
        [JsonProperty] internal long Ends;
        [JsonProperty] internal UnitReference Donor;
        [JsonIgnore] internal WeakReference<UnitEntityData> LiveDonor;
        [JsonProperty] internal string Group;
    }
    [JsonProperty] internal List<Transfer> Transfers=new();
}
[TypeId("b4d1cb4da98a402aa45c2cdafe33bd65")]
public sealed class SpellthiefStatDonorPart:UnitPart {
    [JsonProperty] internal long Until;
}
internal static class SpellthiefStats {
    private static readonly Dictionary<string,BlueprintBuff> Buffs=new(StringComparer.Ordinal);
    private static readonly Dictionary<BlueprintBuff,(DamageEnergyType Type,int Amount)> ElementLoss=new();
    private static BlueprintBuff srLoss;
    private static readonly HashSet<BlueprintBuff> BasicLoss=new();
    private static long Now=>Game.Instance.TimeController.GameTime.Ticks;
    private static string GuidFor(string key){
        using var sha=SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("qqyx3r.spellthief.stat."+key))).Replace("-","").Substring(0,32).ToLowerInvariant();
    }
    private static string L(string en,string zh)=>SpellthiefPanel.L(en,zh);
    private static string EnergyName(Element e,string zh)=>L(e==Element.Electricity?"Electricity":e.ToString(),zh);
    private static string BasicName(Basic b,string zh)=>L(b==Basic.BAB?"Base attack bonus":b==Basic.AllSaves?"All saving throws":b.ToString(),zh);
    private static BlueprintBuff Make(string key,string name,string description,params BlueprintComponent[] components) {
        var cfg=BuffConfigurator.New("QqyxSpellthief."+key,GuidFor(key))
            .SetDisplayName(LocalizationTool.CreateString("Qqyx.Spellthief.Stat."+key,name))
            .SetDescription(LocalizationTool.CreateString("Qqyx.Spellthief.Stat."+key+".Desc",description))
            .SetIcon(NewResourceArt.For(GuidFor(key))).SetStacking(StackingType.Stack);
        foreach(var comp in components)cfg.AddComponent(comp);
        return Buffs[key]=cfg.Configure();
    }
    private static readonly (Element Key,DamageEnergyType Type,string Name)[] Elements={
        (Element.Acid,DamageEnergyType.Acid,"强酸"),(Element.Cold,DamageEnergyType.Cold,"寒冷"),(Element.Electricity,DamageEnergyType.Electricity,"电击"),
        (Element.Fire,DamageEnergyType.Fire,"火焰"),(Element.Sonic,DamageEnergyType.Sonic,"音波")
    };
    private static readonly (Basic Key,StatType[] Stats,string Name)[] Basics={
        (Basic.BAB,new[]{StatType.BaseAttackBonus},"基本攻击加值"),(Basic.Strength,new[]{StatType.Strength},"力量"),
        (Basic.Dexterity,new[]{StatType.Dexterity},"敏捷"),(Basic.Constitution,new[]{StatType.Constitution},"体质"),
        (Basic.Intelligence,new[]{StatType.Intelligence},"智力"),(Basic.Wisdom,new[]{StatType.Wisdom},"感知"),(Basic.Charisma,new[]{StatType.Charisma},"魅力"),
        (Basic.AllSaves,new[]{StatType.SaveFortitude,StatType.SaveReflex,StatType.SaveWill},"全部豁免")
    };
    internal static void Configure() {
        foreach(var e in Elements)for(int n=1;n<=30;n++) {
            string k="energy."+e.Key+"."+n;
            Make(k+".gain",L("Stolen "+EnergyName(e.Key,e.Name)+" resistance "+n,"盗取"+e.Name+"抗力 "+n),L("Gain stolen energy resistance for 1 minute.","获得盗取的元素抗力，持续1分钟。"),new AddDamageResistanceEnergy{Type=e.Type,Value=n});
            ElementLoss[Make(k+".loss",L(EnergyName(e.Key,e.Name)+" resistance stolen −"+n,e.Name+"抗力被盗 −"+n),L("Your resistance to this energy type has been stolen.","该元素抗力已被盗取。"))]=(e.Type,n);
        }
        foreach(var b in Basics){
            Make("basic."+b.Key+".gain",L("Stolen "+BasicName(b.Key,b.Name)+" +2","盗取"+b.Name+" +2"),L("Gain the stolen basic trait for 1 minute.","获得盗取的基础能力，持续1分钟。"),b.Stats.Select(s=>(BlueprintComponent)new AddStatBonus{Stat=s,Value=2,Descriptor=ModifierDescriptor.UntypedStackable}).ToArray());
            BasicLoss.Add(Make("basic."+b.Key+".loss",L(BasicName(b.Key,b.Name)+" stolen −2",b.Name+"被盗 −2"),L("Your basic trait has been stolen.","该基础能力已被盗取。"),b.Stats.Select(s=>(BlueprintComponent)new AddStatBonus{Stat=s,Value=-2,Descriptor=ModifierDescriptor.UntypedStackable}).ToArray()));
        }
        srLoss=Make("sr.loss",L("Spell resistance stolen −5","法术抗力被盗 −5"),L("Your spell resistance is reduced by 5.","法术抗力降低5点。"));
        for(int n=1;n<=25;n++)Make("sr.gain."+n,L("Stolen spell resistance "+n,"盗取法术抗力 "+n),L("Gain the stolen spell resistance for a number of rounds equal to your Charisma modifier (minimum 1).","获得盗取的法术抗力，持续等于魅力调整值的轮数（至少1轮）。"),new AddSpellResistance{Value=n});
    }
    private static bool Active(Buff b)=>b!=null&&b.Active&&!b.IsSuppressed;
    private static Buff Find(UnitEntityData u,string id)=>u?.Buffs.Enumerable.FirstOrDefault(b=>b.UniqueId==id);
    private static IEnumerable<Buff> ActiveBuffs(UnitEntityData u)=>u?.Buffs.Enumerable.Where(Active)??Enumerable.Empty<Buff>();
    private static UnitEntityData FindUnit(string id)=>new UnitReference(id).Value??Game.Instance.State.Units.FirstOrDefault(x=>x.UniqueId==id);
    private static UnitEntityData Donor(SpellthiefStatPart.Transfer x){
        if(x.LiveDonor!=null&&x.LiveDonor.TryGetTarget(out var live)&&live.UniqueId==x.DonorId&&!live.DestroyMark)return live;
        return x.Donor.Value??FindUnit(x.DonorId);
    }
    private static void Cancel(UnitEntityData thief,SpellthiefStatPart.Transfer x) {
        x.Cancelled=true;
        Find(thief,x.RecipientFact)?.Remove();
        Find(Donor(x),x.DonorFact)?.Remove();
    }
    private static bool Gain(UnitEntityData thief,UnitEntityData target,Method m,string group,string name,BlueprintBuff gain,BlueprintBuff loss,TimeSpan duration) {
        if(gain==null||loss==null)return false;
        var part=thief.Ensure<SpellthiefStatPart>();var donorPart=target.Ensure<SpellthiefStatDonorPart>();var now=Now;
        var existing=part.Transfers.Where(x=>!x.Cancelled&&x.Ends>now).ToArray();
        if(m!=Method.Basic && existing.Any(x=>x.Group==group))return false;
        Buff a=null,b=null;
        try {
            a=thief.Buffs.AddBuff(gain,thief,duration);
            b=target.Buffs.AddBuff(loss,thief,duration);
            if(a==null||b==null||!a.Active||!b.Active)throw new InvalidOperationException("native stat transfer not accepted");
            if(m==Method.Basic)foreach(var old in existing.Where(x=>x.Kind==Method.Basic))Cancel(thief,old);
            part.Transfers.Add(new SpellthiefStatPart.Transfer {
                Id=Guid.NewGuid().ToString("N"),Name=name,Kind=m,Group=group,SourceName=target.CharacterName,
                DonorId=target.UniqueId,Donor=target,LiveDonor=new WeakReference<UnitEntityData>(target),RecipientFact=a.UniqueId,DonorFact=b.UniqueId,Ends=now+duration.Ticks
            });
            donorPart.Until=Math.Max(donorPart.Until,now+duration.Ticks);
            return true;
        } catch(Exception ex) { a?.Remove();b?.Remove();Main.Log?.Log("[Spellthief] stat transfer rollback: "+ex.Message);return false; }
    }
    internal sealed record StatCandidate(string Id,string Name,Func<bool> Apply,int Value);
    private static int Resistance(UnitEntityData target,DamageEnergyType type) =>
        target.Get<UnitPartDamageReduction>()?.AllSources.Where(x=>x.Settings is AddDamageResistanceEnergy e&&e.Type==type)
            .Select(x=>x.GetCurrentValue()).DefaultIfEmpty(0).Max()??0;
    private static int ActualSR(UnitEntityData target) {
        var p=target.Get<UnitPartSpellResistance>();
        return p==null?0:Math.Max(0,p.SRs.Where(x=>!x.Alignment.HasValue&&!x.SpellSchool.HasValue&&!x.SpellDescriptor.HasValue)
            .Select(x=>x.Value).DefaultIfEmpty(0).Max()-p.AllSRPenalty+p.Bonuses.Values.Sum()-SRPenalty(target));
    }
    internal static IEnumerable<StatCandidate> Candidates(UnitEntityData thief,UnitEntityData target,Method m,Hand h) {
        var lv=SpellthiefRuntime.Level(thief);
        if(m==Method.Resistance&&lv>=3) {
            int cap=lv>=19?30:lv>=11?20:10;
            var list=new List<StatCandidate>();
            foreach(var e in Elements.Where(x=>h.Element==Element.Auto||h.Element==x.Key)){
                int res=Resistance(target,e.Type);
                bool immune=target.Get<UnitPartDamageReduction>()?.IsImmune(e.Type)==true;
                int amount=immune?cap:Math.Min(cap,res);
                if(amount<1)continue;
                string k="energy."+e.Key+"."+amount;
                var group="energy."+e.Key;
                if(thief.Get<SpellthiefStatPart>()?.Transfers.Any(t=>t.Ends>Now&&!t.Cancelled&&t.Group==group)==true)continue;
                list.Add(new StatCandidate(group,L(EnergyName(e.Key,e.Name)+" resistance "+amount,e.Name+"抗力 "+amount),()=>Gain(thief,target,m,group,L(EnergyName(e.Key,e.Name)+" resistance "+amount,e.Name+"抗力 "+amount),Buffs[k+".gain"],Buffs[k+".loss"],TimeSpan.FromMinutes(1)),amount));
            }
            foreach(var x in list.OrderByDescending(x=>x.Value).ThenBy(x=>x.Id))yield return x;
        } else if(m==Method.Basic&&lv>=11) {
            foreach(var e in Basics.Where(x=>h.Basic==Basic.Auto||h.Basic==x.Key)){
                int actual=e.Stats.Min(x=>target.Stats.GetStat(x)?.ModifiedValue??0);
                if(actual<2 && e.Key!=Basic.AllSaves)continue;
                string k="basic."+e.Key;
                yield return new StatCandidate(k,BasicName(e.Key,e.Name)+" +2",()=>Gain(thief,target,m,"basic",BasicName(e.Key,e.Name)+" +2",Buffs[k+".gain"],Buffs[k+".loss"],TimeSpan.FromMinutes(1)),actual);
            }
        } else if(m==Method.SpellResistance&&lv>=15) {
            int original=ActualSR(target),amount=Math.Min(Math.Min(25,lv+5),original);
            // A donor already missing SR cannot be used again until that exact penalty has expired.
            if(amount>0&&SRPenalty(target)==0)
                yield return new StatCandidate("sr",L("Spell resistance "+amount,"法术抗力 "+amount),()=>Gain(thief,target,m,"sr",L("Spell resistance "+amount,"法术抗力 "+amount),Buffs["sr.gain."+amount],srLoss,TimeSpan.FromSeconds(Math.Max(1,thief.Stats.Charisma.Bonus)*6)),amount);
        }
    }
    internal static IEnumerable<Loot> Inventory(UnitEntityData u) {
        var p=u.Get<SpellthiefStatPart>();
        if(p==null)yield break;
        foreach(var x in p.Transfers.Where(t=>!t.Cancelled&&t.Ends>Now&&Active(Find(u,t.RecipientFact))))
            yield return new Loot(x.Id,Bucket.Temporary,Find(u,x.RecipientFact)?.Blueprint?.Name??x.Name,Icon:Find(u,x.RecipientFact)?.Blueprint?.Icon,Source:x.SourceName,SourceKind:L("Stolen trait or resistance","基础能力／抗力"),
                Remaining:SpellthiefRuntime.FormatTime(TimeSpan.FromTicks(x.Ends-Now).TotalSeconds),Status:L("Active","暂时生效"));
    }
    internal static void Tick() {
        foreach(var u in Game.Instance.Player.PartyAndPets) {
            var p=u?.Get<SpellthiefStatPart>();
            if(p==null)continue;
            foreach(var x in p.Transfers.ToArray()) {
                if(x.Ends<=Now){p.Transfers.Remove(x);continue;}
                if(x.Cancelled) {
                    var target=Donor(x);
                    if(target!=null){Find(target,x.DonorFact)?.Remove();p.Transfers.Remove(x);}
                } else if(!Active(Find(u,x.RecipientFact)))Cancel(u,x);
            }
        }
    }
    internal static bool HasActiveDonorLoss(UnitEntityData u)=>(u?.Get<SpellthiefStatDonorPart>()?.Until??0)>Now&&u.Buffs.Enumerable.Any(b=>b!=null&&b.TimeLeft>TimeSpan.Zero&&(ReferenceEquals(b.Blueprint,srLoss)||BasicLoss.Contains(b.Blueprint)||ElementLoss.ContainsKey(b.Blueprint)))==true;
    private static int SRPenalty(UnitEntityData u)=>ActiveBuffs(u).Count(b=>ReferenceEquals(b.Blueprint,srLoss))*5;
    [HarmonyPatch(typeof(AddDamageResistanceBase.ComponentRuntime),nameof(AddDamageResistanceBase.ComponentRuntime.GetValue))]
    private static class ResistPenalty {
        private static void Postfix(AddDamageResistanceBase.ComponentRuntime __instance,ref int __result){
            if(!SpellthiefRuntime.Ready||__instance.Settings is not AddDamageResistanceEnergy e||__result<=0)return;
            var u=__instance.Owner as UnitEntityData;
            int penalty=ActiveBuffs(u).Sum(b=>ElementLoss.TryGetValue(b.Blueprint,out var n)&&n.Type==e.Type?n.Amount:0);
            __result=Math.Max(0,__result-penalty);
        }
    }
    [HarmonyPatch(typeof(UnitPartSpellResistance),nameof(UnitPartSpellResistance.GetValue),new[]{typeof(MechanicsContext)})]
    private static class SRContextPenalty {
        private static void Postfix(UnitPartSpellResistance __instance,ref int __result) {
            if(SpellthiefRuntime.Ready)__result=Math.Max(0,__result-SRPenalty(__instance.Owner.Unit));
        }
    }
    [HarmonyPatch(typeof(UnitPartSpellResistance),nameof(UnitPartSpellResistance.GetValue),new[]{typeof(BlueprintAbility),typeof(UnitEntityData)})]
    private static class SRAbilityPenalty {
        private static void Postfix(UnitPartSpellResistance __instance,ref int __result) {
            if(SpellthiefRuntime.Ready)__result=Math.Max(0,__result-SRPenalty(__instance.Owner.Unit));
        }
    }
}
