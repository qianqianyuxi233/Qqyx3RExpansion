using TMPro;
using UnityEngine.UI;

namespace Qqyx3RExpansion.Psionics;

internal sealed partial class PsionHud {
    private void UpdateRankOneCost(PsionLearning.Power power, TextMeshProUGUI caption, string baseLine, int extra) {
        int total = power.Cost + extra;
        int budget = PsionAugmentMenu.Budget(unit, pool,power.Id);
        string warning = total > budget ? L(" · Unavailable", " · PP/ML 不足") : "";
        if (PsionLevelOneChoices.UsesTiming(power.Id)) {
            int swift = total + PsionLevelOneChoices.SwiftSurcharge;
            warning = swift > budget ? L(" (unavailable)", "（不足）") : "";
            caption.text = L($"Base {power.Cost} PP  ·  Std {total}  ·  Swift {swift}{warning}",
                $"基础 {power.Cost} PP · 标准 {total} · 迅捷 {swift}{warning}");
        } else if (power.Id == PsionLevelOneChoices.Construct) {
            int tier = 1 + extra / 2;
            caption.text = L($"{total} PP  ·  Tier {tier}/9{warning}", $"{total} PP · 构装体 {tier}/9 级{warning}");
        } else caption.text = baseLine + L($"  ·  Total {total} PP", $"  ·  总计 {total} PP") + warning;
    }

    private float DrawRankOneOptions(PsionLearning.Power power, float y) {
        if (power.Id == PsionLevelOneChoices.Construct) return DrawConstructOptions(power, y);
        var box = PsionNativeSkin.Box(content, power.Id + " options", 4, y, Width - 45, 38);
        PsionNativeSkin.Paint(box, PsionNativeSkin.ButtonBase);
        void Option(string label, int x, int w, Func<int,int> compute, Func<int,bool> active,
            string tooltip = null) {
            var button = skin.Button(box, label, x, 5, w, 28, () => {
                if (InPlay(Kingmaker.Game.Instance)) {
                    var prior = PsionAugmentMenu.Selection(unit, power.Id).MenuOption;
                    PsionAugmentMenu.ChooseMenu(unit, pool, power, compute(prior));
                    Refresh();
                }
            }, PsionNativeSkin.Card, 13);
            refreshRows.Add(() => {
                int selected = PsionAugmentMenu.Selection(unit, power.Id).MenuOption;
                button.interactable = PsionAugmentMenu.CanChooseMenu(unit, pool, power, compute(selected));
                ((Image)button.targetGraphic).color = active(selected) ? PsionNativeSkin.ButtonActive : PsionNativeSkin.Card;
            });
        }
        {
            for (int t = 0; t < 3; t++) {
                int tier = t;
                string label = t switch {
                    0 => L("Humanoid", "类人生物"), 1 => L("Broaden +2", "扩展 +2"),
                    _ => L("Expanded +4", "完整扩展 +4"),
                };
                Option(label, 6 + t * 103, 98, a => a / 3 * 3 + tier, a => a % 3 == tier);
            }
            Option(L("Hours", "小时"), 320, 89, a => a % 3, a => a < 3);
            Option(L("Days +4", "天数 +4"), 418, 111, a => a % 3 + 3, a => a >= 3);
        }
        return 42;
    }

    private float DrawConstructOptions(PsionLearning.Power power, float y) {
        var selection = PsionAugmentMenu.Selection(unit, power.Id);
        int tier = PsionAstralMenu.Tier(selection.Extra + 1);
        int budget = PsionAstralMenu.Budget(tier);
        int[] picks = PsionAstralMenu.Choices(selection.MenuOption);
        int ranks=PsionAstralArchetype.BoostRank(unit);
        bool swift=PsionAstralMenu.Swift(selection.MenuOption);
        bool showModes=PsionAstralArchetype.CanCastSwift(unit);
        bool ready=PsionAstralMenu.Accepts(tier,selection.MenuOption,ranks)&&(!swift||showModes);
        PsionAstralMenu.TryBudget(tier,picks,ranks,false,out int spent,out int boosted);
        string Title(int i) {
            var e=PsionAstralMenu.Entries[i];
            return L(e.English,e.Chinese);
        }
        void Set(int token) {
            if(InPlay(Kingmaker.Game.Instance)) PsionAugmentMenu.ChooseMenu(unit,pool,power,token);
            Refresh();
        }
        int mode=showModes?28:0;
        int head=(constructMenuOpen?77:picks.Length>0?50:39)+mode;
        var status=PsionNativeSkin.Box(content,"Construct Loadout",4,y,Width-45,head);
        PsionNativeSkin.Paint(status,PsionNativeSkin.ButtonBase);
        var state=ready?L("Ready","已就绪"):L("Incomplete · cannot manifest","未完成 · 无法显能");
        string tally=ranks>0?L($"Base {spent}/{budget}, Boost {boosted}/{ranks}",$"基础 {spent}/{budget}，增强 {boosted}/{ranks}")
            :L($"Choices {spent}/{budget}",$"选择点 {spent}/{budget}");
        skin.Text(status,tally+" · "+state,9,1,399,33,14,
            ready?PsionNativeSkin.Gold:PsionNativeSkin.White,fullLine:true);
        skin.Button(status,constructMenuOpen?L("Fold","折叠选单"):L("Choose abilities","选择能力"),415,4,116,30,()=>{
            constructMenuOpen=!constructMenuOpen;
            Refresh();
        },PsionNativeSkin.Card,14);
        if(showModes) {
            skin.Button(status,L("Full-round action","整轮动作"),9,31,137,23,
                ()=>Set(PsionAstralMenu.WithSwift(selection.MenuOption,false)),
                !swift?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card,13);
            skin.Button(status,L("Swift action","迅捷动作"),152,31,137,23,
                ()=>Set(PsionAstralMenu.WithSwift(selection.MenuOption,true)),
                swift?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card,13);
        }
        if(constructMenuOpen) {
            skin.Text(status,L("A = 1, B = 2, C = 4. Boost draws from menus already chosen.",
                "A 花 1 点，B 花 2 点，C 花 4 点。增强只能从已选的选单再选。"),9,32+mode,519,22,13,PsionNativeSkin.Muted);
            skin.Button(status,L("Clear","清除"),9,54+mode,76,21,()=>Set(PsionAstralMenu.WithSwift(PsionAstralMenu.Encode(Array.Empty<int>()),swift)),PsionNativeSkin.Card,13);
            skin.Button(status,L("Default","恢复默认"),91,54+mode,98,21,()=>Set(PsionAstralMenu.WithSwift(PsionAstralMenu.Default(tier),swift)),PsionNativeSkin.Card,13);
        } else if(picks.Length!=0) {
            skin.Text(status,string.Join(" · ",picks.Select(Title)),9,28+mode,522,22,12,PsionNativeSkin.Muted,fullLine:true);
            return 54+mode;
        }
        if(!constructMenuOpen) return head+4;
        float offset=head+4;
        foreach(int weight in new[]{4,2,1}) {
            if(weight>PsionAstralMenu.Top(tier)) continue;
            int[] entries=Enumerable.Range(0,PsionAstralMenu.Entries.Length)
                .Where(i=>PsionAstralMenu.Entries[i].Weight==weight).ToArray();
            int height=31+(entries.Length+1)/2*43;
            var group=PsionNativeSkin.Box(content,"Construct Menu "+weight,4,y+offset,Width-45,height);
            PsionNativeSkin.Paint(group,PsionNativeSkin.ButtonBase);
            string column=weight==4?"C":weight==2?"B":"A";
            skin.Text(group,L($"Menu {column} · {weight}",$"选单 {column} · {weight} 点"),9,1,512,28,15,PsionNativeSkin.Gold);
            for(int j=0;j<entries.Length;j++) {
                int i=entries[j];
                bool active=picks.Contains(i);
                int next=PsionAstralMenu.WithSwift(PsionAstralMenu.Encode(active?picks.Where(k=>k!=i):picks.Concat(new[]{i})),swift);
                int row=28+j/2*43;
                int left=8+j%2*264;
                var button=skin.Button(group,(active?"✓ ":"")+Title(i),left,row,256,23,
                    ()=>Set(next),active?PsionNativeSkin.ButtonActive:PsionNativeSkin.Card,14);
                button.interactable=PsionAstralMenu.Partial(tier,next,ranks);
                var detail=PsionAstralMenu.Entries[i].Detail.Split(new[]{" / "},StringSplitOptions.None);
                skin.Text(group,L(detail[0],detail[detail.Length-1]),left+2,row+23,250,18,12,PsionNativeSkin.Muted,fullLine:true);
            }
            offset+=height+4;
        }
        return offset;
    }
}
