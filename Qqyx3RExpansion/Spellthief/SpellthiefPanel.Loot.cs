using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using QqyxCore.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Spellthief;

internal static partial class SpellthiefPanel {
    private sealed partial class Ledger {
        private TextMeshProUGUI detailRemaining,detailStatus;
        private sealed class LootRow {internal Loot Item;internal Button Button;internal RectTransform Root;internal Image Icon;internal TextMeshProUGUI Name,Status; }
        private Loot[] filteredRows=Array.Empty<Loot>();
        private readonly List<LootRow> rowPool=new();
        private string detailId;
        private static string BucketTitle(Bucket b)=>b switch {
            Bucket.Castable=>L("Castable","可施展"),Bucket.Temporary=>L("Temporary","暂时生效"),
            _=>L("Permanent","永久所得")};
        private string CountLabel(Bucket b)=>BucketTitle(b)+" "+Entries.Count(e=>e?.Bucket==b);
        private void DrawLootChrome(){
            float tabW=119;
            for(int i=0;i<Buckets.Length;i++){
                var b=Buckets[i];
                var button=Button(body,"",i*(tabW+5),0,tabW,34,()=>{
                    if(bucket==b)return;
                    bucket=b;selection=null;listPosition=1;DrawLootChromeRefreshTabs();DrawLootBody(false);
                },bucket==b);
                filterLabels[b]=Text(button.transform,CountLabel(b),0,0,tabW,34,14,bucket==b?Gold:Paper,true,TextAlignmentOptions.Center);
            }
            var searchRoot=PanelSkin.Frame(body,"Own loot search",383,0,Inner-383,34,Ink,Line,true);
            var icon=Text(searchRoot,"⌕",8,0,20,34,19,Gold,true);
            float sw=searchRoot.sizeDelta.x;
            var viewport=PanelSkin.Box(searchRoot,"Text area",30,3,sw-63,28);
            viewport.gameObject.AddComponent<RectMask2D>();
            var value=Text(viewport,"",1,0,sw-65,28,14,Paper);
            var placeholder=Text(viewport,L("Search loot","搜索战利品"),1,0,sw-65,28,13,Muted);
            var input=searchRoot.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic=searchRoot.GetComponent<Image>();
            input.textViewport=viewport;input.textComponent=value;input.placeholder=placeholder;
            input.lineType=TMP_InputField.LineType.SingleLine;
            input.characterLimit=96;
            input.customCaretColor=true;input.caretColor=Gold;
            input.selectionColor=new Color(.7f,.55f,.3f,.5f);
            input.navigation=new Navigation{mode=Navigation.Mode.None};
            input.text=search??"";
            searchField=input;
            input.onValueChanged.AddListener(s=>{
                if(!Valid)return;
                search=s??"";selection=null;listPosition=1;DrawLootBody(false);
            });
            Button(searchRoot,"×",sw-28,3,25,28,()=>{
                if(!searchField)return;
                searchField.text="";search="";selection=null;listPosition=1;DrawLootBody(false);
            },size:15);
            DrawLootBody(false);
        }
        private void DrawLootChromeRefreshTabs(){
            foreach(var pair in filterLabels){
                if(!pair.Value)continue;
                Set(pair.Value,CountLabel(pair.Key));
                pair.Value.color=pair.Key==bucket?Gold:Paper;
                var b=pair.Value.GetComponentInParent<Button>();
                PanelSkin.SetButtonStyle(b,pair.Key==bucket?Active:Card,pair.Key==bucket?Gold:Line);
            }
        }
        private sealed class ScrollArea {
            internal RectTransform Content;
            internal SpellthiefPanelWheel Rect;
            internal float Width,Height;
            internal void Size(float total,float position=1){
                Content.sizeDelta=new Vector2(Width,Mathf.Max(Height,total));
                Canvas.ForceUpdateCanvases();
                Rect.verticalNormalizedPosition=ValidPosition(position);
            }
        }
        private static float ValidPosition(float x)=>float.IsNaN(x)||float.IsInfinity(x)?1f:Mathf.Clamp01(x);
        private ScrollArea Scroll(Transform parent,string name,float x,float y,float w,float h) {
            var frame=PanelSkin.Frame(parent,name,x,y,w,h,Shadow,Line,true);
            float vw=w-16,vh=h-4;
            var viewport=PanelSkin.Box(frame,"Viewport",2,2,vw,vh);
            PanelSkin.Paint(viewport,Shadow,true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var sr=viewport.gameObject.AddComponent<SpellthiefPanelWheel>();
            sr.Current=()=>Valid;
            sr.viewport=viewport;sr.vertical=true;sr.horizontal=false;
            sr.inertia=false;sr.scrollSensitivity=38;
            sr.movementType=ScrollRect.MovementType.Clamped;
            var rows=PanelSkin.Box(viewport,"Rows",0,0,vw,vh);
            sr.content=rows;
            var rail=PanelSkin.Box(frame,"Scroll rail",w-11,7,7,h-14);
            PanelSkin.PaintRounded(rail,Background,true,true);
            var scrollbar=rail.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction=Scrollbar.Direction.BottomToTop;
            var slide=PanelSkin.Node(rail,"Sliding Area");PanelSkin.Fill(slide);
            var thumb=PanelSkin.Node(slide,"Thumb");PanelSkin.Fill(thumb);
            var thumbImage=PanelSkin.PaintRounded(thumb,Copper,true,true);
            scrollbar.targetGraphic=thumbImage;scrollbar.handleRect=thumb;
            scrollbar.navigation=new Navigation{mode=Navigation.Mode.None};
            sr.verticalScrollbar=scrollbar;sr.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.Permanent;
            sr.SetRail(rail);
            return new ScrollArea{Content=rows,Rect=sr,Width=vw,Height=vh};
        }
        private Loot[] Filtered() {
            string query=(search??"").Trim();
            return Entries.Where(e=>e!=null&&e.Bucket==bucket&&!string.IsNullOrEmpty(e.Id)&&
                (query.Length==0||(e.Name??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))
                .OrderByDescending(e=>e.Ready)
                .ThenBy(e=>e.Name??"",StringComparer.CurrentCulture)
                .ThenBy(e=>e.Id,StringComparer.Ordinal)
                .ToArray();
        }
        private string RowStatus(Loot e){
            if(e==null)return "";
            string state=e.Status;
            if(string.IsNullOrWhiteSpace(state)){
                state=e.Bucket switch{
                    Bucket.Permanent=>string.IsNullOrEmpty(e.DisabledReason)?L("Permanent · active","永久 · 已生效"):L("Unavailable","暂不可用"),
                    Bucket.Temporary=>L("Active transfer","暂时生效"),
                    _=>e.Ready?L("Ready","可施展"):L("Unavailable","暂不可用")};
            }
            var bits=new List<string>{state};
            if(e.Rank is {} rank&&e.Bucket==Bucket.Castable)bits.Add(rank==0?L("Cantrip (½)","戏法 (½环)"):L(rank+"th",rank+"环"));
            if(e.Uses is {} uses&&e.Bucket==Bucket.Castable)bits.Add(L(uses+" use(s)","剩"+uses+"次"));
            if(!string.IsNullOrWhiteSpace(e.Remaining))bits.Add(e.Remaining);
            return string.Join(" · ",bits);
        }
        private void DrawLootBody(bool preserve){
            if(!body||closed)return;
            if(preserve&&listScroll?.Rect)listPosition=ValidPosition(listScroll.Rect.verticalNormalizedPosition);
            if(!preserve)listPosition=1;
            float priorDetail=preserve&&detailScroll?.Rect?ValidPosition(detailScroll.Rect.verticalNormalizedPosition):1f;
            string selectedBefore=selection;
            visibleStatus.Clear();rowPool.Clear();filteredRows=Array.Empty<Loot>();
            Drop(lootList);Drop(lootDetail);
            listScroll=detailScroll=null;detailRemaining=detailStatus=null;detailId=null;
            DrawLootChromeRefreshTabs();
            float leftW=312,rightW=Inner-leftW-10, available=body.sizeDelta.y-42;
            lootList=Block(body,"Owned loot catalog",0,42,leftW,available);
            lootDetail=Block(body,"Loot detail",leftW+10,42,rightW,available);
            var filtered=Filtered();
            if(!filtered.Any(e=>e.Id==selection))selection=filtered.FirstOrDefault()?.Id;
            Text(lootList,L($"{filtered.Length} entries","共 "+filtered.Length+" 项"),10,0,leftW-20,26,13,Gold,true);
            if(filtered.Length==0){
                string hint=string.IsNullOrWhiteSpace(search)?bucket switch{
                    Bucket.Castable=>L("A stolen usable spell or ability will appear here.","成功取得可施展的一次性法术或能力后，会收录在这里。"),
                    Bucket.Temporary=>L("Timed effects and transfers will appear here.","已转移的限时效果及抗力等，会记录在这里。"),
                    _=>L("Permanently stolen effects appear here.","永久盗得的能力和效果将显示在这里。")
                }:L("No matching loot. Try a different name.","没有找到对应的战利品。");
                Text(lootList,L("No items here","暂无战利品"),18,45,leftW-36,30,17,Paper,true);
                Text(lootList,hint,18,78,leftW-36,116,14,Muted,wrap:true);
                Text(lootDetail,L("Nothing selected","未选择战利品"),16,25,rightW-32,36,18,Gold,true);
                Text(lootDetail,L("Select stolen loot to view its details.",
                    "选择战利品即可查看其效果。"),16,72,rightW-32,123,14,Muted,wrap:true);
                return;
            }
            listScroll=Scroll(lootList,"Owned item list",8,27,leftW-16,available-35);
            filteredRows=filtered;
            // The content height still represents the entire personal ledger, but the visible
            // rows are recycled. A large permanent collection creates at most one viewport
            // plus three overscan rows, not thousands of Unity objects.
            var rows=listScroll.Content;float rw=listScroll.Width-6;
            int poolSize=Math.Min(filtered.Length,Mathf.CeilToInt(listScroll.Height/49f)+3);
            for(int j=0;j<poolSize;j++){
                var row=new LootRow();
                row.Button=Button(rows,"",3,0,rw,47,()=>{
                    var item=row.Item;
                    if(item==null||item.Id==selection)return;
                    selection=item.Id;
                    DrawLootBody(true);
                });
                row.Root=(RectTransform)row.Button.transform;
                row.Icon=PanelSkin.IconSlot(row.Root,null,6,5,35,Line);
                row.Name=Text(row.Root,"",49,2,rw-57,24,14,Paper,true);
                row.Status=Text(row.Root,"",49,24,rw-57,23,13,Muted);
                // Reserve the entire second line. At the actual CJK face's line height 17
                // pixels previously produced an empty mesh for every Chinese status.
                row.Status.enableAutoSizing=true;
                row.Status.fontSizeMin=12;
                row.Status.fontSizeMax=13;
                rowPool.Add(row);
            }
            listScroll.Rect.onValueChanged.AddListener(_=>RepaintLootRows());
            listScroll.Size(filtered.Length*49+3,listPosition);
            RepaintLootRows();
            var picked=filtered.FirstOrDefault(e=>e.Id==selection);
            DrawDetail(picked,rightW,available,selectedBefore==selection?priorDetail:1f);
        }
        private void RepaintLootRows(){
            if(closed||listScroll?.Rect==null)return;
            listPosition=ValidPosition(listScroll.Rect.verticalNormalizedPosition);
            int first=Math.Max(0,Mathf.FloorToInt((1-listPosition)*
                Mathf.Max(0,listScroll.Content.sizeDelta.y-listScroll.Height)/49f)-1);
            visibleStatus.Clear();
            for(int j=0;j<rowPool.Count;j++){
                var row=rowPool[j];int i=first+j;
                if(i>=filteredRows.Length){row.Root.gameObject.SetActive(false);row.Item=null;continue;}
                var item=filteredRows[i];row.Item=item;
                bool on=item.Id==selection;
                ActivateRow(row);
                PanelSkin.At(row.Root,3,2+i*49,listScroll.Width-6,47);
                PanelSkin.SetButtonStyle(row.Button,on?Active:Card,on?Gold:Line);
                row.Icon.sprite=item.Icon;
                row.Icon.color=item.Icon?Color.white:Shadow;
                row.Icon.preserveAspect=true;
                Set(row.Name,item.Name??L("Unknown ability","未知能力"));
                row.Name.color=on?Gold:Paper;
                Set(row.Status,RowStatus(item));
                row.Status.color=!string.IsNullOrEmpty(item.DisabledReason)?Red:Muted;
                if(!visibleStatus.ContainsKey(item.Id))visibleStatus[item.Id]=row.Status;
            }
        }
        private static void ActivateRow(LootRow row){if(!row.Root.gameObject.activeSelf)row.Root.gameObject.SetActive(true);}
        private void UpdateVisibleRows(){
            if(visibleStatus.Count==0)return;
            foreach(var item in Entries){
                if(item==null||string.IsNullOrEmpty(item.Id))continue;
                if(visibleStatus.TryGetValue(item.Id,out var row))Set(row,RowStatus(item));
            }
        }
        private void DrawDetail(Loot item,float w,float h,float pos){
            if(item==null)return;
            var pane=lootDetail;
            detailId=item.Id;
            PanelSkin.IconSlot(pane,item.Icon,12,12,50,Gold);
            // Long names wrap and remain readable in the right detail. The scroll body also repeats full name.
            Text(pane,item.Name??L("Unknown ability","未知能力"),74,7,w-89,41,18,Paper,true,wrap:true);
            Text(pane,BucketTitle(item.Bucket),74,53,w-89,18,12,Gold,true);
            Rule(pane,12,76,w-24);
            detailScroll=Scroll(pane,"Item facts",8,81,w-16,h-89);
            var content=detailScroll.Content;float cw=detailScroll.Width-16,y=6;
            float Add(string label,string value,Color color,float min=22) {
                if(string.IsNullOrWhiteSpace(value))return y;
                Text(content,label,8,y,cw,19,12,Muted,true);
                y+=19;
                var t=Text(content,value,8,y,cw,24,15,color,wrap:true);
                float measured=Mathf.Max(min,t.GetPreferredValues(value,cw,1000).y+4);
                t.rectTransform.sizeDelta=new Vector2(cw,measured);
                y+=measured+5;return y;
            }
            Add(L("Ability","能力"),item.Name,Paper);
            Add(L("Source","来源"),item.Source??L("Source unavailable","来源未记录"),Paper);
            Add(L("Type","类别"),item.SourceKind??L("Unknown","未知"),Gold);
            var rank=item.Rank is {} r?(r==0?L("Cantrip (½ rank)","戏法（½环）"):L(r+"th rank",r+" 环")):null;
            if(rank!=null)Add(L("Stored spell level","占用环阶"),rank,Paper);
            string cl=item.CL?.ToString()??(item.Innate?L("Innate","天生能力"):L("Unknown","未知"));
            string dc=item.DC?.ToString()??L("Unknown","未知");
            Add(L("Caster level / save DC","施法者等级／豁免DC"),cl+"  /  "+dc,Paper);
            string expiry=item.Remaining??(item.Bucket==Bucket.Permanent?L("Permanent","永久"):L("See current state","见当前状态"));
            Text(content,L("Remaining","剩余时间"),8,y,cw,19,12,Muted,true);y+=19;
            detailRemaining=Text(content,expiry,8,y,cw,26,15,item.Bucket==Bucket.Permanent?Jade:Paper,true);y+=32;
            if(item.Uses.HasValue)Add(L("Uses remaining","剩余次数"),item.Uses.Value.ToString(),Gold);
            Text(content,L("Current status","当前状态"),8,y,cw,19,12,Muted,true);y+=19;
            detailStatus=Text(content,item.Status??(item.Ready?L("Ready","可施展"):BucketTitle(item.Bucket)),8,y,cw,38,14,string.IsNullOrEmpty(item.DisabledReason)?Jade:Red,wrap:true);y+=43;
            if(!string.IsNullOrWhiteSpace(item.DisabledReason))Add(L("Unavailable because","不可用原因"),item.DisabledReason,Red);
            Add(L("Effect / outcome","效果"),item.Outcome,Paper,30);
            if(item.Bucket==Bucket.Castable) {
                Add(L("Action","施展方式"),item.Action??L("See ability description","见能力说明"),Paper);
                Add(L("Swift action","迅捷动作"),item.SwiftHint??(item.CanSwift?L("You may cast this ability as a swift action this round.","本轮可用迅捷动作施展。"):null),item.CanSwift?Jade:Muted);
                Add(L("Ability bar","能力栏"),item.NativeHint??L("Cast from the ability bar, or drag the ability onto the quick bar.",
                    "可在能力栏施展，也可拖至快捷栏。"),Gold,38);
                // A real native route is an explicit backend capability; never paint a pretend cast button.
                if(data.Level>=4&&item.CanConvertKnownSpell)Add(L("Borrow spell power","借用法术"),
                    L("Open the conversion menu to cast a known Spellthief spell of the same or a lower level instead.",
                        "展开盗得法术的转换选项，可改为施展同环或较低环的本职业已知法术。"),Paper,30);
                if(item.CanInvokeFromPanel&&item.Ready&&(item.CanStandard||item.CanSwift)) {
                    bool both=item.CanStandard&&item.CanSwift;
                    float width=both?(cw-6)/2:cw;
                    if(item.CanStandard)Button(content,L("Cast","施展"),8,y,width,34,
                        ()=>TryNative(item.Id,false),size:14);
                    if(item.CanSwift)Button(content,L("Swift cast","迅捷施展"),both?14+width:8,y,width,34,
                        ()=>TryNative(item.Id,true),size:13);
                    y+=41;
                }
            } else {
                Add(L("Passive / transferred effect","转移效果"),item.Bucket==Bucket.Permanent?
                    L("This stolen effect is permanent.","此效果永久生效。"):
                    L("This stolen effect is already active.","此限时效果已经生效。"),Muted,30);
            }
            detailScroll.Size(y+8,pos);
        }
        private void UpdateDetailClock(){
            if(detailId==null||!detailRemaining)return;
            var item=Entries.FirstOrDefault(e=>e?.Id==detailId);
            if(item!=null){Set(detailStatus,item.Status??(item.Ready?L("Ready","可施展"):BucketTitle(item.Bucket)));Set(detailRemaining,item.Remaining??(item.Bucket==Bucket.Permanent?
                L("Permanent","永久"):L("See current state","见当前状态"))); }
        }
        private void TryNative(string id,bool swift) {
            if(!Valid)return;
            var revision=data.LootRevision;
            Load();
            var item=Entries.FirstOrDefault(x=>x?.Id==id);
            if(item==null||!item.CanInvokeFromPanel||!item.Ready||item.Bucket!=Bucket.Castable||(swift?!item.CanSwift:!item.CanStandard)) {
                notice=item?.DisabledReason??L("This ability is unavailable. No use was spent.","此能力当前无法施展，未消耗次数。");
                DrawLootBody(true);UpdateSummary();MarkSnapshot();return;
            }
            if(!api.TryUse(unit,id,revision,swift,out var reason))
                notice=reason??L("Unable to cast. No use was spent.","暂时无法施展，未消耗次数。");
            else notice=reason??L("Choose a target to cast.","请选择施展目标。");
            if(Valid){Load();DrawLootBody(true);UpdateSummary();MarkSnapshot();}
        }
    }
}

/// <summary>Only the two ledger viewports receive scroll. Native overlays and modal
/// windows retain focus. Rewired wheels that arrive outside ScrollRect get a
/// one-per-frame fallback, never both the native and fallback event.</summary>
internal sealed class SpellthiefPanelWheel : ScrollRect {
    internal Func<bool> Current;
    private RectTransform rail;
    private int handledFrame=-1;
    private readonly List<RaycastResult> hits=new();
    internal void SetRail(RectTransform r){
        rail=r;
        var relay=r.gameObject.AddComponent<SpellthiefPanelWheelRail>();
        relay.Target=this;
    }
    private bool Available()=>Current?.Invoke()==true&&Application.isFocused&&Game.Instance?.IsControllerMouse==true&&
        UnityModManagerNet.UnityModManager.UI.Instance?.Opened!=true;
    public override void OnScroll(PointerEventData eventData){
        if(eventData==null||eventData.scrollDelta.y==0||!IsActive()||!Available())return;
        if(handledFrame!=Time.frameCount){handledFrame=Time.frameCount;base.OnScroll(eventData);}
        eventData.Use();
    }
    protected override void LateUpdate(){
        float wheel=Input.mouseScrollDelta.y;
        if(handledFrame!=Time.frameCount&&!float.IsNaN(wheel)&&!float.IsInfinity(wheel)&&Mathf.Abs(wheel)>.001f&&
            IsActive()&&content&&viewport&&Available()&&EventSystem.current is {} es) {
            Vector2 point=Input.mousePosition;
            if(RectTransformUtility.RectangleContainsScreenPoint(viewport,point)||
                (rail&&RectTransformUtility.RectangleContainsScreenPoint(rail,point))) {
                hits.Clear();
                var pointer=new PointerEventData(es){position=point,scrollDelta=new Vector2(0,wheel)};
                es.RaycastAll(pointer,hits);
                var first=hits.FirstOrDefault(x=>x.gameObject!=null).gameObject?.transform;
                if(first&&(first==viewport||first.IsChildOf(viewport)||rail&&(first==rail||first.IsChildOf(rail))))OnScroll(pointer);
            }
        }
        base.LateUpdate();
    }
}
internal sealed class SpellthiefPanelWheelRail : MonoBehaviour,IScrollHandler {
    internal SpellthiefPanelWheel Target;
    public void OnScroll(PointerEventData eventData)=>Target?.OnScroll(eventData);
}
