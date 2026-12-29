using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.EntitySystem.Entities;
using QqyxCore.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Spellthief;

internal static partial class SpellthiefPanel {
    // A restrained thief's ledger: charcoal paper, copper binding and pale ink.
    // All widgets live in one PageContext. The Core still owns movement, scale,
    // opacity, keyboard/mouse selection, modal interruptions and the outer window.
    private sealed partial class Ledger {
        private static readonly Color Background=new Color32(19,24,28,255), Ink=new Color32(27,34,38,255),
            Card=new Color32(35,43,47,255), Line=new Color32(68,80,82,255), Muted=new Color32(168,183,181,255),
            Paper=new Color32(242,233,210,255), Gold=new Color32(226,193,130,255), Copper=new Color32(137,107,65,255),
            Active=new Color32(66,62,46,255), Jade=new Color32(150,204,175,255), Red=new Color32(237,158,146,255),
            Shadow=new Color32(20,28,31,255);
        private static readonly Method[] ActualMethods={Method.Spell,Method.Effect,Method.Resistance,Method.SpellLike,
            Method.Basic,Method.Supernatural,Method.SpellResistance};
        private static readonly Bucket[] Buckets={Bucket.Castable,Bucket.Temporary,Bucket.Permanent};
        private static readonly Preference[] Preferences={Preference.HighCasterLevel,Preference.Permanent,Preference.Innate};
        private enum Pick { None,FirstMethod,SecondMethod,Allowed,FirstElement,SecondElement,FirstBasic,SecondBasic }
        private readonly PageContext page;
        private readonly IBackend api;
        private readonly UnitEntityData unit;
        private readonly PanelSkin skin;
        private Snapshot data;
        private RectTransform root,body,settingsRight,lootList,lootDetail;
        private TextMeshProUGUI estimate,capacity,footer; private Button footerDetails;
        private RectTransform capacityFill;
        private readonly Dictionary<Bucket,TextMeshProUGUI> filterLabels=new();
        private readonly Dictionary<string,TextMeshProUGUI> visibleStatus=new(StringComparer.Ordinal);
        private ScrollArea listScroll,detailScroll;
        private TMP_InputField searchField;
        private bool lootTab,closed,rendering,firstRead;
        private Pick picker;
        private Bucket bucket=Bucket.Castable;
        private string selection,search="",notice;
        private long configRevision,lootRevision,contextRevision;
        private string configSignature,lootSignature;
        private float listPosition=1f;
        private float W=>PageContext.Width;
        private float H=>PageContext.Height;
        private float Inner=>W-28;
        private Configuration Config=>data?.Config??new Configuration(false,new Hand(Method.Spell),new Hand(Method.Disabled),
            Preference.HighCasterLevel,Array.Empty<Method>(),true,1);
        private IReadOnlyList<Loot> Entries=>data?.Loot??Array.Empty<Loot>();
        private bool Valid=>!closed&&page.IsCurrent&&ReferenceEquals(page.Unit,unit);
        internal Ledger(PageContext context,IBackend backend) {page=context;api=backend;unit=context.Unit;skin=page.Skin;}
        internal void Open() {
            page.Refresh+=Refresh;
            page.Closed+=Close;
            Load();
            DrawAll(false);
        }
        private void Close() {
            closed=true;
            if(searchField&&searchField.isFocused)searchField.DeactivateInputField();
            visibleStatus.Clear();filterLabels.Clear();
            page.Refresh-=Refresh;page.Closed-=Close;
            // The host destroys page.Root. Never destroy, hide or move the Core itself.
        }
        private void Load() {
            data=api.Read(unit);
            if(data==null)throw new InvalidOperationException("Spellthief backend returned no actor snapshot.");
        }
        private static string ConfigKey(Configuration c, Snapshot s) =>
            string.Join("|", c.Enabled,c.First,c.Second,c.Preference,c.Budget,c.Fallback,c.AutoAbsorb,
                string.Join(",",(c.AllowedMethods??Array.Empty<Method>()).OrderBy(x=>x)),
                string.Join(",",(s.EnabledMethods??Array.Empty<Method>()).OrderBy(x=>x)),s.Level,s.BudgetCap);
        private static string LootKey(IEnumerable<Loot> items) =>
            string.Join("|",items.Where(i=>i!=null).Select(i=>$"{i.Id}:{i.Bucket}:{i.Name}:{i.Source}:{i.SourceKind}:{i.CL}:{i.DC}:{i.Rank}:{i.Uses}:{i.Ready}:{i.CanSwift}:{i.CanInvokeFromPanel}:{i.CanStandard}:{i.CanConvertKnownSpell}:{i.DisabledReason}:{i.Action}:{i.Outcome}:{i.NativeHint}:{i.SwiftHint}:{i.Innate}"));
        private void MarkSnapshot() {
            configRevision=data.ConfigRevision;lootRevision=data.LootRevision;contextRevision=data.ContextRevision;
            configSignature=ConfigKey(Config,data);lootSignature=lootTab?LootKey(Entries):null;firstRead=true;
        }
        private void Refresh() {
            if(!Valid||rendering)return;
            try {
                Load();
                var cKey=ConfigKey(Config,data);
                bool configChanged=!firstRead||data.ConfigRevision!=configRevision||cKey!=configSignature;
                bool contextChanged=!firstRead||contextRevision!=data.ContextRevision;
                string lKey=lootTab?LootKey(Entries):null;
                bool lootChanged=lootTab&&(!firstRead||lootRevision!=data.LootRevision||lKey!=lootSignature);
                if(!lootTab&&configChanged) {
                    // A gained/lost level invalidates unavailable selectors. Keep no stale click targets.
                    if(picker==Pick.SecondMethod||picker==Pick.SecondElement||picker==Pick.SecondBasic)
                        if(data.Level<8)picker=Pick.None;
                    DrawAll(true);
                } else if(!lootTab&&contextChanged) {
                    // Only the inexpensive controls need update as turn-use/budget estimates change.
                    DrawSettings();
                } else if(lootTab&&lootChanged) {
                    DrawLootBody(true);
                } else if(lootTab) {
                    // Time ticks update text, not the whole UI. Search input stays focused.
                    UpdateVisibleRows();
                    UpdateDetailClock();
                }
                MarkSnapshot();
                UpdateSummary();
            } catch(Exception ex) { Warn(ex); }
        }
        private void Warn(Exception ex) {
            if(notice==null)Main.Log?.Warning("[Spellthief UI] "+ex.Message);
            notice=L("Could not update this view. Reopen it to retry.","无法刷新该页面。请关闭后重新打开再试。");
            UpdateSummary();
        }
        private Action Guard(Action action)=>()=>{
            if(!Valid||rendering)return;
            try { action(); }catch(Exception ex){Warn(ex);}
        };
        private static void Drop(RectTransform value) {
            if(!value)return;
            value.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(value.gameObject);
        }
        private TextMeshProUGUI Text(Transform parent,string str,float x,float y,float w,float h,float size,Color color,
            bool bold=false,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,bool wrap=false) {
            var label=skin.Text(parent,str??"",x,y,w,h,size,color,bold,align);
            label.enableAutoSizing=false;
            label.enableWordWrapping=wrap;
            label.overflowMode=wrap?TextOverflowModes.Truncate:TextOverflowModes.Ellipsis;
            return label;
        }
        private static void Set(TextMeshProUGUI text,string value) {
            if(text&&text.text!=(value??""))text.text=value??"";
        }
        private Button Button(Transform parent,string str,float x,float y,float w,float h,Action action,
            bool active=false,bool enabled=true,float size=14) {
            var b=skin.Button(parent,str,x,y,w,h,Guard(action),active?Active:Card,size,active?Gold:Line,
                enabled?(active?Gold:Paper):Muted);
            b.interactable=enabled;
            var label=b.GetComponentInChildren<TMP_Text>(true);
            if(label!=null) {
                label.enableAutoSizing=false;
                label.fontSize=size;
                label.overflowMode=TextOverflowModes.Ellipsis;
            }
            return b;
        }
        private RectTransform Block(Transform parent,string name,float x,float y,float w,float h)=>
            PanelSkin.Frame(parent,name,x,y,w,h,Ink,Line,true);
        private void Rule(Transform parent,float x,float y,float w)=>PanelSkin.Plate(parent,"Divider",x,y,w,1,Line);
        private void DrawAll(bool preserve) {
            if(rendering)return;
            rendering=true;
            try {
                if(preserve&&listScroll?.Rect)listPosition=ValidPosition(listScroll.Rect.verticalNormalizedPosition);
                if(!preserve)listPosition=1;
                if(searchField&&searchField.isFocused)searchField.DeactivateInputField();
                searchField=null;listScroll=detailScroll=null;
                visibleStatus.Clear();filterLabels.Clear();
                Drop(root);
                root=PanelSkin.Box(page.Root,"Spellthief Ledger",0,0,W,H);
                PanelSkin.Paint(root,Background,true);
                PanelSkin.Plate(root,"Binding",0,0,3,H,Copper);
                Header();
                Summary();
                body=PanelSkin.Box(root,"Ledger body",14,110,Inner,H-172);
                if(lootTab)DrawLootChrome();else DrawSettings();
                var foot=Block(root,"Recent transaction",14,H-54,Inner,46);
                footer=Text(foot,"",12,1,Inner-135,44,13,Muted,wrap:true);
                footerDetails=Button(foot,L("View entry","查看详情"),Inner-116,8,104,30,()=>{
                    if(!Valid)return;
                    var result=Entries.FirstOrDefault(x=>x?.Id==data.LastLootId);
                    if(result==null)return;
                    bucket=result.Bucket;selection=result.Id;search="";lootTab=true;picker=Pick.None;DrawAll(false);
                },enabled:Entries.Any(i=>i?.Id==data.LastLootId));
                UpdateSummary();MarkSnapshot();
            } finally { rendering=false; }
        }
        private void Header() {
            var h=PanelSkin.Box(root,"Header",3,0,W-3,53);
            PanelSkin.Paint(h,Ink);
            PanelSkin.TopSheen(h,0,0,W-3,24);
            PanelSkin.Plate(h,"Spine",13,11,3,29,Gold);
            // The game's actual CJK TMP font has a tall face metric; Ellipsis in a short
            // rectangle can swallow an otherwise short line completely. Keep both label
            // bands independent, and intentionally render these bounded headings in full.
            var title=Text(h,L("Spellthief Ledger","盗法手记"),23,0,438,30,20,Paper,true);
            title.overflowMode=TextOverflowModes.Overflow;
            var subtitle=Text(h,L("Lv. "+data.Level+"  ·  Unchained","UC 盗法者 · "+data.Level+" 级"),25,30,436,23,13,Muted);
            subtitle.overflowMode=TextOverflowModes.Overflow;
            float x=W-227;
            Button(h,L("Methods","手法"),x,10,99,32,()=>{
                if(!lootTab)return;
                lootTab=false;picker=Pick.None;DrawAll(false);
            },!lootTab);
            Button(h,L("Loot","战利品"),x+107,10,99,32,()=>{
                if(lootTab)return;
                lootTab=true;picker=Pick.None;DrawAll(false);
            },lootTab);
            Rule(h,12,52,W-28);
        }
        private void Summary() {
            var s=Block(root,"Rules summary",14,61,Inner,42);
            estimate=Text(s,"",11,0,Inner-254,42,14,Paper,true);
            PanelSkin.Plate(s,"Summary split",Inner-244,8,1,26,Line);
            capacity=Text(s,"",Inner-230,0,214,24,14,Gold,true);
            var rail=PanelSkin.Box(s,"Ring capacity rail",Inner-230,28,208,6);
            PanelSkin.Paint(rail,Shadow);
            capacityFill=PanelSkin.Box(rail,"Capacity",0,0,0,6);
            PanelSkin.Paint(capacityFill,Gold);
        }
        private static string HalfRings(int n) {
            n=Math.Max(0,n);
            return n%2==0?(n/2).ToString():(n/2>0?(n/2)+"½":"½");
        }
        private void UpdateSummary() {
            if(data==null)return;
            Set(estimate,L($"Sneak attack: {Math.Max(0,data.SneakDice)}d6  ·  Limit {Math.Max(0,Config.Budget)}d6",
                $"当前偷袭 {Math.Max(0,data.SneakDice)}d6　·　每击上限 {Math.Max(0,Config.Budget)}d6"));
            Set(capacity,L($"Stored: {HalfRings(data.UsedHalfUnits)} / {HalfRings(data.CapacityHalfUnits)} ranks",
                $"储法 {HalfRings(data.UsedHalfUnits)} / {HalfRings(data.CapacityHalfUnits)} 环"));
            if(capacityFill)capacityFill.sizeDelta=new Vector2(208*Mathf.Clamp01(data.CapacityHalfUnits<=0?0:
                (float)data.UsedHalfUnits/data.CapacityHalfUnits),6);
            string message=notice??data.LastResult??L("No recent theft. A failed attempt never spends sneak dice.","暂无盗取记录；盗取失败时保留偷袭伤害。");
            Set(footer,(notice==null?L("Last: ","上次："):"")+message);
            if(footerDetails)footerDetails.interactable=!string.IsNullOrEmpty(data.LastLootId)&&Entries.Any(i=>i?.Id==data.LastLootId);
        }
        private int Gate(Method m)=>m switch {
            Method.Spell=>1,Method.Effect=>2,Method.Resistance=>3,Method.SpellLike=>5,
            Method.Basic=>11,Method.Supernatural=>12,Method.SpellResistance=>15,_=>0
        };
        private static int Cost(Method m)=>m switch{
            Method.Spell or Method.Effect or Method.Resistance or Method.SpellLike=>1,
            Method.Supernatural or Method.Basic=>2,Method.SpellResistance=>3,_=>0};
        private bool Available(Method m)=>m is Method.Auto or Method.Disabled ||
            data.Level>=Gate(m)&&(data.EnabledMethods??Array.Empty<Method>()).Contains(m);
        private Hand HandFor(bool second)=>second?Config.Second??new Hand(Method.Disabled):Config.First??new Hand(Method.Spell);
        private static string Name(Method m)=>m switch{
            Method.Disabled=>L("Off","关闭"),Method.Auto=>L("Automatic","自动择项"),Method.Spell=>L("Spell","盗取法术"),
            Method.Effect=>L("Active effect","盗取法术效果"),Method.Resistance=>L("Energy resistance","盗取元素抗力"),
            Method.SpellLike=>L("Spell-like","盗取类法术"),Method.Supernatural=>L("Supernatural","盗取超自然能力"),
            Method.Basic=>L("Fundamental trait","盗取基础能力"),Method.SpellResistance=>L("Spell resistance","盗取法术抗力"),_=>m.ToString()};
        private static string Name(Element e)=>e switch{
            Element.Auto=>L("Auto","自动"),Element.Acid=>L("Acid","强酸"),Element.Cold=>L("Cold","寒冷"),
            Element.Electricity=>L("Electric","电击"),Element.Fire=>L("Fire","火焰"),Element.Sonic=>L("Sonic","音波"),_=>e.ToString()};
        private static string Name(Basic b)=>b switch{
            Basic.Auto=>L("Auto","自动"),Basic.BAB=>L("BAB","基本攻击加值"),Basic.Strength=>L("STR","力量"),
            Basic.Dexterity=>L("DEX","敏捷"),Basic.Constitution=>L("CON","体质"),Basic.Intelligence=>L("INT","智力"),
            Basic.Wisdom=>L("WIS","感知"),Basic.Charisma=>L("CHA","魅力"),
            Basic.AllSaves=>L("All saves","三项豁免"),_=>b.ToString()};
        private static string Name(Preference p)=>p switch{
            Preference.HighCasterLevel=>L("Highest caster level","高施法者等级"),
            Preference.Permanent=>L("Permanent effects","永久效果"),
            Preference.Innate=>L("Innate abilities","天生类法术／超自然"),_=>p.ToString()};
        private static string Hint(Preference p)=>p switch{
            Preference.HighCasterLevel=>L("Prefer higher caster level, then longer duration.","优先高施法者等级；同等级优先持续更久。"),
            Preference.Permanent=>L("Prefer permanent effects.","优先盗取永久生效的效果。"),
            _=>L("Prefer innate spell-like and supernatural abilities.","优先盗取天生的类法术和超自然能力。")};
        private bool AutoAllows(Method m)=>(Config.AllowedMethods??Array.Empty<Method>()).Contains(m);
        private bool Shows(Hand h,Method m)=>h.Method==m||h.Method==Method.Auto&&AutoAllows(m)&&Available(m);
        private void Mutate(Func<Configuration,Configuration> change,bool back=false) {
            if(!Valid)return;
            var expected=data.ConfigRevision;
            var next=change(Config);
            if(api.TryUpdate(unit,expected,next,out var reason)){
                notice=null;
                if(back)picker=Pick.None;
            } else notice=reason??L("The setting changed. Please retry.","设置已发生变化，请重试。");
            Load();
            DrawSettings();UpdateSummary();MarkSnapshot();
        }

        private void DrawSettings() {
            if(!body)return;
            // Recreate only the rules body; header/summary and current page stay in place.
            foreach(Transform child in body.Cast<Transform>().ToArray())Drop(child as RectTransform);
            float lw=296,rw=Inner-lw-10;
            var left=Block(body,"Hands",0,0,lw,body.sizeDelta.y);
            settingsRight=Block(body,"Preference or selector",lw+10,0,rw,body.sizeDelta.y);
            Text(left,L("Sneak theft","偷袭盗取"),13,3,170,32,17,Gold,true);
            Button(left,Config.Enabled?L("Enabled","开启"):L("Disabled","关闭"),lw-93,6,80,28,
                ()=>Mutate(c=>c with {Enabled=!c.Enabled}),Config.Enabled);
            Rule(left,12,39,lw-24);
            DrawHand(left,false,43,lw);
            Rule(left,12,139,lw-24);
            if(data.Level>=8)DrawHand(left,true,143,lw);
            else{
                Text(left,L("Second hand","第二手"),13,143,lw-26,24,15,Paper,true);
                Text(left,L("Multiple theft unlocks at level 8.","8级解锁多重盗取。"),13,171,lw-26,39,13,Muted,wrap:true);
            }
            Rule(left,12,239,lw-24);
            Text(left,L("Max dice sacrificed per hit","每击最多牺牲"),13,244,169,28,15,Paper,true);
            int budget=Math.Max(0,Config.Budget),cap=Math.Max(0,data.BudgetCap);
            Button(left,"−",14,278,45,34,()=>Mutate(c=>c with {Budget=Math.Max(0,c.Budget-1)}),enabled:budget>0,size:19);
            var amount=Block(left,"Dice budget",65,278,165,34);
            Text(amount,budget+"d6",0,0,165,34,19,Gold,true,TextAlignmentOptions.Center);
            Button(left,"+",236,278,45,34,()=>Mutate(c=>c with {Budget=Math.Min(cap,c.Budget+1)}),enabled:budget<cap,size:19);
            string usage=data.Level<8?L("Single theft only","当前只能发动第一手"):
                data.DoubleUsed?L("Double theft already used this round","本轮多重盗取已用"):
                L("Double theft available once this round","本轮多重盗取可用一次");
            Text(left,usage,13,316,lw-26,28,13,data.Level>=8&&!data.DoubleUsed?Jade:Muted);
            DrawRight(rw);
        }
        private void DrawHand(Transform left,bool second,float y,float w) {
            var hand=HandFor(second);
            Text(left,second?L("Second hand","第二手"):L("First hand","第一手"),13,y,134,22,15,Paper,true);
            string cost=hand.Method==Method.Auto?L("Varies by method","依手法牺牲骰数"):
                hand.Method==Method.Disabled?"":Cost(hand.Method)+"d6";
            Text(left,cost,w-147,y,134,22,13,Gold,false,TextAlignmentOptions.MidlineRight);
            Button(left,Name(hand.Method)+"   ▾",13,y+26,w-26,33,()=>{
                picker=second?Pick.SecondMethod:Pick.FirstMethod;DrawSettings();
            },picker==(second?Pick.SecondMethod:Pick.FirstMethod),size:15);
            bool e=Shows(hand,Method.Resistance),b=Shows(hand,Method.Basic);
            if(e||b) {
                float one=e&&b?(w-32)/2:w-26;
                if(e)Button(left,L("Element: ","元素：")+Name(hand.Element),13,y+63,one,26,()=>{
                    picker=second?Pick.SecondElement:Pick.FirstElement;DrawSettings();
                },size:13);
                if(b)Button(left,L("Trait: ","能力：")+Name(hand.Basic),e?19+one:13,y+63,one,26,()=>{
                    picker=second?Pick.SecondBasic:Pick.FirstBasic;DrawSettings();
                },size:13);
            } else if(hand.Method==Method.Auto) {
                int count=(Config.AllowedMethods??Array.Empty<Method>()).Count(m=>ActualMethods.Contains(m)&&Available(m));
                Text(left,L($"{count} allowed methods", $"允许 {count} 种可选手法"),13,y+63,w-26,26,13,Muted);
            } else if(hand.Method==Method.Disabled)Text(left,L("No additional theft.","不发动第二次盗取。"),13,y+63,w-26,26,12,Muted);
            else if(!Available(hand.Method))Text(left,data.Level<Gate(hand.Method)?L($"Unlocks at level {Gate(hand.Method)}",$"{Gate(hand.Method)} 级才解锁"):L("This method is unavailable.","此手法当前不可用。"),13,y+63,w-26,26,12,Red);
            else Text(left,second?L("Steals a different ability.","须盗取另一项能力。"):L("Only this method is used.","只使用此手法。"),13,y+63,w-26,26,12,Muted);
        }
        private void DrawRight(float w) {
            if(!settingsRight)return;
            if(picker!=Pick.None){DrawPicker(w);return;}
            Text(settingsRight,L("Theft preference","盗取倾向"),13,4,w-26,32,17,Gold,true);
            for(int j=0;j<Preferences.Length;j++) {
                var p=Preferences[j];bool on=Config.Preference==p;
                var card=Button(settingsRight,"",13,42+j*50,w-26,44,()=>Mutate(c=>c with {Preference=p}),on);
                var tr=card.transform;
                Text(tr,(on?"●  ":"○  ")+Name(p),12,2,w-52,22,15,on?Gold:Paper,true);
                Text(tr,Hint(p),30,24,w-68,18,12,Muted);
            }
            Rule(settingsRight,13,195,w-26);
            Text(settingsRight,L("If no preferred ability exists","无优先目标时"),13,198,w-114,30,14,Paper,true);
            Button(settingsRight,Config.Fallback?L("Use others","改选：开"):L("Keep dice","改选：关"),w-113,198,100,30,
                ()=>Mutate(c=>c with {Fallback=!c.Fallback}),Config.Fallback,size:13);
            if(data.Level>=7){
                Text(settingsRight,L("Automatic spell absorption","自动法术吸取"),13,232,w-127,22,14,Paper,true);
                Text(settingsRight,L("Attempt absorption after a successful save.","成功通过豁免后尝试吸取。"),13,254,w-127,21,12,Muted);
                Button(settingsRight,Config.AutoAbsorb?L("Absorb: on","吸取：开"):L("Absorb: off","吸取：关"),w-113,239,100,30,
                    ()=>Mutate(c=>c with {AutoAbsorb=!c.AutoAbsorb}),Config.AutoAbsorb,size:13);
                Button(settingsRight,L("Allowed methods  ›","展开分类设置  ›"),13,281,w-26,32,()=>{
                    picker=Pick.Allowed;DrawSettings();
                },size:14);
                Text(settingsRight,L("Fixed methods never change type. Theft needs sufficient dice and capacity.",
                    "指定手法不会改选其他类别；盗取需足够骰数和储法容量。"),13,316,w-26,33,12,Muted,wrap:true);
            }else{
                Text(settingsRight,L("Automatic theft uses the selected categories; a fixed method never changes type.",
                    "自动选择仅限勾选类别；指定手法不改选其他类别。"),13,234,w-26,42,13,Muted,wrap:true);
                Button(settingsRight,L("Allowed methods  ›","展开分类设置  ›"),13,284,w-26,34,()=>{
                    picker=Pick.Allowed;DrawSettings();
                },size:14);
                Text(settingsRight,L("Theft requires sufficient dice and capacity.","盗取需足够偷袭骰和储法容量。"),13,322,w-26,24,12,Muted);
            }
        }
        private void DrawPicker(float w) {
            bool second=picker is Pick.SecondMethod or Pick.SecondElement or Pick.SecondBasic;
            var hand=HandFor(second);
            string title=picker switch{
                Pick.Allowed=>L("Allowed automatic methods","自动择项 · 允许类别"),
                Pick.FirstMethod=>L("First hand","选择第一手"),Pick.SecondMethod=>L("Second hand","选择第二手"),
                Pick.FirstElement or Pick.SecondElement=>L("Preferred resistance element","优先元素抗力"),
                _=>L("Preferred fundamental trait","优先基础能力")};
            Text(settingsRight,title,13,4,w-111,33,16,Gold,true);
            Button(settingsRight,L("‹ Back","‹ 返回"),w-94,7,80,27,()=>{picker=Pick.None;DrawSettings();},size:13);
            Rule(settingsRight,13,39,w-26);
            float bw=(w-32)/2;
            if(picker is Pick.FirstMethod or Pick.SecondMethod or Pick.Allowed) {
                bool allowed=picker==Pick.Allowed;
                var choices=allowed?ActualMethods:
                    (second?new[]{Method.Disabled,Method.Auto}.Concat(ActualMethods):new[]{Method.Auto}.Concat(ActualMethods)).ToArray();
                for(int j=0;j<choices.Length;j++){
                    var m=choices[j];
                    bool usable=Available(m);
                    string subtitle=!usable?(data.Level<Gate(m)?L($"Lv. {Gate(m)}", $"{Gate(m)} 级解锁"):L("Unavailable","不可用")):
                        m is Method.Auto or Method.Disabled?"":Cost(m)+"d6";
                    bool selected=allowed?AutoAllows(m):hand.Method==m;
                    float x=13+j%2*(bw+6),y=49+j/2*44;
                    var b=Button(settingsRight,"",x,y,bw,38,()=>{
                        if(allowed)Mutate(c=>{
                            var set=(c.AllowedMethods??Array.Empty<Method>()).ToHashSet();
                            if(!set.Add(m))set.Remove(m);
                            return c with {AllowedMethods=ActualMethods.Where(set.Contains).ToArray()};
                        });
                        else Mutate(c=>PutHand(c,second,hand with {Method=m}),true);
                    },selected,usable);
                    Text(b.transform,(allowed?(selected?"✓ ":"□ "):"")+Name(m),7,0,bw-14,subtitle.Length>0?21:38,13,selected?Gold:usable?Paper:Muted,true);
                    if(subtitle.Length>0)Text(b.transform,subtitle,7,20,bw-14,16,11,usable?Muted:Copper);
                }
                Text(settingsRight,allowed?L("With no methods selected, automatic theft leaves sneak attack damage intact.","若未勾选任何手法，自动盗取不会消耗偷袭骰。"):
                    L("Only unlocked methods can be selected.","只能选择已解锁的手法。"),13,280,w-26,45,13,Muted,wrap:true);
                return;
            }
            if(picker is Pick.FirstElement or Pick.SecondElement) {
                var all=(Element[])Enum.GetValues(typeof(Element));
                for(int j=0;j<all.Length;j++){
                    var e=all[j];Button(settingsRight,Name(e),13+j%2*(bw+6),49+j/2*44,bw,38,
                        ()=>Mutate(c=>PutHand(c,second,hand with {Element=e}),true),hand.Element==e);
                }
                Text(settingsRight,L("Choose an energy type the target resists or is immune to. You gain resistance, not immunity.",
                    "可盗取目标的相应元素抗力；若目标免疫该元素，你仍只获得抗力，不获得免疫。"),13,197,w-26,67,13,Muted,wrap:true);
            } else {
                var all=(Basic[])Enum.GetValues(typeof(Basic));
                for(int j=0;j<all.Length;j++){
                    var b=all[j];Button(settingsRight,Name(b),13+j%2*(bw+6),49+j/2*44,bw,38,
                        ()=>Mutate(c=>PutHand(c,second,hand with {Basic=b}),true),hand.Basic==b,size:13);
                }
                Text(settingsRight,L("All three saves are stolen together. A new basic trait theft replaces the previous one.",
                    "三项豁免一同盗取；再次盗取基础能力时，之前的效果结束。"),13,276,w-26,55,13,Muted,wrap:true);
            }
        }
        private static Configuration PutHand(Configuration c,bool second,Hand h)=>second?c with {Second=h}:c with {First=h};
    }
}
