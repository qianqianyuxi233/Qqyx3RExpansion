using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using QqyxCore.UI;
using TMPro;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal sealed class WhiteRavenPanel : MonoBehaviour {
    private static WhiteRavenPanel instance;
    private static bool open;
    private static Rect area=new(40,140,620,480);
    private static Vector2 scroll;
    private static IDisposable coreRegistration;
    private static bool coreChecked;
    private static readonly ViewState Fallback=new();
    private sealed class ViewState {
        internal int Tab,Offset;
        internal bool CareerSelected;
        internal string Flow, Selected, Replace, Notice, UnitId;
        internal void TabTo(int tab) { Tab=tab; Offset=0; Selected=null; Notice=null; }
        internal void FlowTo(string flow) { Flow=flow; Offset=0; Selected=null; Notice=null; }
    }
    private sealed record Row(NineSwordsIndex.Entry Entry, WhiteRavenMove Live);

    internal static void Attach() {
        if(instance!=null)return;
        var root=new GameObject("Nine Swords");
        DontDestroyOnLoad(root);
        instance=root.AddComponent<WhiteRavenPanel>();
        EventBus.Subscribe(new WhiteRavenCombatEnd());
    }
    internal static void Toggle() { Attach();open=!open; }
    internal static bool InStanceLearningSlot(UnitEntityData u,WhiteRavenMove m) =>
        u.Get<WhiteRavenPart>() is {} p && (WhiteRaven.Moves.Any(x=>x.Stance && p.Knows(x)) || m.Rank==1);

    private void Update() {
        if(!WhiteRaven.Available)return;
        if(!coreChecked) {
            coreChecked=true;
            try {
                coreRegistration=PanelPages.Register("qqyx3r.nine-swords","九剑",Mount,220,u=>Warblade.ClassLevel(u?.Descriptor)>0);
                Main.Log?.Log("[NineSwords] QqyxCore page registered.");
            } catch(Exception ex) {Main.Log?.Log("[NineSwords] Core page unavailable: "+ex.Message);}
        }
        try { WhiteRavenResponse.Tick(); }
        catch(Exception ex) {
            Main.Log?.Error("[NineSwords] Reaction queue stopped: "+ex);
            WhiteRavenResponse.Abort();
        }
        var u=Game.Instance?.SelectionCharacter?.SingleSelectedUnit;
        if(Warblade.ClassLevel(u?.Descriptor)>0) {
            u.Ensure<WhiteRavenPart>();
            if(!u.Descriptor.HasFact(WhiteRaven.Recover))u.Descriptor.AddFact(WhiteRaven.Recover);
            if(!u.Descriptor.HasFact(WhiteRaven.FinishRecovery))u.Descriptor.AddFact(WhiteRaven.FinishRecovery);
        }
    }

    private static void Mount(PageContext page) {
        var u=page.Unit;
        var state=new ViewState();
        var part=u.Ensure<WhiteRavenPart>();
        var root=page.Root;
        var skin=page.Skin;
        void Label(string text,int x,int y,int width,int size=14)=>page.Label(text,x,y,width,24,size);
        void Button(string text,int x,int y,int width,Action click)=>page.Button(text,x,y,width,26,click);
        void Draw() {
            foreach(Transform child in root) {child.gameObject.SetActive(false);Destroy(child.gameObject);}
            string[] labels={"学习","准备","步法"};
            for(int i=0;i<labels.Length;i++) {
                int tab=i;Button((state.Tab==i?"● ":"")+labels[i],16+93*i,8,86,()=>{state.TabTo(tab);Draw();});
            }
            Label(Summary(u,part),16,43,625,13);
            if(state.Tab==0) {
                if(!state.CareerSelected) {
                    Label("选择此次学习所属的武道家职业",20,77,580,16);
                    Button("军道之剑",20,111,165,()=>{state.CareerSelected=true;Draw();});
                    Label("贤者之剑与天诛之剑尚未开放。",20,152,580);
                    return;
                }
                Button("← 选职业",16,73,95,()=>{state.CareerSelected=false;state.FlowTo(null);Draw();});
                for(int i=0;i<NineSwordsIndex.Flows.Length;i++) {
                    var f=NineSwordsIndex.Flows[i];
                    Button((state.Flow==f.Id?"● ":"")+f.Title,119+i*87,73,80,()=>{state.FlowTo(f.Id);Draw();});
                }
                if(state.Flow==null){Label("选择要查看的流派。",20,120,580);return;}
            }
            var visible=Rows(state,part).ToArray();
            const int n=4;
            if(visible.Length==0){Label("这一页暂无武技。",20,123,580);return;}
            state.Offset=Math.Max(0,Math.Min(state.Offset,((visible.Length-1)/n)*n));
            for(int i=0;i<n && state.Offset+i<visible.Length;i++) {
                var row=visible[state.Offset+i];int y=112+33*i;
                Button((state.Selected==row.Entry.Name?"▶ ":"")+$"{row.Entry.Rank} 环 · {row.Entry.Name}",20,y,235,
                    ()=>{state.Selected=row.Entry.Name;state.Notice=null;Draw();});
                Label(row.Entry.Type+" · "+row.Entry.Action,266,y,150,13);
                Label(Status(u,part,row,state.Tab),435,y,180,13);
            }
            if(state.Offset>0)Button("上一页",20,248,85,()=>{state.Offset-=n;Draw();});
            if(state.Offset+n<visible.Length)Button("下一页",115,248,85,()=>{state.Offset+=n;Draw();});
            Label($"{state.Offset+1}–{Math.Min(state.Offset+n,visible.Length)} / {visible.Length}",215,248,160);
            var chosen=visible.FirstOrDefault(r=>r.Entry.Name==state.Selected);
            if(chosen==null){Label("点一项查看完整描述、环阶与先决条件。",20,296,590);return;}
            var e=chosen.Entry;
            Label($"{e.Name}  ·  {e.Rank} 环  ·  {e.Type}  ·  {e.Action}",20,281,590,16);
            string req=chosen.Live is {} move && move.Prerequisite>0?$"前置：{move.Prerequisite} 项同流派武技。":"";
            var text=skin.Text(root,req+(chosen.Live?.Text??e.Detail),20,311,580,65,14,PanelSkin.White,false,fullLine:true);
            text.enableAutoSizing=false;text.enableWordWrapping=true;text.overflowMode=TextOverflowModes.Truncate;
            var verb=Verb(u,part,state,chosen);
            if(verb!=null)Button(verb,494,381,108,()=>{Apply(u,part,state,chosen);Draw();});
            if(state.Notice!=null)Label(state.Notice,20,382,465,13);
        }
        Draw();
    }

    private void OnGUI() {
        if(!WhiteRaven.Available)return;
        WhiteRavenResponse.Draw();
        var u=Game.Instance?.SelectionCharacter?.SingleSelectedUnit;
        if(coreRegistration!=null || Warblade.ClassLevel(u?.Descriptor)<1 || WhiteRavenResponse.Active)return;
        if(GUI.Button(new Rect(18,113,75,26),"九剑"))open=!open;
        if(!open)return;
        var v=Fallback;
        if(v.UnitId!=u.UniqueId){v.UnitId=u.UniqueId;v.TabTo(0);v.CareerSelected=false;v.Flow=null;v.Replace=null;}
        area=GUILayout.Window(104729,area,_=>{
            var part=u.Ensure<WhiteRavenPart>();
            int tab=GUILayout.Toolbar(v.Tab,new[]{"学习","准备","步法"});
            if(tab!=v.Tab)v.TabTo(tab);
            GUILayout.Label(Summary(u,part));
            if(tab==0 && !v.CareerSelected){
                GUILayout.Label("选择此次学习所属的武道家职业。");
                if(GUILayout.Button("军道之剑"))v.CareerSelected=true;
            } else {
                if(tab==0){
                    GUILayout.BeginHorizontal();
                    if(GUILayout.Button("← 职业")){v.CareerSelected=false;v.FlowTo(null);}
                    foreach(var f in NineSwordsIndex.Flows)
                        if(GUILayout.Button(f.Title))v.FlowTo(f.Id);
                    GUILayout.EndHorizontal();
                }
                scroll=GUILayout.BeginScrollView(scroll);
                foreach(var r in Rows(v,part)) {
                    if(GUILayout.Button($"{r.Entry.Rank} 环 · {r.Entry.Name} · {Status(u,part,r,tab)}"))v.Selected=r.Entry.Name;
                    if(v.Selected!=r.Entry.Name)continue;
                    GUILayout.Label($"{r.Entry.Type} · {r.Entry.Action}　{r.Live?.Text??r.Entry.Detail}");
                    if(Verb(u,part,v,r) is {} verb && GUILayout.Button(verb))Apply(u,part,v,r);
                    if(v.Notice!=null)GUILayout.Label(v.Notice);
                }
                GUILayout.EndScrollView();
            }
            if(GUILayout.Button("关闭"))open=false;
            GUI.DragWindow(new Rect(0,0,10000,22));
        },"九剑",GUILayout.Width(620),GUILayout.Height(480));
    }

    private static IEnumerable<Row> Rows(ViewState state,WhiteRavenPart part) {
        var live=WhiteRaven.Moves.Where(m=>state.Tab==0
            ? NineSwordsIndex.Canonical(m.Flow)==state.Flow
            : part.Knows(m) && m.Stance==(state.Tab==2)).ToArray();
        var index=NineSwordsIndex.All.Where(x=>x.Flow==state.Flow).ToArray();
        var rows=live.Select(m=>new Row(index.FirstOrDefault(x=>x.Name==m.Name)??new NineSwordsIndex.Entry(
            m.Flow,m.Name,m.Rank,m.Stance?"步法":"招式",m.Stance?"迅捷":m.Reactive?"直觉／自动":
            m.Ability?.IsFullRoundAction==true?"整轮":m.Ability?.ActionType.ToString() switch {
                "Move"=>"移动","Swift"=>"迅捷","Free"=>"自由",_=>"标准"
            },"",m.Text),m));
        if(state.Tab==0)rows=rows.Concat(index.Where(e=>!live.Any(m=>m.Name==e.Name)).Select(e=>new Row(e,null)));
        return rows.OrderBy(x=>x.Entry.Rank).ThenBy(x=>x.Entry.Type=="步法").ThenBy(x=>x.Entry.Name,StringComparer.Ordinal);
    }

    private static string Summary(UnitEntityData u,WhiteRavenPart p) {
        var caps=WarbladeProgression.At(Warblade.ClassLevel(u.Descriptor));
        return $"军道之剑 · 武道家等级 {Warblade.CurrentInitiatorLevel(u.Descriptor)} · 最高 {Warblade.MaxRank(u.Descriptor)} 环  |  "+
            $"招式 {WhiteRaven.Moves.Count(m=>!m.Stance && p.Knows(m))}/{caps.Known}  准备 {WhiteRaven.Moves.Count(p.Ready)}/{caps.Readied}  步法 {WhiteRaven.Moves.Count(m=>m.Stance && p.Knows(m))}/{caps.Stances}";
    }
    private static string Status(UnitEntityData u,WhiteRavenPart p,Row row,int tab) {
        if(row.Live is not {} m)return row.Entry.Status;
        if(tab==2)return WhiteRavenRules.Has(u,m.Buff)?"生效中":"未启用";
        if(tab==1)return !p.Ready(m)?"未准备":p.Spent(m)?"已消耗":m.Toggle && p.Enabled(m.Key)?"已准备 · 开":"已准备";
        if(p.Knows(m))return "已学";
        if(Warblade.MaxRank(u.Descriptor)<m.Rank)return "未达环阶";
        if(WhiteRaven.Moves.Count(x=>NineSwordsIndex.Canonical(m.Flow)==NineSwordsIndex.Canonical(x.Flow)&&p.Knows(x))<m.Prerequisite)
            return "缺少流派前置";
        if(m.Stance && !InStanceLearningSlot(u,m))return "首个步法限 1 环";
        var cap=WarbladeProgression.At(Warblade.ClassLevel(u.Descriptor));
        return WhiteRaven.Moves.Count(x=>x.Stance==m.Stance && p.Knows(x))>=(m.Stance?cap.Stances:cap.Known)
            ?"暂无名额":"可学习";
    }
    private static string Verb(UnitEntityData u,WhiteRavenPart p,ViewState view,Row row) {
        if(u.IsInCombat || row.Live is not {} m)return null;
        if(view.Tab==1)return p.Ready(m)?"卸下":"准备";
        if(view.Tab==2)return WhiteRavenRules.Has(u,m.Buff)?"结束步法":"启用步法";
        if(p.Knows(m))return !m.Stance && p.NextReplacementLevel()>0?
            (view.Replace==m.Key?"取消替换":"替换此招"):null;
        string reason=Status(u,p,row,0);
        if(view.Replace!=null && !m.Stance && (reason=="暂无名额" || reason=="可学习"))return "换成此招";
        return reason=="可学习"?"学习":null;
    }
    private static void Apply(UnitEntityData u,WhiteRavenPart p,ViewState v,Row row) {
        var m=row.Live;
        if(v.Tab==0 && p.Knows(m) && !m.Stance && p.NextReplacementLevel()>0){
            v.Replace=v.Replace==m.Key?null:m.Key;v.Notice=v.Replace==null?null:"请选择替换后的招式。";return;
        }
        if(v.Tab==0 && !m.Stance && v.Replace!=null) {
            if(p.Replace(WhiteRaven.Find(v.Replace),m)){v.Replace=null;v.Notice=null;}
            else v.Notice="无法替换：请检查环阶和先决条件。";
            return;
        }
        v.Notice=(v.Tab==0?p.Learn(m):v.Tab==1?p.ToggleReady(m):WhiteRavenRules.Switch(u,m))
            ?null:"无法操作：请检查名额、环阶和先决条件。";
    }
}

internal sealed class WhiteRavenCombatEnd : IUnitCombatHandler {
    public void HandleUnitJoinCombat(UnitEntityData unit) { }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(WhiteRaven.Available && unit!=null)WhiteRavenRules.ClearEncounter(unit);
    }
}
