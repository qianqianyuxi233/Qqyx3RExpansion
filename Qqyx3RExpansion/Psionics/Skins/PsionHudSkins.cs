using Kingmaker;
using Kingmaker.Blueprints.Items;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.MVVM._VM.Tooltip.Templates;
using Kingmaker.UI.MVVM._VM.Tooltip.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private bool skinsPage;
    private string skinNotice;

    private void OpenSkinsPage() {
        if(skinsPage || unit==null || !OwnsCurrentPage(unit)) return;
        skinsPage=true; skinNotice=null;
        ResetRows(true);
        Refresh();
    }

    private void UpdateSkinTabs(bool showSkins) {
        bool hasPowers=pool!=null;
        learnTab.gameObject.SetActive(hasPowers);
        augmentTab.gameObject.SetActive(hasPowers);
        PsionNativeSkin.At((RectTransform)skinsTab.transform,hasPowers?266:16,58,104,25);
        ((Image)skinsTab.targetGraphic).color=showSkins?PsionNativeSkin.ButtonActive:PsionNativeSkin.ButtonBase;
        if(!showSkins)return;
        ((Image)learnTab.targetGraphic).color=((Image)augmentTab.targetGraphic).color=PsionNativeSkin.ButtonBase;
        bool hasClass=hasPowers && PsionClass.Level(unit)>0;
        learnTab.interactable=hasClass;
        augmentTab.interactable=hasPowers;
    }

    private void RefreshSkinPage() {
        var owner=unit;
        UpdateSkinTabs(true);
        title.text=owner.CharacterName.ToString();
        var equipped=PsionSkins.Equipped(owner);
        var stock=PsionSkins.Items?.Where(item=>item!=null && PsionSkins.InPack(owner,item)>0).ToArray()
            ?? Array.Empty<BlueprintItem>();
        counter.text=equipped==null?L("Skin slot: 0/1","灵皮槽：0/1"):L("Skin slot: 1/1","灵皮槽：1/1");
        footer.text=skinNotice ?? (Game.Instance.Player.IsInCombat || owner.IsInCombat
            ? L("Implant and remove skins outside combat.","灵皮仅可在战斗外植入或移除。")
            : L("Use active skin abilities from the native action bar.","主动灵皮能力请从游戏动作栏使用。"));
        string key="Skin:"+equipped?.AssetGuid.ToString()+":"+string.Join(",",stock.Select(item=>item.AssetGuid.ToString()));
        if(rowKey!=key) {
            rowKey=key;
            DrawSkinRows(owner,equipped,stock);
        }
        foreach(var apply in refreshRows) apply();
    }

    private void DrawSkinRows(UnitEntityData owner,BlueprintItem equipped,BlueprintItem[] stock) {
        refreshRows.Clear();
        for(int i=content.childCount-1;i>=0;i--) {
            var child=content.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }

        bool OwnsSkinPage() => skinsPage && expanded && OwnsCurrentPage(owner);
        bool CanChange() => OwnsSkinPage() && PsionSkins.CanChange(owner)
            && ReferenceEquals(PsionSkins.Equipped(owner),equipped);

        void Details(BlueprintItem item) {
            if(!OwnsSkinPage())return;
            var template=new TooltipTemplateItem(item);
            requestedDetail=template;
            try { TooltipHelper.ShowInfo(template,null); }
            finally { requestedDetail=null; }
        }

        const float itemW=Width-45;
        float y=4;
        var slot=PsionNativeSkin.Box(content,"Psionic skin slot",4,y,itemW,84);
        PsionNativeSkin.Paint(slot,PsionNativeSkin.Card);
        skin.Text(slot,L("EQUIPPED SKIN","当前灵皮"),11,2,395,24,14,PsionNativeSkin.Gold,true);
        if(equipped==null) {
            skin.Text(slot,L("Slot empty","未植入灵皮"),11,27,495,45,17,PsionNativeSkin.Muted);
        } else {
            var icon=PsionNativeSkin.Plate(slot,"Equipped skin icon",11,33,38,38,Color.white);
            icon.sprite=equipped.Icon; icon.preserveAspect=true;
            if(icon.sprite==null)icon.color=PsionNativeSkin.Deep;
            skin.Text(slot,equipped.Name,59,29,280,24,16,PsionNativeSkin.White,true);
            var uses=skin.Text(slot,"",59,52,280,21,13,PsionNativeSkin.Muted);
            skin.Button(slot,L("Details","详情"),351,39,76,27,()=>Details(equipped),PsionNativeSkin.CardAlt,13);
            var remove=skin.Button(slot,L("Remove","移除"),434,39,96,27,()=>{
                if(!CanChange())return;
                skinNotice=PsionSkins.Remove(owner)
                    ? L("Skin returned to the backpack.","已移除灵皮并放回背包。")
                    : L("Could not remove the skin.","未能移除灵皮。");
                Refresh();
            },PsionNativeSkin.Confirm,13);
            refreshRows.Add(()=>{
                int limit=PsionSkins.DailyLimit(equipped), left=PsionSkins.UsesRemaining(owner,equipped);
                uses.text=limit>0?L($"Uses left: {left}/{limit}",$"剩余次数：{left}/{limit}")
                    : L("No daily use limit","无每日次数限制");
                remove.interactable=CanChange();
            });
        }
        y+=90;
        skin.Text(content,L("IN BACKPACK","背包里的灵皮"),14,y,390,27,14,PsionNativeSkin.Gold,true);
        y+=31;
        if(stock.Length==0) {
            skin.Text(content,L("No psionic skins in the shared backpack.","共享背包里没有灵皮。"),14,y,495,34,16,PsionNativeSkin.Muted);
            y+=38;
        }
        foreach(var item in stock) {
            var row=PsionNativeSkin.Box(content,"Available psionic skin",4,y,itemW,59);
            PsionNativeSkin.Paint(row,PsionNativeSkin.CardAlt);
            var icon=PsionNativeSkin.Plate(row,"Skin icon",10,10,38,38,Color.white);
            icon.sprite=item.Icon; icon.preserveAspect=true;
            if(icon.sprite==null)icon.color=PsionNativeSkin.Deep;
            skin.Text(row,item.Name,59,4,280,24,16,PsionNativeSkin.White,true);
            var count=skin.Text(row,"",59,30,280,21,13,PsionNativeSkin.Muted);
            skin.Button(row,L("Details","详情"),351,15,76,30,()=>Details(item),PsionNativeSkin.Card,13);
            var add=skin.Button(row,L("Implant","植入"),434,15,96,30,()=>{
                if(!CanChange() || equipped!=null || PsionSkins.InPack(owner,item)<=0)return;
                skinNotice=PsionSkins.Implant(owner,item)
                    ? L("Skin implanted.","已植入灵皮。")
                    : L("Could not implant the skin.","未能植入灵皮。");
                Refresh();
            },PsionNativeSkin.Confirm,13);
            refreshRows.Add(()=>{
                int copies=PsionSkins.InPack(owner,item);
                count.text=equipped!=null
                    ? L($"In backpack: {copies} · Remove equipped skin first",$"背包：{copies} 件 · 请先移除当前灵皮")
                    : L($"In backpack: {copies}",$"背包：{copies} 件");
                add.interactable=equipped==null && copies>0 && CanChange();
            });
            y+=64;
        }
        content.sizeDelta=new Vector2(Width-28,y+3);
        float maximum=Mathf.Max(0,content.sizeDelta.y-scroll.viewport.rect.height);
        content.anchoredPosition=new Vector2(0,Mathf.Clamp(content.anchoredPosition.y,0,maximum));
    }
}
