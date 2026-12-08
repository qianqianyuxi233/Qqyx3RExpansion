using TMPro;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool confirmImplant;

    private float DrawPowerLink(float y) {
        var owner=unit;
        var ledger=pool;
        if(PsionPowerLink.Item==null || !PsionKalashtarRace.IsKalashtar(owner))return 0;
        var box=PsionNativeSkin.Box(content,"Power Link implants",4,y,Width-45,confirmImplant?135:96);
        PsionNativeSkin.Paint(box,PsionNativeSkin.CardAlt);
        var badge=PsionNativeSkin.Plate(box,"Power Link icon",8,6,35,35,UnityEngine.Color.white);
        badge.sprite=PsionPowerLink.Item.Icon;
        badge.preserveAspect=true;
        skin.Text(box,L("Power Link","能量纽带"),50,0,279,24,18,PsionNativeSkin.Gold,fullLine:true);
        var stored=skin.Text(box,"",50,25,358,21,13,PsionNativeSkin.Muted,fullLine:true);
        var implant=skin.Button(box,L("Implant","植入"),425,8,106,29,()=>{
            if(!OwnsCurrentPage(owner) || !PsionPowerLink.CanOperate(owner) || owner.IsInCombat
                || PsionPowerLink.InPack(owner)<=0)return;
            confirmImplant=!confirmImplant;
            Refresh();
        },PsionNativeSkin.Confirm);
        var budget=skin.Text(box,"",12,49,325,40,14,PsionNativeSkin.White,fullLine:true);
        void Choose(int delta) {
            if(!OwnsCurrentPage(owner))return;
            ledger.SetArmedLinks(delta==0?0:delta==int.MaxValue?ledger.ChargedLinks:ledger.ArmedLinks+delta);
            Refresh();
        }
        var minus=skin.Button(box,"−",351,54,40,28,()=>Choose(-1));
        var plus=skin.Button(box,"+",395,54,40,28,()=>Choose(1));
        var all=skin.Button(box,L("All","全部"),441,54,43,28,()=>Choose(int.MaxValue));
        var clear=skin.Button(box,L("Clear","清空"),489,54,43,28,()=>Choose(0));
        var implantLabel=implant.GetComponentInChildren<TextMeshProUGUI>();
        refreshRows.Add(()=>{
            int inPack=PsionPowerLink.InPack(owner), armed=ledger.ArmedLinks;
            int capacity=ledger.LinkCapacity;
            int active=ledger.Implants;
            int uses=ledger.LinkUses, maxUses=PsionPowerLink.DailyUses*active;
            stored.text=L($"Implanted {active} · Uses {uses}/{maxUses} · In pack {inPack}",
                $"已植入 {active} 枚 · 次数 {uses}/{maxUses} · 背包 {inPack} 枚");
            budget.text=ledger.LinkPending?L("Committed to current cast","梦晶已为当前显能预留"):
                L($"Armed {armed}/{capacity}  ·  Next augment: up to +{2*armed} PP",
                  $"已预备 {armed}/{capacity} 枚  ·  下次增幅最多 +{2*armed} PP");
            implant.interactable=inPack>0&&!owner.IsInCombat;
            if(implantLabel!=null)implantLabel.text=owner.IsInCombat?L("Out of combat","仅限战斗外"):L("Implant","植入");
            bool allow=PsionPowerLink.CanOperate(owner)&&!ledger.LinkPending;
            minus.interactable=clear.interactable=allow&&armed>0;
            plus.interactable=all.interactable=allow&&armed<ledger.ChargedLinks;
        });
        if(!confirmImplant)return 101;
        var extra=PsionNativeSkin.Box(box,"Confirm Power Link",6,91,Width-57,37);
        PsionNativeSkin.Paint(extra,PsionNativeSkin.ButtonBase);
        skin.Text(extra,L("Bind one shard permanently to this character?","永久植入 1 枚，晶体将从背包移除。"),
            9,1,329,33,14,PsionNativeSkin.Gold,fullLine:true);
        skin.Button(extra,L("Cancel","取消"),343,4,73,28,()=>{
            if(OwnsCurrentPage(owner)){confirmImplant=false;Refresh();}
        });
        var go=skin.Button(extra,L("Confirm","确认植入"),421,4,103,28,()=>{
            if(!OwnsCurrentPage(owner))return;
            if(PsionPowerLink.Implant(owner))confirmImplant=false;
            Refresh();
        },PsionNativeSkin.Confirm);
        refreshRows.Add(()=>go.interactable=!owner.IsInCombat&&PsionPowerLink.InPack(owner)>0);
        return 140;
    }
}
