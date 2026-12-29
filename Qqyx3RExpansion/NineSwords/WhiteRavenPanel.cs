using Kingmaker;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using QqyxCore.UI;
using TMPro;
using UnityEngine;

namespace Qqyx3RExpansion.NineSwords;

internal sealed partial class WhiteRavenPanel : MonoBehaviour {
    private static WhiteRavenPanel instance;
    private static bool open;
    private static Rect area=new(40,140,620,480);
    private static Vector2 scroll;
    private static IDisposable coreRegistration;
    private static bool coreChecked; private static float coreRetryAfter; private static int coreAttempts;
    private static readonly ViewState Fallback=new();
    private sealed class ViewState {
        internal int Tab,Offset,TyrannyOffset;
        internal bool TyrannyList,SwordsageFocusOpen;
        internal MartialTrack Track;
        internal bool CareerSelected;
        internal string Flow, Selected, Replace, Notice, UnitId;
        internal void TabTo(int tab) { Tab=tab; Offset=0; Selected=null; Notice=null; Replace=null; TyrannyList=false;SwordsageFocusOpen=false; }
        internal void FlowTo(string flow) { Flow=flow; Offset=0; Selected=null; Notice=null; TyrannyList=false;SwordsageFocusOpen=false; }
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
        if(!coreChecked && coreAttempts<5 && Time.realtimeSinceStartup>=coreRetryAfter) {
            ++coreAttempts; coreRetryAfter=Time.realtimeSinceStartup+2f;
            try {
                coreRegistration=PanelPages.Register("qqyx3r.nine-swords","九剑",Mount,220,u=>MartialSourceDispatch.HasCareer(u)||MartialGear.HasGear(u));
                coreChecked=true;
                Main.Log?.Log("[NineSwords] QqyxCore page registered.");
            } catch(Exception ex) {Main.Log?.Log("[NineSwords] Core page unavailable: "+ex.Message);}
        }
        try { WhiteRavenResponse.Tick(); }
        catch(Exception ex) {
            Main.Log?.Error("[NineSwords] Reaction queue stopped: "+ex);
            WhiteRavenResponse.Abort();
        }
        var u=Game.Instance?.SelectionCharacter?.SingleSelectedUnit;
        if(Game.Instance?.Player?.PartyAndPets is {} party)
            foreach(var member in party)
                if(member!=u)MartialStanceToggles.Reconcile(member);
        MartialStanceToggles.Reconcile(u);
        if(MartialSourceDispatch.HasCareer(u))u.Ensure<WhiteRavenPart>();
    }

    private static void Mount(PageContext page) => new MartialLedger(page).Open();

    private void OnGUI() {
        if(!WhiteRaven.Available)return;
        WhiteRavenResponse.Draw();
        var u=Game.Instance?.SelectionCharacter?.SingleSelectedUnit;
        if(!WhiteRavenResponse.Active) MartialGear.DrawWindow(u);
        if(coreRegistration!=null || WhiteRavenResponse.Active)return;
        if(!MartialSourceDispatch.HasCareer(u)) {
            if(MartialGear.HasGear(u) && GUI.Button(new Rect(18,113,84,26),"武术奇物"))MartialGear.TogglePanel(u);
            return;
        }
        if(GUI.Button(new Rect(18,113,75,26),"九剑"))open=!open;
        if(!open)return;
        var v=Fallback;
        if(v.UnitId!=u.UniqueId){v.UnitId=u.UniqueId;v.TabTo(0);v.CareerSelected=false;v.Flow=null;v.Replace=null;}
        area=GUILayout.Window(104729,area,_=>{
            var part=u.Ensure<WhiteRavenPart>();
            var tracks=Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>().Where(t=>MartialSourceDispatch.ClassLevel(u,t)>0).ToArray();
            if(tracks.Length==0)return;
            if(!tracks.Contains(v.Track)){v.Track=tracks[0];v.CareerSelected=false;v.FlowTo(null);}
            int tab=GUILayout.Toolbar(v.Tab,new[]{"学习","准备","步法"});
            if(tab!=v.Tab)v.TabTo(tab);
            if(tab==1 && MartialGear.HasGear(u) && GUILayout.Button("武术奇物"))MartialGear.TogglePanel(u);
            int trackIndex=GUILayout.Toolbar(v.CareerSelected || tab!=0?Array.IndexOf(tracks,v.Track):-1,tracks.Select(MartialClasses.Name).ToArray());
            if(trackIndex>=0 && (!v.CareerSelected || v.Track!=tracks[trackIndex])) {
                v.Track=tracks[trackIndex];v.CareerSelected=true;v.Replace=null;v.FlowTo(null);
            }
            if(tab==0 && !v.CareerSelected) {
                GUILayout.Label("选择此次学习所属的武道家职业。");
            } else if(v.Track!=MartialTrack.Warblade) {
                var surface=GUILayoutUtility.GetRect(610,395);
                int x0=(int)surface.x, y0=(int)surface.y-42;
                void Label(string text,int x,int y,int width,int size) => GUI.Label(new Rect(x0+x,y0+y,width,24),text);
                void Detail(string text,int x,int y,int width,int height) => GUI.Label(new Rect(x0+x,y0+y,width,height),text,new GUIStyle(GUI.skin.label){wordWrap=true});
                void Button(string text,int x,int y,int width,Action onClick) {if(GUI.Button(new Rect(x0+x,y0+y,width,26),text))onClick();}
                DrawExtra(u,part,v,Label,Detail,Button,()=>{},(move,x,y)=> {
                    if(move?.Icon!=null)GUI.DrawTexture(new Rect(x0+x,y0+y,24,24),move.Icon.texture,ScaleMode.ScaleToFit,true);
                });
            } else {
                GUILayout.Label(Summary(u,part));
                if(tab==0){
                    GUILayout.BeginHorizontal();
                    if(GUILayout.Button("← 职业")){v.CareerSelected=false;v.FlowTo(null);}
                    foreach(var f in NineSwordsIndex.Flows.Where(f=>NineSwordsIndex.HasFlow(v.Track,f.Id)))
                        if(GUILayout.Button(f.Title))v.FlowTo(f.Id);
                    GUILayout.EndHorizontal();
                    if(v.Flow!=null)GUILayout.Label(PreferredWeaponsLabel(v.Flow));
                }
                scroll=GUILayout.BeginScrollView(scroll);
                foreach(var r in Rows(v,part)) {
                    GUILayout.BeginHorizontal();
                    if(r.Live?.Icon!=null)GUILayout.Label(r.Live.Icon.texture,GUILayout.Width(24),GUILayout.Height(24));
                    if(GUILayout.Button($"{r.Entry.Rank} 环 · {r.Entry.Name} · {Status(u,part,r,tab,v.Replace)}"))v.Selected=r.Entry.Name;
                    GUILayout.EndHorizontal();
                    if(v.Selected!=r.Entry.Name)continue;
                    GUILayout.Label($"{r.Entry.Type} · {r.Entry.Action}　{r.Live?.Text??r.Entry.Detail}");
                    if(Verb(u,part,v,r) is {} verb && GUILayout.Button(verb))Apply(u,part,v,r);
                    if(tab==1 && u.IsInCombat && r.Live is {} quick && part.Spent(quick) && part.HasRecoveryFeat(MartialRecoveryFeats.Quick) && GUILayout.Button(part.SelectedQuick(MartialTrack.Warblade,quick.Key)?"已选快速恢复":"设为快速恢复"))part.PickQuick(MartialTrack.Warblade,quick.Key);
                    if(v.Notice!=null)GUILayout.Label(v.Notice);
                }
                GUILayout.EndScrollView();
            }
            if(GUILayout.Button("关闭"))open=false;
            GUI.DragWindow(new Rect(0,0,10000,22));
        },"九剑",GUILayout.Width(620),GUILayout.Height(480));
    }

    private static void DrawExtra(UnitEntityData unit,WhiteRavenPart part,ViewState view,
        Action<string,int,int,int,int> label, Action<string,int,int,int,int> detail, Action<string,int,int,int,Action> button,Action redraw,Action<WhiteRavenMove,int,int> paintIcon) {
        var track=view.Track;
        var state=part.State(track);
        int il=MartialSourceDispatch.Initiator(unit,track);
        var cap=part.EffectiveCaps(track);
        int stances=WhiteRaven.Moves.Count(m=>m.Stance && state.Known.Contains(m.Key));
        int maxRank=InitiatorLevelRules.HighestManeuverRank(il);
        label($"\u6b66\u9053\u5bb6\u7b49\u7ea7 {il} \u00b7 \u6700\u9ad8 {maxRank} \u73af  |  \u5df2\u5b66\u62db\u5f0f {state.Known.Count-stances}/{cap.Known}  \u51c6\u5907 {state.Readied.Count}/{cap.Readied}  \u6b65\u6cd5 {stances}/{cap.Stances}",20,45,605,14);
        if(view.Tab==1 && track==MartialTrack.Crusader) {
            label($"延伤 {CrusaderResolve.Pending(unit)}／{CrusaderResolve.Capacity(unit)}",20,70,176,13);
            bool debtFirst=CrusaderResolve.HealDebtFirst(unit);
            if(!unit.IsInCombat)
                button(debtFirst?"治疗：延伤优先":"治疗：生命优先",184,63,138,()=>{CrusaderResolve.SetHealDebtFirst(unit,!debtFirst);redraw();});
            else {
                label(debtFirst?"治疗：延伤优先":"治疗：生命优先",184,70,145,13);
                button("刷新",324,63,64,redraw);
            }
            if(state.Readied.Count<cap.Readied)label("未备满，牌堆将更快重洗。",404,70,200,13);
        }
        if(view.Tab==0 && track==MartialTrack.Swordsage && SwordsageClassFeatures.FocusKinds.Any(f=>SwordsageClassFeatures.Limit(unit,f.Kind)>0)) {
            if(view.SwordsageFocusOpen) {
                button("← 返回武技",20,70,106,()=>{view.SwordsageFocusOpen=false;redraw();});
                label("贤者之剑 · 流派专精",143,70,450,17);
                var available=SwordsageClassFeatures.EligibleFlows(unit).ToArray();
                for(int i=0;i<SwordsageClassFeatures.FocusKinds.Length;i++) {
                    var (kind,title)=SwordsageClassFeatures.FocusKinds[i];int limit=SwordsageClassFeatures.Limit(unit,kind);
                    int y=116+i*87;
                    var picked=SwordsageClassFeatures.Choices(unit,kind).ToArray();
                    string active=picked.Length==0?"未选择":string.Join("、",picked.Select(SwordsageClassFeatures.FlowName));
                    label($"{title} · {(limit==0?"尚未获得":active+"  "+picked.Length+"/"+limit)}",20,y,590,14);
                    if(limit<=picked.Length || unit.IsInCombat)continue;
                    var options=available.Except(picked).ToArray();
                    if(options.Length==0)label("先习得该派的一项贤者之剑招式。",20,y+31,570,13);
                    for(int j=0;j<options.Length;j++){
                        string flow=options[j];
                        button(SwordsageClassFeatures.FlowName(flow),20+98*j,y+30,94,()=>{SwordsageClassFeatures.Pick(unit,kind,flow);redraw();});
                    }
                }
                return;
            }
            button("流派专精",128,62,100,()=>{view.SwordsageFocusOpen=true;redraw();});
        }
        if(view.Tab==2 && view.TyrannyList && track==MartialTrack.Crusader && state.Known.Contains("devotedTyranny")) {
            button("← 返回步法",20,74,106,()=>{view.TyrannyList=false;redraw();});
            label("暴政光环 · 自愿名单",143,73,452,16);
            label("默认无人同意。自愿队友在范围内支付生命，被扣血后你才获得治疗。",20,105,600,13);
            var friends=DevotedSpiritContent.Team(unit).Where(x=>x!=unit && x.IsDirectlyControllable && !x.IsPet && !x.IsSummoned()).ToArray();
            const int pageSize=6;
            view.TyrannyOffset=Math.Max(0,Math.Min(view.TyrannyOffset,Math.Max(0,(friends.Length-1)/pageSize*pageSize)));
            if(friends.Length==0)label("当前没有可加入的队友。",20,141,595,13);
            for(int i=0;i<pageSize && view.TyrannyOffset+i<friends.Length;i++){
                var friend=friends[view.TyrannyOffset+i];
                bool on=DevotedSpiritRemaining.TyrannyOffered(unit,friend);
                int y=141+i*29;
                label(friend.CharacterName,20,y,351,14);
                button(on?"已同意":"未同意",391,y,120,()=>{DevotedSpiritRemaining.ToggleTyrannyOffer(unit,friend);redraw();});
            }
            if(view.TyrannyOffset>0)button("上一页",20,330,85,()=>{view.TyrannyOffset-=pageSize;redraw();});
            if(view.TyrannyOffset+pageSize<friends.Length)button("下一页",115,330,85,()=>{view.TyrannyOffset+=pageSize;redraw();});
            return;
        }
        if(view.Tab==0) {
            button("← 选职业",20,70,95,()=>{view.CareerSelected=false;view.FlowTo(null);redraw();});
            var flows=NineSwordsIndex.Flows.Where(f=>NineSwordsIndex.HasFlow(track,f.Id)).ToArray();
            for(int i=0;i<flows.Length;i++) {
                var flow=flows[i];
                button((view.Flow==flow.Id?"● ":"")+flow.Title,20+i*99,93,94,()=>{view.FlowTo(flow.Id);redraw();});
            }
            if(view.Flow==null){label("选择要查看的流派。",20,120,580,13);return;}
        }
        if(view.Tab==0)label(PreferredWeaponsLabel(view.Flow),20,119,600,13);
        var rows=ExtraRows(part,view);
        int page=view.Tab==0?4:5;
        view.Offset=Math.Max(0,Math.Min(view.Offset,(Math.Max(0,rows.Length-1)/page)*page));
        for(int i=0;i<page && view.Offset+i<rows.Length;i++) {
            var row=rows[view.Offset+i];var move=row.Live;int y=(view.Tab==0?147:85)+i*27;
            string badge=ExtraBadge(unit,part,view,row,maxRank,stances,cap);
            paintIcon?.Invoke(move,20,y+1);
            button((view.Selected==row.Entry.Name?"▶ ":"")+$"{row.Entry.Rank} 环 · {row.Entry.Name}",50,y,206,()=>{view.Selected=row.Entry.Name;view.Notice=null;redraw();});
            label(row.Entry.Type+" · "+row.Entry.Action,263,y,135,13);
            label(badge,413,y,196,13);
        }
        if(view.Offset>0) button("<",20,270,45,()=>{view.Offset-=page;redraw();});
        if(view.Offset+page<rows.Length) button(">",75,270,45,()=>{view.Offset+=page;redraw();});
        var selection=rows.FirstOrDefault(r=>r.Entry.Name==view.Selected);
        if(selection==null){label("点一项查看完整描述、环阶与先决条件。",20,296,590,13);return;}
        var e=selection.Entry;
        label($"{e.Name}  ·  {e.Rank} 环  ·  {e.Type}  ·  {e.Action}",20,289,594,16);
        string req=selection.Live is { Prerequisite: >0 } liveMove?$"前置：{liveMove.Prerequisite} 项同流派武技。":"";
        detail(req+e.Detail,20,316,594,selection.Live==null?103:56);
        ExtraActions(unit,part,view,selection,label,button,redraw);
        if(view.Notice!=null)label(view.Notice,145,376,445,13);
    }
    // Share availability and commands between the native page and the small compatibility overlay.
    private static Row[] ExtraRows(WhiteRavenPart part,ViewState view) {
        var track=view.Track;var state=part.State(track);
        var live=WhiteRaven.Moves.Where(m=>m.Supports(track) && NineSwordsIndex.HasFlow(track,m.Flow) && (view.Tab==0
            ? NineSwordsIndex.Canonical(m.Flow)==view.Flow
            : state.Known.Contains(m.Key) && m.Stance==(view.Tab==2))).ToArray();
        var entries=live.Select(m=>new Row(new NineSwordsIndex.Entry(
            m.Flow,m.Name,m.Rank,m.Stance?"\u6b65\u6cd5":"\u62db\u5f0f",
            ActionLabel(m,track),"",m.Text),m));
        if(view.Tab==0)entries=entries.Concat(NineSwordsIndex.All
            .Where(e=>NineSwordsIndex.Canonical(e.Flow)==view.Flow && !live.Any(m=>m.Name==e.Name)).Select(e=>new Row(e,null)));
        return entries.OrderBy(r=>r.Entry.Rank).ThenBy(r=>r.Entry.Name).ToArray();
    }

    private static string ExtraBadge(UnitEntityData unit,WhiteRavenPart part,ViewState view,Row row,int maxRank,int stances,(int Known,int Readied,int Stances) cap) {
        var track=view.Track;var state=part.State(track);var move=row.Live;
            string badge;
            if(move==null)badge=row.Entry.Status;
            else if(view.Tab==2)badge=WhiteRavenRules.Has(unit,move.Buff)
                ?part.StanceSource(move.Key)==track?"生效中":"生效中 · 其他职业":"未启用";
            else if(state.Spent.Contains(move.Key))badge="已消耗";
            else if(state.Readied.Contains(move.Key))badge=unit.IsInCombat && track==MartialTrack.Crusader && !state.IsGranted(move.Key)?"未授予":unit.IsInCombat && track==MartialTrack.Crusader?"已授予":"已准备";
            else if(state.Known.Contains(move.Key))badge="\u5df2\u5b66\u4e60";
            else if(view.Tab==0 && view.Replace!=null)badge=part.CanReplaceFor(track,WhiteRaven.Find(view.Replace),move)?"可换入":"不可换入";
            else if(!NineSwordsContent.LearningAllowed(unit,move.Key))badge="不满足阵营等要求";
            else if(move.Rank>maxRank)badge="\u73af\u9636\u4e0d\u8db3";
            else if(move.Stance && stances==0 && move.Rank>1)badge="\u9996\u4e2a\u6b65\u6cd5\u9650 1 \u73af";
            else if(move.Stance?stances>=cap.Stances:state.Known.Count-stances>=cap.Known)badge="\u5df2\u8fbe\u6570\u91cf\u4e0a\u9650";
            else if(!part.HasExtraPrerequisites(move))badge="\u524d\u7f6e\u4e0d\u8db3";
            else badge="\u53ef\u5b66\u4e60";
        return badge;
    }

    private static void ExtraActions(UnitEntityData unit,WhiteRavenPart part,ViewState view,Row selection,
        Action<string,int,int,int,int> label, Action<string,int,int,int,Action> button, Action redraw) {
        var track=view.Track;var state=part.State(track);
        var selected=selection.Live;
        if(selected==null)return;
        if(!unit.IsInCombat && view.Tab==0) {
            if(state.Known.Contains(selected.Key) && !selected.Stance && part.ReplacementSlot(track)>0)
                button(view.Replace==selected.Key?"取消替换":"替换此招",20,376,100,()=>{
                    view.Replace=view.Replace==selected.Key?null:selected.Key;
                    view.Notice=view.Replace==null?null:"请选择要换入的招式，可切换流派。";redraw();});
            else if(view.Replace is {} previous) {
                if(part.CanReplaceFor(track,WhiteRaven.Find(previous),selected))button("换成此招",20,376,100,()=>{
                    if(part.ReplaceFor(track,WhiteRaven.Find(previous),selected)){view.Replace=null;view.Notice=null;}
                    else view.Notice="无法替换，请检查环阶、前置与换招名额。";redraw();});
            } else if(!state.Known.Contains(selected.Key) && NineSwordsContent.LearningAllowed(unit,selected.Key))
                button("\u5b66\u4e60",20,376,100,()=>{
                    view.Notice=part.LearnExtra(track,selected)?null:"\u672a\u6ee1\u8db3\u73af\u9636\u3001\u524d\u7f6e\u6216\u6570\u91cf\u9650\u5236";redraw();});
        }
        if(!unit.IsInCombat && view.Tab==1) button(state.Readied.Contains(selected.Key)?"\u79fb\u9664":"\u51c6\u5907",20,376,100,()=>{
            view.Notice=part.ToggleReadyExtra(track,selected)?null:"\u51c6\u5907\u6570\u5df2\u6ee1";redraw();});
        if(unit.IsInCombat && view.Tab==1 && track==MartialTrack.Swordsage && state.Spent.Contains(selected.Key))
            button(state.RecoveryChoice==selected.Key?"\u5df2\u9009":"\u9009\u62e9\u6062\u590d",20,376,100,()=>{state.RecoveryChoice=selected.Key;redraw();});
        if(unit.IsInCombat && view.Tab==1 && state.Spent.Contains(selected.Key) && part.HasRecoveryFeat(MartialRecoveryFeats.Quick)) button(part.SelectedQuick(track,selected.Key)?"已选快速恢复":"设为快速恢复",125,376,110,()=>{part.PickQuick(track,selected.Key);redraw();});
        if(view.Tab==2 && track==MartialTrack.Crusader && selected.Key==DevotedSpiritContent.Spirit) {
            var eligible=DevotedSpiritContent.Team(unit)
                .OrderBy(x=>x!=unit).ThenBy(x=>x.UniqueId,StringComparer.Ordinal).ToArray();
            var current=eligible.FirstOrDefault(x=>x.UniqueId==state.SpiritHealTarget);
            string preference=state.SpiritHealTarget==null?"\u81ea\u52a8":current?.CharacterName ?? "\u76ee\u6807\u4e0d\u53ef\u7528";
            button("\u6cbb\u7597\u76ee\u6807: "+preference,20,376,235,()=>{
                int idx=Array.IndexOf(eligible,current);
                state.SpiritHealTarget=idx+1<eligible.Length?eligible[idx+1].UniqueId:null;
                redraw();
            });
        }
        if(view.Tab==2 && track==MartialTrack.Crusader && selected.Key=="devotedTyranny")
            button("自愿名单",20,376,120,()=>{view.TyrannyOffset=0;view.TyrannyList=true;redraw();});
        if(track==MartialTrack.Crusader && view.Tab!=2 && selected.Key=="devotedGreaterSurge" && state.Known.Contains(selected.Key)) {
            int cost=DevotedSpiritRemaining.SurgeCost(unit);
            int max=DevotedSpiritRemaining.SurgeMaxCost(unit);
            label($"体质伤害代价：{cost}／{max}（每点命中 +1、附伤 +2d8，不降至 0）",20,413,480,13);
            var turn=Game.Instance?.TurnBasedCombatController?.CurrentTurn;
            if(!unit.IsInCombat || unit.IsDirectlyControllable && turn?.Rider==unit && turn.CanEndTurn()) {
                if(cost>0)button("−",499,412,45,()=>{DevotedSpiritRemaining.SetSurgeCost(unit,cost-1);redraw();});
                if(cost<max)button("+",553,412,45,()=>{DevotedSpiritRemaining.SetSurgeCost(unit,cost+1);redraw();});
            }
        }
    }
    private static string ActionLabel(WhiteRavenMove m,MartialTrack track) =>
        m.Stance?"迅捷":m.AutoTriggered?"自由／自动":m.Reactive?"直觉／自动":
        m.For(track)?.IsFullRoundAction==true?"整轮":m.For(track)?.ActionType.ToString() switch {
            "Move"=>"移动","Swift"=>"迅捷","Free"=>"自由",_=>"标准"
        };
    private static string PreferredWeaponsLabel(string flow) {
        var categories=DisciplineWeapons.Categories(flow);
        var names=BlueprintRoot.Instance?.LocalizedTexts?.WeaponCategories;
        var localized=categories.Select(category=>names?.GetText(category) is { Length: >0 } name ? name : category.ToString());
        return "偏好武器（非出招条件）："+string.Join("、",localized);
    }

    private static IEnumerable<Row> Rows(ViewState state,WhiteRavenPart part) {
        var live=WhiteRaven.Moves.Where(m=>m.Supports(MartialTrack.Warblade) && NineSwordsIndex.HasFlow(MartialTrack.Warblade,m.Flow) && (state.Tab==0
            ? NineSwordsIndex.Canonical(m.Flow)==state.Flow
            : part.Knows(m) && m.Stance==(state.Tab==2))).ToArray();
        var index=NineSwordsIndex.All.Where(x=>NineSwordsIndex.Canonical(x.Flow)==state.Flow).ToArray();
        var rows=live.Select(m=>new Row(index.FirstOrDefault(x=>x.Name==m.Name)??new NineSwordsIndex.Entry(
            m.Flow,m.Name,m.Rank,m.Stance?"步法":"招式",ActionLabel(m,MartialTrack.Warblade),"",m.Text),m));
        if(state.Tab==0)rows=rows.Concat(index.Where(e=>!live.Any(m=>m.Name==e.Name)).Select(e=>new Row(e,null)));
        return rows.OrderBy(x=>x.Entry.Rank).ThenBy(x=>x.Entry.Type=="步法").ThenBy(x=>x.Entry.Name,StringComparer.Ordinal);
    }

    private static string Summary(UnitEntityData u,WhiteRavenPart p) {
        var caps=p.EffectiveCaps(MartialTrack.Warblade);
        return $"军道之剑 · 武道家等级 {Warblade.CurrentInitiatorLevel(u.Descriptor)} · 最高 {Warblade.MaxRank(u.Descriptor)} 环  |  "+
            $"招式 {WhiteRaven.Moves.Count(m=>!m.Stance && p.Knows(m))}/{caps.Known}  准备 {WhiteRaven.Moves.Count(p.Ready)}/{caps.Readied}  步法 {WhiteRaven.Moves.Count(m=>m.Stance && p.Knows(m))}/{caps.Stances}";
    }
    private static string Status(UnitEntityData u,WhiteRavenPart p,Row row,int tab,string replacing=null) {
        if(row.Live is not {} m)return row.Entry.Status;
        if(tab==2)return WhiteRavenRules.Has(u,m.Buff)?p.StanceSource(m.Key)==MartialTrack.Warblade?"生效中":"生效中 · 其他职业":"未启用";
        if(tab==1)return !p.Ready(m)?"未准备":p.Spent(m)?"已消耗":m.Toggle && p.Enabled(m.Key)?"已准备 · 开":"已准备";
        if(p.Knows(m))return "已学";
        if(!NineSwordsContent.LearningAllowed(u,m.Key))return "不满足阵营等要求";
        if(Warblade.MaxRank(u.Descriptor)<m.Rank)return "未达环阶";
        if(!p.HasExtraPrerequisites(m,replacing==null?null:new MartialMoveSource(MartialTrack.Warblade,replacing)))
            return "缺少流派前置";
        if(m.Stance && !InStanceLearningSlot(u,m))return "首个步法限 1 环";
        var cap=p.EffectiveCaps(MartialTrack.Warblade);
        return WhiteRaven.Moves.Count(x=>x.Stance==m.Stance && p.Knows(x))>=(m.Stance?cap.Stances:cap.Known)
            ?"暂无名额":"可学习";
    }
    private static string Verb(UnitEntityData u,WhiteRavenPart p,ViewState view,Row row) {
        if(u.IsInCombat || row.Live is not {} m)return null;
        if(view.Tab==1)return p.Ready(m)?"卸下":"准备";
        if(view.Tab==2)return null;
        if(p.Knows(m))return !m.Stance && p.NextReplacementLevel()>0?
            (view.Replace==m.Key?"取消替换":"替换此招"):null;
        string reason=Status(u,p,row,0,view.Replace);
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
        if(v.Tab==2)return;
        v.Notice=(v.Tab==0?p.Learn(m):p.ToggleReady(m))
            ?null:"无法操作：请检查名额、环阶和先决条件。";
    }
}

internal sealed class WhiteRavenCombatEnd : IUnitCombatHandler {
    public void HandleUnitJoinCombat(UnitEntityData unit) { }
    public void HandleUnitLeaveCombat(UnitEntityData unit) {
        if(WhiteRaven.Available && unit!=null)WhiteRavenRules.ClearEncounter(unit);
    }
}
