using HarmonyLib;
using Kingmaker.Localization;
using Kingmaker.Localization.Shared;
using Kingmaker.UI.MVVM._VM.Tooltip.Utils;
using Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.MemorizingPanel;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Owlcat.Runtime.UI.Controls.Other;
using TMPro;
using UniRx;
using UnityEngine;
using UnityEngine.UI;
using static Qqyx3RExpansion.Illumian.IllumianSlotLedger;

namespace Qqyx3RExpansion.Illumian;
[HarmonyPatch(typeof(SpellbookMemorizeSlotPCView),"BindViewImplementation")]
static class IllumianSlotBinding {
    static void Postfix(SpellbookMemorizeSlotPCView __instance){
        var anchor=__instance.gameObject.GetComponent<IllumianSlotPage>();var b=__instance.MechanicSlot?.m_Spellbook;
        if(b==null||Mode(b.Owner.Unit)==0){if(anchor!=null)anchor.Clear();return;}
        anchor??=__instance.gameObject.AddComponent<IllumianSlotPage>();anchor.Bind(__instance);
    }
}
[HarmonyPatch(typeof(TooltipHandler),"RightClickAction")]
static class IllumianSlotNativeDetails {
    // The native persistent info window is a separate subscription on the same button.
    // Suppress only that slot's native right click when our menu is actually offered.
    // Shift+right click retains the original details, as do all other spells/slots.
    static bool Prefix(MonoBehaviour ___m_Component,ref bool ___m_Show){
        if(___m_Component is not SpellbookMemorizeSlotPCView view||
           !IllumianSlotPage.ShouldOpen(view))return true;
        if(___m_Show){___m_Show=false;TooltipHelper.HideTooltip();}
        return false;
    }
}
public sealed class IllumianSlotPage:MonoBehaviour {
    SpellbookMemorizeSlotPCView view;IDisposable click;Text badge;
    static IllumianSlotPage current; GameObject overlay; RectTransform body;
    TMP_FontAsset font; int row; BlueprintAbility variant; string note;
    static bool Z=>LocalizationManager.CurrentLocale==Locale.zhCN;
    static string T(string en,string zh)=>Z?zh:en;
    void Close(){if(current==this)current=null;if(overlay!=null){overlay.SetActive(false);Destroy(overlay);}overlay=null;}
    internal void Clear(){click?.Dispose();click=null;Close();view=null;if(badge!=null)badge.text="";}
    void OnDestroy()=>Clear();
    void OnDisable()=>Close();
    internal void Bind(SpellbookMemorizeSlotPCView v){
        Clear();view=v;click=v.m_Button.OnRightClickAsObservable().Subscribe(_=>Open());
        if(badge==null){
            var go=new GameObject("IllumianReservation",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
            go.transform.SetParent(v.transform,false);var rt=(RectTransform)go.transform;rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=rt.offsetMax=Vector2.zero;
            badge=go.GetComponent<Text>();badge.font=Resources.GetBuiltinResource<Font>("Arial.ttf");badge.fontSize=17;badge.fontStyle=FontStyle.Bold;
            badge.alignment=TextAnchor.UpperRight;badge.color=new Color(1,.88f,.38f);badge.raycastTarget=false;
        } Refresh();
    }
    void Refresh(){var s=view?.MechanicSlot;var b=s?.m_Spellbook;if(b==null||badge==null)return;
        badge.text=IsLocked(b,s)?(s.Available?"◆":"◇"):b.Owner.Unit.Get<IllumianSlots>()?.Plan.ContainsKey(Key(b,s))==true?"◈":"";}
    static RectTransform Node(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);return rt;}
    static void Fill(RectTransform r,float pad=0){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(pad,pad);r.offsetMax=new Vector2(-pad,-pad);}
    static void Tint(RectTransform r,Color c){r.gameObject.AddComponent<Image>().color=c;}
    void TextAt(RectTransform parent,string cap,int size,Color color){var r=Node("Text",parent);Fill(r,3);var t=r.gameObject.AddComponent<TextMeshProUGUI>();
        if(font!=null)t.font=font;t.text=cap;t.color=color;t.fontSize=size;t.enableWordWrapping=true;t.alignment=TextAlignmentOptions.MidlineLeft;t.raycastTarget=false;}
    void Row(string id,string cap,Action act=null){
        var r=Node(id,body);r.anchorMin=new Vector2(0,1);r.anchorMax=Vector2.one;r.pivot=new Vector2(.5f,1);r.anchoredPosition=new Vector2(0,-row++*42);
        r.sizeDelta=new Vector2(0,39);body.sizeDelta=new Vector2(0,Mathf.Max(215,row*42));
        if(act!=null){Tint(r,new Color(.24f,.20f,.16f,.98f));var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<Image>();b.onClick.AddListener(()=>act());}
        TextAt(r,cap,17,act==null?new Color(.85f,.80f,.68f):Color.white);
    }
    internal static bool ShouldOpen(SpellbookMemorizeSlotPCView view){
        if(view==null||!view.isActiveAndEnabled||view.GetComponent<IllumianSlotPage>() is not {} a||
           a.view!=view||view.GetComponentInParent<Canvas>()==null||
           Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))return false;
        var s=view.MechanicSlot;var b=s?.m_Spellbook;if(b==null)return false;
        int m=Mode(b.Owner.Unit);
        if(s.SpellShell!=null)return (m==6||m==14)&&SlotWords.SourceOK(b,s);
        return (m==6||m==8||m==11)&&(IsLocked(b,s)||CanPlan(b,s,m));
    }
    void Open(){if(!ShouldOpen(view))return;current?.Close();variant=null;note=null;Show();}
    void Show(){
        Close();var s=view?.MechanicSlot;var b=s?.m_Spellbook;var canvas=view?.GetComponentInParent<Canvas>()?.rootCanvas;
        if(b==null||canvas==null||Mode(b.Owner.Unit)==0)return;
        current=this;row=0;
        font=canvas.GetComponentsInChildren<TMP_Text>(false).FirstOrDefault(t=>t.font!=null)?.font;
        var full=Node("IllumianSlotContextMenu",canvas.transform);overlay=full.gameObject;Fill(full);Tint(full,new Color(0,0,0,.44f));var bg=full.gameObject.AddComponent<Button>();bg.targetGraphic=full.GetComponent<Image>();bg.onClick.AddListener(Close);
        var frame=Node("Panel",full);frame.anchorMin=frame.anchorMax=new Vector2(.5f,.5f);frame.sizeDelta=new Vector2(430,335);Tint(frame,new Color(.1f,.084f,.07f,.99f));
        var head=Node("Heading",frame);head.anchorMin=new Vector2(0,1);head.anchorMax=Vector2.one;head.pivot=new Vector2(.5f,1);head.anchoredPosition=new Vector2(0,-9);head.sizeDelta=new Vector2(-26,48);
        TextAt(head,T("Power Sigils · ","安徽人（徽民）符文 · ")+b.Blueprint.DisplayName+" · "+T("Level ","环阶 ")+s.SpellLevel+" #"+(s.Index+1),20,new Color(1,.83f,.51f));
        var pane=Node("Choices",frame);pane.anchorMin=new Vector2(0,0);pane.anchorMax=Vector2.one;pane.offsetMin=new Vector2(13,58);pane.offsetMax=new Vector2(-13,-61);
        pane.gameObject.AddComponent<RectMask2D>();var sv=pane.gameObject.AddComponent<ScrollRect>();sv.viewport=pane;sv.horizontal=false;sv.vertical=true;sv.scrollSensitivity=22;
        body=Node("List",pane);body.anchorMin=new Vector2(0,1);body.anchorMax=Vector2.one;body.pivot=new Vector2(.5f,1);body.sizeDelta=new Vector2(0,215);sv.content=body;
        var back=Node("Close",frame);back.anchorMin=new Vector2(0,0);back.anchorMax=new Vector2(1,0);back.pivot=new Vector2(.5f,0);back.anchoredPosition=new Vector2(0,10);back.sizeDelta=new Vector2(-26,39);
        Tint(back,new Color(.24f,.19f,.15f));var close=back.gameObject.AddComponent<Button>();close.targetGraphic=back.GetComponent<Image>();close.onClick.AddListener(Close);TextAt(back,T("Close","关闭"),17,Color.white);
        int m=Mode(b.Owner.Unit);
        if(s.SpellShell==null){bool planned=b.Owner.Unit.Get<IllumianSlots>()?.Plan.ContainsKey(Key(b,s))==true;
            if(IsLocked(b,s))Row("Lock",s.Available?T("Reserved until preparation","已锁定，直到下次准备。"):T("Expended until preparation","已使用，锁定至下次准备。"));
            if(m==6||m==8||m==11){
                if(CanPlan(b,s,m))Row("Plan",planned?T("Cancel next reservation","取消下次预留"):T("Reserve after next rest","下次休息时预留"),()=>{Toggle(b,s);Refresh();Show();});
                else Row("Ineligible",T("Not eligible for another reservation.","当前不满足战斗外预留的环阶或数量条件。"));
            }
        }else if((m==6||m==14)&&SlotWords.SourceOK(b,s)){
            var a=s.SpellShell;Row("Source",a.Name+" · "+T("choose payment (Shift+right-click: native details)","选择支付来源（Shift+右键：原版详情）"));
            if(m==14)Row("Count",T("Daily uses: ","今日剩余次数：")+(2-(b.Owner.Unit.Get<IllumianSlots>()?.Used??0)));
            if(a.Blueprint.HasVariants&&variant==null){foreach(var v in a.AbilityVariants.Variants.Where(v=>v!=null&&!v.HasVariants))Row("Variant."+v.AssetGuid,v.Name,()=>{variant=v;Show();});}
            else{
                var opts=SlotWords.Payers(b.Owner.Unit,s.SpellLevel,m).ToArray();
                if(opts.Length==0)Row("NoPayment",T("No eligible same-level slot.","没有合格的同环法术位。"));
                foreach(var pair in opts){var p=pair.Item1;var dest=pair.Item2;
                    Row("Pay."+Book(p)+"."+(dest==null?"Pool":dest.Index.ToString()),p.Blueprint.DisplayName+" · "+(dest==null?
                        T("pool ×","自发余量 ×")+p.GetSpontaneousSlots(s.SpellLevel):"#"+(dest.Index+1)),()=>{
                        if(SlotWords.Launch(b,s,p,dest,variant))Close();else{note=T("Source or payment no longer available.","来源法术或支付格已不可用。");Show();}
                    });
                }
            }
        }else Row("None",T("No word action for this slot.","此法术位没有可用的符文操作。"));
        if(note!=null)Row("Note",note);sv.verticalNormalizedPosition=1;
    }
}