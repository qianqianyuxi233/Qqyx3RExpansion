using Kingmaker.EntitySystem.Entities;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool studyExpandedKnowledge;
    private string openFeatsFor;

    private int NextExpandedSlot(UnitEntityData owner) {
        int slots=PsionM4Expanded.Slots(owner);
        var picks=PsionM4Expanded.Choices(owner);
        for(int i=1;i<=slots;i++)if(!picks.ContainsKey(i))return i;
        return 0;
    }
    private bool StudyExtra=>learning&&studyExpandedKnowledge&&PsionM4Expanded.Slots(unit)>0;
    private float DrawM4StudySwitcher(float y) {
        if(!learning || PsionM4Expanded.Slots(unit)<=0)return 0;
        var who=unit;
        var line=PsionNativeSkin.Box(content,"M4 learning source",4,y,Width-45,36);
        PsionNativeSkin.Paint(line,PsionNativeSkin.CardAlt);
        skin.Button(line,L("Class picks","职业名额"),8,3,226,29,()=>{
            if(!OwnsCurrentPage(who))return;
            studyExpandedKnowledge=false;pending=learnNotice=variantsFor=null;Refresh();
        },StudyExtra?PsionNativeSkin.Card:PsionNativeSkin.ButtonActive);
        skin.Button(line,L("Expanded Knowledge","扩展知识"),240,3,288,29,()=>{
            if(!OwnsCurrentPage(who))return;
            studyExpandedKnowledge=true;pending=learnNotice=variantsFor=null;Refresh();
        },StudyExtra?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card);
        return 41;
    }
    private float DrawM4Casting(PsionLearning.Power power,float y) {
        var owner=unit;
        int max=PsionM4Overchannel.Max(owner);
        bool canEmpower=PsionM4Feats.HasEmpower(owner)&&PsionM4Empower.Supports(power.Id);
        bool canDelay=PsionM4Feats.HasDelay(owner)&&PsionM4Delay.Supports(power.Id);
        bool canMax=PsionM4Metapsionics.Has(owner,PsionM4Metapsionics.Maximize)&&PsionM4Metapsionics.MaximizeSupports(power.Id);
        bool canQuick=PsionM4Metapsionics.Has(owner,PsionM4Metapsionics.Quicken)&&PsionM4Metapsionics.QuickenSupports(power.Id)
            && power.Ability?.ActionType==Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Standard;
        bool canTwin=PsionM4Metapsionics.Has(owner,PsionM4Metapsionics.Twin)&&PsionM4Metapsionics.TwinSupports(power.Id);
        bool hasFeats=max>0||canEmpower||canDelay||canMax||canQuick||canTwin;
        if(!hasFeats&&pool.Implants==0)return 0;
        var line=PsionNativeSkin.Box(content,power.Id+" feat settings",4,y,Width-45,34);
        PsionNativeSkin.Paint(line,PsionNativeSkin.CardAlt);
        var caption=skin.Text(line,"",9,1,406,30,14,PsionNativeSkin.Muted,fullLine:true);
        if(hasFeats)skin.Button(line,L("Cast feats","显能专长"),416,3,115,27,()=>{
            if(!OwnsCurrentPage(owner))return;
            openFeatsFor=openFeatsFor==power.Id?null:power.Id;Refresh();
        },openFeatsFor==power.Id?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card);
        refreshRows.Add(()=>{
            var c=PsionM4CastSettings.Read(owner,power.Id);
            string tags=(c.Overchannel>0?$" · ML +{c.Overchannel}":"")+
                (c.Empowered?L(" · Empower"," · 强效"):"")+
                (c.Extended?L(" · Extend"," · 延时"):"");
            tags+=(c.Maximized?L(" · Maximize"," · 极效"):"")+(c.Quickened?L(" · Quicken"," · 瞬发"):"")+(c.Twinned?L(" · Twin"," · 双发"):"");
            int extra=PsionAugmentMenu.Extra(owner,power.Id);
            int link=PsionicManifesting.LinkCredit(extra,pool.AvailableLinks);
            int price=power.Cost+extra+c.MetaCost-link;
            caption.text=L("Cost ","本次预算 ")+price+" PP"+tags;
            if(link>0)caption.text+=L($" · Link +{link}",$" · 梦晶增幅 +{link}");
        });
        if(!hasFeats||openFeatsFor!=power.Id)return 38;

        var body=PsionNativeSkin.Box(content,power.Id+" feat controls",4,y+36,Width-45,136);
        PsionNativeSkin.Paint(body,PsionNativeSkin.ButtonBase);
        var msg=skin.Text(body,"",9,78,516,53,13,PsionNativeSkin.Muted,fullLine:true);
        void Change(int choice) {
            if(!OwnsCurrentPage(owner))return;
            var current=PsionM4CastSettings.Read(owner,power.Id);
            var next=choice switch {
                0 when max>0=>current with {Overchannel=(current.Overchannel+1)%(max+1)},
                1 when canEmpower=>current with {Empowered=!current.Empowered},
                2 when canDelay=>current with {Extended=!current.Extended},
                3 when canMax=>current with {Maximized=!current.Maximized},
                4 when canQuick=>current with {Quickened=!current.Quickened},
                5 when canTwin=>current with {Twinned=!current.Twinned},
                _=>current,
            };
            if(next.MetaCount>PsionM4Metapsionics.Capacity(owner)) {
                msg.text=L("Turn off another metapsionic feat first.","请先关闭另一项超能专长。");
                return;
            }
            PsionM4CastSettings.Set(owner,power.Id,next);
            Refresh();
        }
        Button over=max>0?skin.Button(body,"",8,6,179,30,()=>Change(0),PsionNativeSkin.Card,fontSize:12):null;
        Button empower=canEmpower?skin.Button(body,"",193,6,160,30,()=>Change(1),PsionNativeSkin.Card):null;
        Button delay=canDelay?skin.Button(body,"",359,6,172,30,()=>Change(2),PsionNativeSkin.Card):null;
        Button maxed=canMax?skin.Button(body,"",8,42,179,30,()=>Change(3),PsionNativeSkin.Card):null;
        Button quick=canQuick?skin.Button(body,"",193,42,160,30,()=>Change(4),PsionNativeSkin.Card):null;
        Button twin=canTwin?skin.Button(body,"",359,42,172,30,()=>Change(5),PsionNativeSkin.Card):null;
        refreshRows.Add(()=>{
            var c=PsionM4CastSettings.Read(owner,power.Id);
            int selfDamage=PsionM4Overchannel.DamageDice(owner,c.Overchannel);
            if(over!=null)over.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=
                L("Overchannel","超限显能")+(c.Overchannel==0?" · "+L("Off","关闭"):
                    $" +{c.Overchannel} / "+(selfDamage==0?L("no damage","无伤害"):$"{selfDamage}d8"));
            if(empower!=null)empower.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=
                L("Empower","强效")+(c.Empowered?" +2 PP":" · "+L("Off","关闭"));
            if(delay!=null)delay.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=
                L("Extend","延时")+(c.Extended?" +2 PP":" / "+L("Off","关闭"));

            string State(bool enabled,int cost)=>enabled?" +"+cost+" PP":" / "+L("Off","关闭");
            if(maxed!=null)maxed.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=L("Maximize","极效")+State(c.Maximized,4);
            if(quick!=null)quick.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=L("Quicken","瞬发")+State(c.Quickened,6);
            if(twin!=null)twin.GetComponentInChildren<TMPro.TextMeshProUGUI>().text=L("Twin","双发")+State(c.Twinned,6);
            msg.text=L($"Metapsionic feats: {c.MetaCount}/{PsionM4Metapsionics.Capacity(owner)}",
                $"超能专长：{c.MetaCount}/{PsionM4Metapsionics.Capacity(owner)}");
        });
        return 176;
    }
}
