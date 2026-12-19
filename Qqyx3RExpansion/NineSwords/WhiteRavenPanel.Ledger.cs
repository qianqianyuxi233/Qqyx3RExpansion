using System;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using QqyxCore.UI;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Qqyx3RExpansion.NineSwords;

internal sealed partial class WhiteRavenPanel {
    // The Core owns its window, entry, scale, and page lifetime. All art and input here
    // belong to a single child of PageContext.Root, never to the Core host or its header.
    private sealed class MartialLedger {
        private readonly PageContext page;
        private readonly ViewState v = new();
        private readonly UnitEntityData u;
        private readonly WhiteRavenPart p;
        private readonly PanelSkin skin;
        private RectTransform root;
        private ScrollRect catalogScroll;
        private float catalogY = 1;
        private bool renderedCombat;
        private int lastDebt, lastSpent, lastGranted, lastStance;
        private bool inDraw;
        private static readonly Color Background = new Color32(20,25,31,254), Card = new Color32(34,41,48,255),
            Inset = new Color32(25,32,38,255), Line = new Color32(65,73,78,255), Quiet = new Color32(180,181,175,255),
            InkWhite = new Color32(241,233,212,255), Gold = new Color32(226,193,133,255), GoldDark = new Color32(91,73,46,255),
            Jade = new Color32(144,204,180,255), Garnet = new Color32(231,156,145,255);
        private static readonly string[] Tabs = {"学习","准备","步法"};
        private static readonly string[] SectionNames={"流派武谱","备战招式","步法"};
        private static readonly MartialTrack[] Order={MartialTrack.Warblade,MartialTrack.Swordsage,MartialTrack.Crusader};
        private float W => PageContext.Width;
        private float H => PageContext.Height;
        private float Inner => W-28;
        private MartialTrackState State => p.State(v.Track);
        private int StanceSignature()=>WhiteRaven.Moves.Where(m=>m.Stance && WhiteRavenRules.Has(u,m.Buff)).Aggregate(17,(hash,m)=>unchecked(hash*31+m.Key.GetHashCode()+(int)p.StanceSource(m.Key)));
        private static string Crest(MartialTrack t)=>"career."+t.ToString().ToLowerInvariant();
        private static string SchoolCrest(string id)=>"meditate."+(id switch {"白鸦"=>"white","石龙"=>"stone",_=>id});
        private static string FlowName(string id)=>SwordsageClassFeatures.FlowName(NineSwordsIndex.Canonical(id));
        private static string FlowFlavour(string id)=>id switch{
            "白鸦"=>"号令与合击","石龙"=>"扎根与破甲","tiger"=>"腾跃与双刃","iron"=>"兵刃与反击","diamond"=>"专注与先机",
            "desert"=>"疾行与烈焰","shadow"=>"隐匿与奇袭","devoted"=>"信念与守护","sun"=>"借势与摔投",_=>""
        };
        private static string CareerFlavour(MartialTrack t)=>t switch{
            MartialTrack.Warblade=>"以兵刃破局，主动重整招式。",MartialTrack.Swordsage=>"择流派研习，以专精锤炼战技。",_=>"以信念迎敌，在战斗中陆续获得招式。"
        };
        internal MartialLedger(PageContext context) {page=context;skin=page.Skin;u=page.Unit;p=u.Ensure<WhiteRavenPart>();}
        internal void Open(){Draw(false);page.Refresh+=Refresh;}
        private void Refresh(){
            if(inDraw || !page.IsCurrent || !root)return;
            if(renderedCombat!=u.IsInCombat || (v.CareerSelected && v.Tab!=0 &&
                (State.Spent.Count!=lastSpent || State.GrantCursor!=lastGranted || (v.Tab==2 && StanceSignature()!=lastStance) || (v.Track==MartialTrack.Crusader && CrusaderResolve.Pending(u)!=lastDebt))))
                Draw(true);
        }
        private void Draw(bool preserve){
            if(inDraw)return;
            inDraw=true;
            try {
                catalogY=preserve && catalogScroll?catalogScroll.verticalNormalizedPosition:1;
                if(float.IsNaN(catalogY)||float.IsInfinity(catalogY))catalogY=1;
                catalogScroll=null;
                if(root){root.gameObject.SetActive(false);Destroy(root.gameObject);}
                root=PanelSkin.Box(page.Root,"Martial Ledger",0,0,W,H);
                PanelSkin.Paint(root,Background,true);
                var careers=Order.Where(t=>MartialSourceDispatch.ClassLevel(u,t)>0).ToArray();
                if(careers.Length>0 && !careers.Contains(v.Track)){v.Track=careers[0];v.CareerSelected=false;v.FlowTo(null);v.Replace=null;}
                renderedCombat=u.IsInCombat;
                lastSpent=State.Spent.Count;lastGranted=State.GrantCursor;lastStance=v.Tab==2?StanceSignature():0;
                lastDebt=v.Track==MartialTrack.Crusader && v.CareerSelected?CrusaderResolve.Pending(u):0;
                DrawHeader();
                if(careers.Length==0){
                    Empty(root,"无武道家职业","已装备武术奇物的角色，可以单独管理奇物授予的招式。",18,110,Inner-8);
                    if(MartialGear.HasGear(u))Button(root,"管理奇物授招",30,214,150,34,()=>MartialGear.TogglePanel(u),true);
                    return;
                }
                if(!v.CareerSelected){CareerIndex(careers);return;}
                bool focus=v.Tab==0 && v.Track==MartialTrack.Swordsage && SwordsageClassFeatures.FocusKinds.Any(k=>SwordsageClassFeatures.Limit(u,k.Kind)>0);
                Button(root,MartialClasses.Name(v.Track)+"  ›",14,64,128,30,()=>{v.CareerSelected=false;v.FlowTo(null);Draw(false);});
                if(v.Tab==0 && v.Flow!=null && !v.SwordsageFocusOpen)
                    Button(root,FlowName(v.Flow)+"  ›",150,64,108,30,()=>{v.FlowTo(null);Draw(false);});
                else Txt(root,v.SwordsageFocusOpen?"流派专精":v.TyrannyList?"自愿名单":SectionNames[v.Tab],151,64,150,30,15,Quiet);
                if(focus)Button(root,v.SwordsageFocusOpen?"返回武谱":"流派专精",W-134,64,120,30,
                    ()=>{v.SwordsageFocusOpen=!v.SwordsageFocusOpen;Draw(false);},v.SwordsageFocusOpen);
                if(v.Tab==1 && MartialGear.HasGear(u))
                    Button(root,"奇物授招",W-126,64,112,30,()=>MartialGear.TogglePanel(u));
                if(v.SwordsageFocusOpen)Focus();
                else if(v.TyrannyList && v.Tab==2 && v.Track==MartialTrack.Crusader && State.Known.Contains("devotedTyranny"))Allies();
                else if(v.Tab==0 && v.Flow==null)SchoolIndex();
                else Catalog();
                Footer();
            }finally{inDraw=false;}
        }

        private TextMeshProUGUI Txt(Transform parent,string text,float x,float y,float w,float h,float size,Color color,bool bold=false,
                TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft) =>
            skin.Text(parent,text??"",x,y,w,h,size,color,bold,align);
        private Button Button(Transform parent,string text,float x,float y,float w,float h,Action click,bool active=false){
            return skin.Button(parent,text,x,y,w,h,Guard(click),active?GoldDark:Card,14,active?Gold:Line,active?InkWhite:Quiet);
        }
        private Action Guard(Action fn)=>()=>{
            if(!page.IsCurrent)return;
            try { if(renderedCombat!=u.IsInCombat){Draw(true);return;} fn(); }
            catch(Exception ex){Main.Log?.Error("[NineSwords] Ledger: "+ex);v.Notice="此项未能完成，请重试。";Draw(true);}
        };
        private RectTransform ClickCard(Transform parent,string name,float x,float y,float w,float h,Action action,bool active=false){
            var b=skin.Button(parent,"",x,y,w,h,Guard(action),active?new Color32(48,52,48,255):Card,14,active?Gold:Line);
            b.name=name;
            return (RectTransform)b.transform;
        }
        private void DrawHeader(){
            var head=PanelSkin.Box(root,"Ledger Header",0,0,W,54);
            PanelSkin.Paint(head,Inset);
            PanelSkin.Plate(head,"Rule",14,53,Inner,1,Line);
            PanelSkin.Plate(head,"Spine",14,13,3,27,Gold);
            Txt(head,"九剑武谱",26,5,120,40,23,InkWhite,true);
            Txt(head,u.CharacterName,146,10,W-398,30,14,Quiet);
            float tx=W-239;
            for(int i=0;i<3;i++){
                int tab=i;
                Button(head,Tabs[i],tx+tab*75,11,69,31,()=>{
                    if(v.Tab==tab)return;
                    v.TabTo(tab);v.Replace=null;Draw(false);
                },v.Tab==i);
            }
        }
        private void Title(Transform parent,string title,string hint,float y,float w){
            Txt(parent,title,0,y,w,28,19,InkWhite,true);
            Txt(parent,hint,0,y+29,w,22,14,Quiet);
        }
        private void Empty(Transform parent,string title,string hint,float x,float y,float w){
            var blank=PanelSkin.Frame(parent,"Empty",x,y,w,91,Inset,Line);
            Txt(blank,title,13,11,w-26,28,17,InkWhite,true);
            Txt(blank,hint,13,44,w-26,32,14,Quiet);
        }
        private void CareerIndex(MartialTrack[] careers){
            var pane=PanelSkin.Box(root,"Career Index",14,75,Inner,H-105);
            Title(pane,"选择武道家职业",v.Tab==0?"每个职业独立学习和准备武技。先选择这次要研习的职业。":"选择要查看的职业；同名武技按来源职业分别结算。",0,Inner);
            int n=0;
            foreach(var t in careers){
                var track=t;int level=MartialSourceDispatch.Initiator(u,t);
                var card=ClickCard(pane,"Career-"+t,0,68+n++*91,Inner,80,()=>{if(v.Track!=track)v.Replace=null;v.Track=track;v.CareerSelected=true;v.FlowTo(null);Draw(false);});
                PanelSkin.IconSlot(card,NineSwordsArt.Badge(Crest(t)),12,12,56,Line);
                Txt(card,MartialClasses.Name(t),82,10,Inner-231,27,19,InkWhite,true);
                Txt(card,CareerFlavour(t),82,40,Inner-231,24,14,Quiet);
                Txt(card,$"武道家等级  {level}",Inner-160,11,122,24,14,Gold,false,TextAlignmentOptions.MidlineRight);
                Txt(card,$"最高  {InitiatorLevelRules.HighestManeuverRank(level)} 环",Inner-160,39,122,21,13,Quiet,false,TextAlignmentOptions.MidlineRight);
                Txt(card,"›",Inner-29,22,19,30,23,Gold);
            }
            if(careers.Length==1){
                var solo=careers[0];
                var guide=PanelSkin.Frame(pane,"Discipline Preview",0,169,Inner,102,Inset,Line);
                var roster=NineSwordsIndex.Flows.Where(f=>NineSwordsIndex.HasFlow(solo,f.Id)).ToArray();
                Txt(guide,"本职业流派",13,9,Inner-26,23,14,Gold,true);
                for(int i=0;i<roster.Length;i++){
                    float step=(Inner-24)/roster.Length,gx=12+i*step;
                    PanelSkin.IconSlot(guide,NineSwordsArt.Badge(SchoolCrest(roster[i].Id)),gx+2,44,30,Line);
                    Txt(guide,roster[i].Title,gx+38,41,step-40,36,13,InkWhite);
                }
            }
            HairFooter("选定职业后仍可切换，不会消耗学习名额。");
        }
        private void SchoolIndex(){
            var pane=PanelSkin.Box(root,"Discipline Index",14,111,Inner,H-176);
            Title(pane,"选择流派","查看各环招式与步法，包括目前不能学习的条目。",0,Inner);
            var flows=NineSwordsIndex.Flows.Where(f=>NineSwordsIndex.HasFlow(v.Track,f.Id)).ToArray();
            float cw=(Inner-10)/2;
            for(int i=0;i<flows.Length;i++){
                var f=flows[i];float x=(i%2)*(cw+10),y=62+(i/2)*84;
                var card=ClickCard(pane,"School-"+f.Id,x,y,cw,73,()=>{v.FlowTo(f.Id);Draw(false);});
                PanelSkin.IconSlot(card,NineSwordsArt.Badge(SchoolCrest(f.Id)),11,12,48,Line);
                Txt(card,f.Title,71,9,cw-100,27,18,InkWhite,true);
                Txt(card,FlowFlavour(f.Id),71,39,cw-100,21,14,Quiet);
                Txt(card,"›",cw-26,18,17,32,20,Gold);
            }
        }
        private void HairFooter(string hint){
            PanelSkin.Plate(root,"Colophon",14,H-44,Inner,1,Line);
            Txt(root,hint,16,H-40,Inner-4,30,13,Quiet);
        }
        private void Footer(){
            var st=State;var caps=p.EffectiveCaps(v.Track);
            int stances=WhiteRaven.Moves.Count(m=>m.Stance && st.Known.Contains(m.Key));
            int il=MartialSourceDispatch.Initiator(u,v.Track);
            float y=H-44,cw=Inner/5;
            PanelSkin.Plate(root,"Ledger Foot Rule",14,y-2,Inner,1,Line);
            string[] keys={"武道家等级","最高环阶","已知招式","已准备","已知步法"};
            string[] vals={il.ToString(),InitiatorLevelRules.HighestManeuverRank(il)+" 环",(st.Known.Count-stances)+"/"+caps.Known,
                st.Readied.Count+"/"+caps.Readied,stances+"/"+caps.Stances};
            for(int i=0;i<5;i++){
                float x=14+i*cw;if(i>0)PanelSkin.Plate(root,"Divider",x,y+11,1,17,Line);
                Txt(root,keys[i],x+8,y+1,cw-16,16,11,Quiet);
                skin.Text(root,vals[i],x+8,y+16,cw-16,26,16,i<2?Gold:InkWhite,true,fullLine:true);
            }
        }

        private sealed class ScrollArea {
            internal RectTransform Content;
            internal MartialLedgerWheel View;
            internal float Width,Height;
            internal void Size(float total,float position=1){
                Content.sizeDelta=new Vector2(Width,Mathf.Max(Height,total));
                View.verticalNormalizedPosition=position;
            }
        }
        private ScrollArea Scroll(Transform parent,string name,float x,float y,float w,float h){
            var frame=PanelSkin.Frame(parent,name,x,y,w,h,Inset,Line,true);
            var viewport=PanelSkin.Box(frame,"Viewport",1,1,w-15,h-2);
            PanelSkin.Paint(viewport,Inset,true);viewport.gameObject.AddComponent<RectMask2D>();
            var sr=viewport.gameObject.AddComponent<MartialLedgerWheel>();
            sr.vertical=true;sr.horizontal=false;sr.inertia=false;sr.movementType=ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity=38;sr.viewport=viewport;
            var rows=PanelSkin.Box(viewport,"Rows",0,0,w-15,h-2);sr.content=rows;
            var bar=PanelSkin.Box(frame,"Scroll Rail",w-11,5,7,h-10);
            PanelSkin.PaintRounded(bar,Background,true,true);
            var slide=bar.gameObject.AddComponent<Scrollbar>();
            var lane=PanelSkin.Node(bar,"Sliding Area");PanelSkin.Fill(lane);
            var thumb=PanelSkin.Node(lane,"Thumb");PanelSkin.Fill(thumb);
            slide.targetGraphic=PanelSkin.PaintRounded(thumb,PanelSkin.Copper,true,true);slide.handleRect=thumb;
            slide.direction=Scrollbar.Direction.BottomToTop;slide.navigation=new Navigation{mode=Navigation.Mode.None};
            sr.verticalScrollbar=slide;sr.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;sr.SetWheelRail(bar);
            return new ScrollArea{Content=rows,View=sr,Width=w-15,Height=h-2};
        }
        private void Catalog(){
            const float gap=10;
            float top=104;
            if(v.Tab==1 && v.Track==MartialTrack.Crusader){
                var debt=PanelSkin.Frame(root,"Steel Resolve",14,top,Inner,40,Inset,Line);
                Txt(debt,$"延伤池  {CrusaderResolve.Pending(u)} / {CrusaderResolve.Capacity(u)}",11,2,158,35,15,Gold,true);
                string mode=CrusaderResolve.HealDebtFirst(u)?"治疗：延伤优先":"治疗：生命优先";
                if(u.IsInCombat)Txt(debt,mode,173,2,144,35,14,Quiet);
                else Button(debt,mode,168,5,150,30,()=>{if(!u.IsInCombat)CrusaderResolve.SetHealDebtFirst(u,!CrusaderResolve.HealDebtFirst(u));Draw(true);});
                if(State.Readied.Count<p.EffectiveCaps(v.Track).Readied)Txt(debt,"未备满，牌堆将更快重洗。",327,2,Inner-412,35,13,Quiet);
                if(u.IsInCombat)Button(debt,"刷新",Inner-69,5,61,30,()=>Draw(true));
                top+=47;
            }
            var rows=v.Track==MartialTrack.Warblade?Rows(v,p).ToArray():ExtraRows(p,v);
            float left=Mathf.Round(Inner*.51f), right=Inner-left-gap;
            float xRight=14+left+gap, sectionH=H-top-57;
            var leftPane=PanelSkin.Box(root,"Maneuver Catalog",14,top,left,sectionH);
            var rightPane=PanelSkin.Box(root,"Maneuver Detail",xRight,top,right,sectionH);
            Txt(leftPane,v.Tab==0?FlowName(v.Flow):v.Tab==1?"招式目录":"步法目录",1,0,left-72,27,17,InkWhite,true);
            Txt(leftPane,rows.Length+" 项",left-70,0,68,27,13,Quiet,false,TextAlignmentOptions.MidlineRight);
            if(rows.Length==0){
                Empty(leftPane,v.Tab==1?"尚无可准备的招式":"此处暂无武技",v.Tab==0?"请返回流派目录。":"可先在学习页研习对应武技。",0,34,left);
                return;
            }
            // Selection is presentation only. Merely opening the ledger never learns,
            // prepares, recovers, switches a stance, or spends an action.
            string Token(Row r)=>r.Live?.Key??(r.Entry.Flow+":"+r.Entry.Name);
            var selected=rows.FirstOrDefault(r=>Token(r)==v.Selected)??rows[0];
            v.Selected=Token(selected);
            var list=Scroll(leftPane,"Ranked Moves",0,34,left,sectionH-34);
            catalogScroll=list.View;
            int previous=-1,il=MartialSourceDispatch.Initiator(u,v.Track);
            int stances=WhiteRaven.Moves.Count(m=>m.Stance && State.Known.Contains(m.Key));
            var cap=p.EffectiveCaps(v.Track);
            string Badge(Row r)=>v.Track==MartialTrack.Warblade?Status(u,p,r,v.Tab,v.Replace):
                ExtraBadge(u,p,v,r,InitiatorLevelRules.HighestManeuverRank(il),stances,cap);
            float yy=4, cw=list.Width-12;
            foreach(var row in rows){
                if(row.Entry.Rank!=previous){
                    previous=row.Entry.Rank;
                    yy+=skin.SectionBar(list.Content,previous+" 环",6,yy,cw,Gold);
                }
                bool isSelected=Token(row)==v.Selected;
                string badge=Badge(row);
                var card=ClickCard(list.Content,"Move-"+Token(row),6,yy,cw,56,()=>{
                    v.Selected=Token(row);v.Notice=null;Draw(true);
                },isSelected);
                if(isSelected)PanelSkin.Plate(card,"Selection",1,8,3,40,Gold);
                PanelSkin.IconSlot(card,row.Live?.Icon??NineSwordsArt.Badge(SchoolCrest(NineSwordsIndex.Canonical(row.Entry.Flow))),9,8,40,Line);
                Txt(card,row.Entry.Name,59,4,cw-67,25,16,InkWhite,true);
                string category=(row.Live?.Stance==true?"步法":row.Entry.Type)+" · "+(row.Live==null?row.Entry.Action:ActionLabel(row.Live,v.Track));
                Txt(card,category,59,29,cw-172,21,13,Quiet);
                Txt(card,badge,cw-119,29,109,21,13,StateColor(badge),false,TextAlignmentOptions.MidlineRight);
                yy+=61;
            }
            list.Size(yy+2,catalogY);
            DetailCard(rightPane,right,sectionH,selected,Badge(selected));
        }
        private static Color StateColor(string label){
            if(label==null)return Quiet;
            if(label.Contains("可学习")||label.Contains("生效中")||label.StartsWith("已准备")||label=="已授予")return Jade;
            if(label.StartsWith("已消耗")||label.StartsWith("未授予"))return Garnet;
            return Quiet;
        }
        private void DetailCard(Transform outer,float w,float h,Row selected,string status){
            Txt(outer,"武技详解",1,0,w-2,27,17,InkWhite,true);
            var card=PanelSkin.Frame(outer,"Detail Leaf",0,34,w,h-34,Card,Line);
            var e=selected.Entry;var m=selected.Live;
            var sprite=m?.Icon??NineSwordsArt.Badge(SchoolCrest(NineSwordsIndex.Canonical(e.Flow)));
            PanelSkin.IconSlot(card,sprite,12,12,56,PanelSkin.CopperSoft);
            Txt(card,e.Name,80,9,w-93,30,20,InkWhite,true);
            Txt(card,$"{FlowName(e.Flow)}   ·   {e.Rank} 环",80,41,w-93,23,14,Gold);
            PanelSkin.Plate(card,"Rule",12,78,w-24,1,Line);
            var actions=new List<(string title,Action run)>();var notes=new List<string>();
            if(v.Track==MartialTrack.Warblade){
                if(Verb(u,p,v,selected) is {} verb)actions.Add((verb,()=>{if(verb==Verb(u,p,v,selected))Apply(u,p,v,selected);Draw(true);}));
                if(v.Tab==1&&u.IsInCombat&&m!=null&&p.Spent(m)&&p.HasRecoveryFeat(MartialRecoveryFeats.Quick))
                    actions.Add((p.SelectedQuick(v.Track,m.Key)?"已选快速恢复":"设为快速恢复",()=>{p.PickQuick(v.Track,m.Key);Draw(true);}));
            }else ExtraActions(u,p,v,selected,(text,_,__,___,____)=>notes.Add(text),(text,_,__,___,act)=>{if(text!="学习" || status=="可学习")actions.Add((text,act));},()=>Draw(true));
            float cardH=h-34, x=12, tw=w-24;
            float opH=actions.Count==0?0:Mathf.Ceil(actions.Count/2f)*35+5;
            float noteH=string.IsNullOrEmpty(v.Notice)?0:34;
            float paneH=cardH-90-opH-noteH-8;
            var info=Scroll(card,"Description Scroll",x,86,tw,paneH);
            float iw=info.Width-16,dy=7;
            dy+=Paragraph(info.Content,(m?.Stance==true?"步法":e.Type)+" · "+(m==null?e.Action:ActionLabel(m,v.Track))+"    |    "+status,8,dy,iw,14,StateColor(status),true)+6;
            dy+=Paragraph(info.Content,m?.Text??e.Detail,8,dy,iw,15,InkWhite)+9;
            if(v.Tab==2)dy+=Paragraph(info.Content,"\u4f7f\u7528\u539f\u751f\u80fd\u529b\u680f\u5f00\u5173\u6b65\u6cd5\u3002",8,dy,iw,13,Gold)+5;
            if(m is {Prerequisite:>0})
                dy+=Paragraph(info.Content,$"前置：{m.Prerequisite} 项同流派武技",8,dy,iw,13,Gold)+5;
            if(v.Tab==0&&v.Flow!=null)dy+=Paragraph(info.Content,PreferredWeaponsLabel(v.Flow),8,dy,iw,13,Quiet)+5;
            foreach(string note in notes)dy+=Paragraph(info.Content,note,8,dy,iw,13,Quiet)+5;
            info.Size(dy+5);
            if(noteH>0)Paragraph(card,v.Notice,x,cardH-opH-noteH,tw,13,Gold);
            for(int i=0;i<actions.Count;i++){
                var cmd=actions[i];bool lone=i==actions.Count-1 && i%2==0;
                float bw=lone?tw:(tw-6)/2;
                Button(card,cmd.title,x+(i%2)*(bw+6),cardH-opH+(i/2)*35,bw,30,cmd.run,i==0);
            }
        }
        private float Paragraph(Transform parent,string value,float x,float y,float w,float size,Color c,bool bold=false){
            var txt=Txt(parent,value,x,y,w,22,size,c,bold,TextAlignmentOptions.TopLeft);
            txt.enableWordWrapping=true;txt.enableAutoSizing=false;txt.overflowMode=TextOverflowModes.Overflow;
            float h=Mathf.Max(size+6,Mathf.Ceil(txt.GetPreferredValues(value??"",w,Mathf.Infinity).y)+3);
            txt.rectTransform.sizeDelta=new Vector2(w,h);return h;
        }
        private void Focus(){
            var pane=PanelSkin.Box(root,"Discipline Focus",14,109,Inner,H-169);
            Title(pane,"流派专精","可在战斗外选择已掌握贤者招式的流派。选择后占用该类专精名额。",0,Inner);
            var eligible=SwordsageClassFeatures.EligibleFlows(u).ToArray();
            float y=60;
            foreach(var (kind,title) in SwordsageClassFeatures.FocusKinds){
                int limit=SwordsageClassFeatures.Limit(u,kind);
                var picked=SwordsageClassFeatures.Choices(u,kind).ToArray();
                var options=!u.IsInCombat && picked.Length<limit?eligible.Except(picked).ToArray():Array.Empty<string>();
                var group=PanelSkin.Frame(pane,"Focus-"+kind,0,y,Inner,85,Card,Line);
                Txt(group,title,13,8,146,25,16,InkWhite,true);
                Txt(group,limit>0?(picked.Length==0?"尚未选择":string.Join("、",picked.Select(FlowName)))+"   "+picked.Length+"/"+limit:"尚未获得",162,8,Inner-177,25,14,Quiet);
                if(options.Length>0){
                    float step=(Inner-24)/Math.Max(6,options.Length);
                    for(int j=0;j<options.Length;j++){
                        string id=options[j];
                        Button(group,FlowName(id),12+j*step,42,step-5,30,()=>{if(!u.IsInCombat)SwordsageClassFeatures.Pick(u,kind,id);Draw(false);});
                    }
                }else Txt(group,limit==0?"随职业等级解锁":picked.Length>=limit?"本类名额已用完":u.IsInCombat?"战斗中不能选择专精":"须先以贤者之剑习得对应流派的武技。",13,42,Inner-26,26,13,Quiet);
                y+=92;
            }
        }
        private void Allies(){
            var pane=PanelSkin.Box(root,"Tyranny Allies",14,109,Inner,H-166);
            Button(pane,"返回步法",Inner-102,0,100,31,()=>{v.TyrannyList=false;Draw(false);});
            Title(pane,"暴君灵光 · 自愿名单","只有明确同意的队友才会为你支付生命；再次点击即可撤回。",0,Inner-116);
            var friends=DevotedSpiritContent.Team(u).Where(x=>x!=u && x.IsDirectlyControllable && !x.IsPet && !x.IsSummoned()).ToArray();
            if(friends.Length==0){Empty(pane,"当前没有可加入的队友","队伍名单随当前队伍变化。",0,70,Inner);return;}
            var list=Scroll(pane,"Eligible Allies",0,61,Inner,H-237);
            float y=6;
            foreach(var friend in friends){
                bool on=DevotedSpiritRemaining.TyrannyOffered(u,friend);
                Txt(list.Content,friend.CharacterName,12,y,list.Width-154,34,15,InkWhite);
                Button(list.Content,on?"已同意":"未同意",list.Width-114,y,103,31,()=>{DevotedSpiritRemaining.ToggleTyrannyOffer(u,friend);Draw(true);},on);
                y+=38;
            }
            list.Size(y+3);
        }
    }
}

/// <summary>Native list wheel with a fallback for input modules that do not forward wheel events.</summary>
// The mounted content owns its lifetime. Do not gate wheel input on the separate 3R fallback-window setting.
internal sealed class MartialLedgerWheel : ScrollRect {
    private RectTransform rail;
    private int handledFrame = -1;
    private readonly List<RaycastResult> hits = new();

    internal void SetWheelRail(RectTransform thumbRail) {
        rail = thumbRail;
        var relay = thumbRail.gameObject.AddComponent<MartialLedgerRail>();
        relay.Target = this;
    }

    private static bool InputAvailable() => Application.isFocused
        && Game.Instance?.IsControllerMouse == true && UnityModManagerNet.UnityModManager.UI.Instance?.Opened != true;

    public override void OnScroll(PointerEventData data) {
        if (data == null || data.scrollDelta.y == 0 || !IsActive() || !InputAvailable()) return;
        if (handledFrame != Time.frameCount) {
            handledFrame = Time.frameCount;
            base.OnScroll(data);
        }
        data.Use();
    }

    internal static bool NeedsWheelFallback(int handled, int current, float delta) =>
        handled != current && !float.IsNaN(delta) && !float.IsInfinity(delta) && Math.Abs(delta) > .001f;

    protected override void LateUpdate() {
        // EventSystem.Update has already had the first chance. Rewired/legacy input
        // may leave scrollDelta empty even when the physical wheel has moved.
        float wheel = Input.mouseScrollDelta.y;
        if (NeedsWheelFallback(handledFrame, Time.frameCount, wheel) && IsActive() &&
            content != null && viewport != null && InputAvailable() && EventSystem.current is { } es) {
            Vector2 mouse = Input.mousePosition;
            var pointer = new PointerEventData(es) { position = mouse, scrollDelta = new Vector2(0f, wheel) };
            if (OwnsWheel(pointer, es)) OnScroll(pointer);
        }
        base.LateUpdate();
    }

    private bool OwnsWheel(PointerEventData pointer, EventSystem es) {
        if (!RectTransformUtility.RectangleContainsScreenPoint(viewport, pointer.position)
            && !(rail != null && RectTransformUtility.RectangleContainsScreenPoint(rail, pointer.position))) return false;
        hits.Clear();
        es.RaycastAll(pointer, hits);
        foreach (var hit in hits) {
            if (hit.gameObject == null) continue;
            var node = hit.gameObject.transform;
            // A native overlay on top gets its input. Do not scroll behind it.
            return node == viewport || node.IsChildOf(viewport) || (rail != null && (node == rail || node.IsChildOf(rail)));
        }
        return false;
    }
}

internal sealed class MartialLedgerRail : MonoBehaviour, IScrollHandler {
    internal MartialLedgerWheel Target;
    public void OnScroll(PointerEventData data) {
        if (Target != null) Target.OnScroll(data);
    }
}
