using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal sealed class WhiteRavenPanel : MonoBehaviour {
    private static WhiteRavenPanel instance;
    private static bool open;
    private static int page;

    private static Vector2 scroll;
    private static IDisposable coreRegistration;
    private static bool coreChecked;
    private static Rect area=new(40,140,570,470);
    private static string selection;
    private static string notice;
    private static string replacement;
    private static string replacementOwner;

    internal static void Attach() {
        if(instance!=null)return;
        var root=new GameObject("Nine Swords - White Raven");
        DontDestroyOnLoad(root);
        instance=root.AddComponent<WhiteRavenPanel>();
        Kingmaker.PubSubSystem.EventBus.Subscribe(new WhiteRavenCombatEnd());
    }
    internal static void Toggle() { Attach();open=!open; }
    internal static bool InStanceLearningSlot(UnitEntityData u,WhiteRavenMove m) =>
        u.Get<WhiteRavenPart>() is {} p && (WhiteRaven.Moves.Any(x=>x.Stance && p.Knows(x)) || m.Rank==1);

    private void Update() {
        if(!WhiteRaven.Available)return;
        CheckCore();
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
    private static void CheckCore() {
        if(coreChecked)return;
        coreChecked=true;
        var type=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x=>x.GetName().Name=="QqyxCore")
            ?.GetType("QqyxCore.UI.PanelPages");
        if(type==null)return;
        try {
            var register=type.GetMethod("Register");
            var callback=Delegate.CreateDelegate(register.GetParameters()[2].ParameterType,
                typeof(WhiteRavenPanel).GetMethod(nameof(Mount),BindingFlags.Static|BindingFlags.NonPublic));
            coreRegistration=(IDisposable)register.Invoke(null,new object[] {
                "qqyx3r.nine-swords","九剑",callback,220,(Func<UnitEntityData,bool>)(u=>Warblade.ClassLevel(u?.Descriptor)>0)
            });
            Main.Log?.Log("[NineSwords] QqyxCore page registered.");
        } catch(Exception ex) {
            Main.Log?.Log("[NineSwords] Core page unavailable; keeping independent page: "+ex.Message);
        }
    }
    private static void Mount(object context) {
        int tab=0,start=0;
        string localNotice=null;
        var type=context.GetType();
        var root=(RectTransform)type.GetProperty("Root").GetValue(context);
        var u=(UnitEntityData)type.GetProperty("Unit").GetValue(context);
        var label=type.GetMethod("Label");
        var button=type.GetMethod("Button");
        var p=u.Ensure<WhiteRavenPart>();
        void Label(string text,int x,int y,int width,int height=24,int size=14)=>
            label.Invoke(context,new object[]{text,(float)x,(float)y,(float)width,(float)height,size});
        void Button(string text,int x,int y,int width,Action click)=>
            button.Invoke(context,new object[]{text,(float)x,(float)y,(float)width,26f,click});
        void Draw() {
            foreach(Transform child in root) {child.gameObject.SetActive(false);Destroy(child.gameObject);}
            var caps=WarbladeProgression.At(Warblade.ClassLevel(u.Descriptor));
            Label(Summary(u,p,caps),16,8,585);
            string[] labels={"学习","准备","步法"};
            for(int i=0;i<3;i++) {
                int choice=i;
                Button((tab==i?"● ":"")+labels[i],16+94*i,40,88,()=>{tab=choice;start=0;localNotice=null;Draw();});
            }
            var visible=Visible(p,tab).ToArray();
            if(visible.Length==0)Label("这页暂时没有可显示的武技。",18,92,540);
            foreach(var line in visible.Skip(start).Take(5).Select((m,i)=>(m,i))) {
                var m=line.m;int y=78+60*line.i;
                Label(Title(u,p,m,tab),20,y,420,25,15);
                Label(m.Text,20,y+23,570,34,12);
                string prompt=Prompt(u,p,m,tab);
                if(prompt!=null) Button(prompt,486,y,103,()=>{localNotice=Apply(u,p,m,tab);Draw();});
            }
            if(start>0)Button("上一页",20,386,88,()=>{start-=5;Draw();});
            if(start+5<visible.Length)Button("下一页",115,386,88,()=>{start+=5;Draw();});
            if(localNotice!=null)Label(localNotice,213,386,360);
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
        if(selection!=u.UniqueId){selection=u.UniqueId;notice=null;}
        area=GUILayout.Window(104729,area,_=> {
            var p=u.Ensure<WhiteRavenPart>();
            var caps=WarbladeProgression.At(Warblade.ClassLevel(u.Descriptor));
            GUILayout.Label(Summary(u,p,caps));
            page=GUILayout.Toolbar(page,new[]{"学习","准备","步法"});
            if(!string.IsNullOrEmpty(notice))GUILayout.Label(notice);
            scroll=GUILayout.BeginScrollView(scroll);
            foreach(var m in Visible(p,page)) {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Title(u,p,m,page));
                var prompt=Prompt(u,p,m,page);
                if(prompt!=null && GUILayout.Button(prompt,GUILayout.Width(96)))notice=Apply(u,p,m,page);
                GUILayout.EndHorizontal();
                GUILayout.Label(m.Text);
                GUILayout.Space(5);
            }
            GUILayout.EndScrollView();
            if(GUILayout.Button("关闭"))open=false;
            GUI.DragWindow(new Rect(0,0,10000,22));
        },"九剑",GUILayout.Width(570),GUILayout.Height(470));
    }
    private static IEnumerable<WhiteRavenMove> Visible(WhiteRavenPart p,int tab) => WhiteRaven.Moves
        .Where(m=>tab==0 || p.Knows(m) && m.Stance==(tab==2)).OrderBy(m=>m.Rank).ThenBy(m=>m.Stance);
    private static string Summary(UnitEntityData u,WhiteRavenPart p,(int Known,int Readied,int Stances) caps) =>
        $"军道之剑 · 武道家等级 {Warblade.CurrentInitiatorLevel(u.Descriptor)} · 最高 {Warblade.MaxRank(u.Descriptor)} 环  |  "+
        $"招式 {WhiteRaven.Moves.Count(m=>!m.Stance && p.Knows(m))}/{caps.Known}  准备 {WhiteRaven.Moves.Count(p.Ready)}/{caps.Readied}  步法 {WhiteRaven.Moves.Count(m=>m.Stance && p.Knows(m))}/{caps.Stances}";
    private static string Title(UnitEntityData u,WhiteRavenPart p,WhiteRavenMove m,int tab) =>
        $"{m.Rank} 环 · {m.Name}"+(m.Stance?" [步法]":"")+ (tab==0?
            (p.Knows(m)?" · 已学": m.Prerequisite>0?$" · 前置 {m.Prerequisite} 项白鸦武技":"") :
            tab==2?(WhiteRavenRules.Has(u,m.Buff)?" · 生效中":""):
            !p.Ready(m)?"":p.Spent(m)?" · 已消耗":" · 已准备");
    private static string Prompt(UnitEntityData u,WhiteRavenPart p,WhiteRavenMove m,int tab) {
        if(u.IsInCombat)return null;
                if(tab==0) {
            if(p.Knows(m))return !m.Stance && p.NextReplacementLevel()>0?
                (replacementOwner==u.UniqueId && replacement==m.Key?"取消替换":"替换此招") : null;
            return replacementOwner==u.UniqueId && replacement!=null && !m.Stance?"换成此招":"学习";
        }
        if(tab==1)return p.Ready(m)?"卸下":"准备";
        return WhiteRavenRules.Has(u,m.Buff)?"结束步法":"启用步法";
    }
    private static string Apply(UnitEntityData u,WhiteRavenPart p,WhiteRavenMove m,int tab) {
        if(tab==0 && p.Knows(m) && !m.Stance && p.NextReplacementLevel()>0) {
            bool cancel=replacement==m.Key && replacementOwner==u.UniqueId;
            replacement=cancel?null:m.Key;replacementOwner=u.UniqueId;
            return cancel?null:"请选择替换后的招式。";
        }
        if(tab==0 && !m.Stance && replacement!=null && replacementOwner==u.UniqueId) {
            if(!p.Replace(WhiteRaven.Find(replacement),m))return "无法替换：请检查环阶和先决条件。";
            replacement=null;return null;
        }
        return (tab==0?p.Learn(m):tab==1?p.ToggleReady(m):WhiteRavenRules.Switch(u,m))?null:
            "无法操作：请检查名额、环阶和先决条件。";
    }
}


internal sealed class WhiteRavenCombatEnd : Kingmaker.PubSubSystem.IUnitCombatHandler {
    public void HandleUnitJoinCombat(UnitEntityData unit) { }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(WhiteRaven.Available && unit!=null)WhiteRavenRules.ClearEncounter(unit);
    }
}
