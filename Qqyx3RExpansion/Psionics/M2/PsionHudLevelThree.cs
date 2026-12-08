using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private static bool UsesThirdRankOptions(string id) => PsionL3Choices.EnergyMenu(id)
        || id is PsionL3Choices.Purification or PsionL3Choices.Barrier or PsionL3Choices.Transfer;

    private float DrawThirdRankOptions(PsionLearning.Power p,float y) {
        var owner=unit;
        var box=PsionNativeSkin.Box(content,p.Id+" menu",4,y,Width-45,40);
        PsionNativeSkin.Paint(box,PsionNativeSkin.ButtonBase);
        PsionicCastOptions Selected()=>PsionAugmentMenu.Selection(unit,p.Id);
        void Button(string label,int x,int w,Func<int,int> onClick,Func<int,bool> active) {
            var b=skin.Button(box,label,x,5,w,30,()=> {
                if (!OwnsCurrentPage(owner)) return;
                PsionAugmentMenu.ChooseMenu(unit,pool,p,onClick(Selected().MenuOption));
                Refresh();
            },PsionNativeSkin.Card,13);
            refreshRows.Add(()=>{
                int m=Selected().MenuOption;
                b.interactable=PsionAugmentMenu.CanChooseMenu(unit,pool,p,onClick(m));
                ((Image)b.targetGraphic).color= active(m)?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card;
            });
        }
        if (p.Id==PsionL3Choices.Barrier) {
            Button(L("+4 AC","+4 防御"),10,122,_=>0,m=>m==0);
            Button(L("+5 AC (+4 PP)","+5 防御（另加 4 PP）"),140,183,_=>1,m=>m==1);
            var info=skin.Text(box,"",333,0,196,38,13,PsionNativeSkin.Muted);
            refreshRows.Add(()=> {
                var c=Selected();
                info.text=L($"{1+c.Extra-4*c.MenuOption} rounds · Swift", $"{1+c.Extra-4*c.MenuOption} 轮 · 迅捷");
            });
        } else if (p.Id==PsionL3Choices.Transfer) {
            Button(L("Auto","自动"),8,62,_=>0,m=>m==0);
            Button("-10",77,47,m=>Math.Max(0,m-10),_=>false);
            Button("-1",130,44,m=>Math.Max(0,m-1),_=>false);
            Button("+1",179,44,m=>Math.Min(90,m+1),_=>false);
            Button("+10",228,49,m=>Math.Min(90,m+10),_=>false);
            var info=skin.Text(box,"",284,0,247,38,13,PsionNativeSkin.Muted);
            refreshRows.Add(()=> {
                var c=Selected();
                string amount=c.MenuOption==0 ? L("Auto","自动") : c.MenuOption.ToString();
                info.text=L($"{amount} HP · touch {5+c.Extra} / area {11+c.Extra} PP", $"{amount} HP · 接触 {5+c.Extra}／扩散 {11+c.Extra} PP");
            });
        } else {
            string[] names=p.Id==PsionL3Choices.Purification
                ? new[]{L("Strength","力量"),L("Dexterity","敏捷"),L("Constitution","体质"),L("Intelligence","智力"),L("Wisdom","感知"),L("Charisma","魅力")}
                : new[]{L("Cold","寒冷"),L("Electricity","电击"),L("Fire","火焰"),L("Sonic","音波")};
            int w=516/names.Length;
            for (int j=0;j<names.Length;j++) {int i=j+1;Button(names[j],8+w*j,w-5,_=>i,m=>m==i);}
        }
        return 44;
    }
}
