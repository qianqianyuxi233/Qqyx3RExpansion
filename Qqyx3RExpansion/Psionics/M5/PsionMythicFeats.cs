using System.IO;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.EntitySystem.Entities;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionMythicFeats {
    internal const string TalentId = "66419e8075644699a5fa495076a4051e";
    internal const string PenetrationId = "816a0fb165f146909996adb9fc920d55";
    internal const string OverchannelId = "ec10ffecb28e47d8a60b2ef38ee0e7ff";
    internal static BlueprintFeature Talent { get; private set; }
    internal static BlueprintFeature Penetration { get; private set; }
    internal static BlueprintFeature Overchannel { get; private set; }
    internal static BlueprintFeature[] Features { get; private set; } = Array.Empty<BlueprintFeature>();

    internal static void Configure() {
        if (Features.Length != 0) return;
        Talent = Feat("psionic-talent-mythic", TalentId, "Psionic Talent (Mythic)", "神话灵能天赋",
                "Double the total PP granted by your selections of Psionic Talent, including future selections. This does not increase PP from any other source or change your ML.",
                "灵能天赋历次选择累积提供的 PP 翻倍，今后再次选取也适用。不增加其他来源的 PP，也不提高 ML。",
                PsionM4Basic.TalentId).AddComponent(new QqyxM4TalentLifecycle()).Configure();
        Penetration = Feat("power-penetration-mythic", PenetrationId, "Power Penetration (Mythic)", "神话异能穿透",
                "Double the penetration bonus from Power Penetration. It becomes +8, or +16 total with Greater Power Penetration. Other penetration bonuses and ordinary spells are unaffected.",
                "异能穿透的加值翻倍，变为 +8；若有高等异能穿透，则总加值为 +16。其他穿抗加值和普通法术不受影响。",
                PsionM4Basic.PenetrationId).Configure();
        Overchannel = Feat("overchannel-mythic", OverchannelId, "Overchannel (Mythic)", "神话超限显能",
                "When you overchannel, you may increase the effective ML of that manifestation by 1 without taking damage or by 2 at the cost of 1d8 damage. At character level 8 you can instead gain +3 ML for 3d8 damage; at level 15 you can instead gain +4 ML for 5d8. You can always manifest without overchanneling. Your SML, powers available to learn, and maximum PP do not change.",
                "超限显能时，本次可选择有效 ML +1 且不受伤害，或有效 ML +2 并承受 1d8 伤害。角色 8 级起还可选 +3 ML 并承受 3d8，15 级起还可选 +4 ML 并承受 5d8。也可不超限显能。不改变 SML、可学异能或 PP 上限。",
                PsionM4Overchannel.Guid).Configure();

        var feats = new[] { Talent, Penetration, Overchannel, PsionM4Metapsionics.ConfigureMythic() };
        FeatPools.AddToMythicFeats(feats.Select(f => (Blueprint<BlueprintFeatureReference>)f.AssetGuid.ToString()).ToArray());
        foreach (var f in feats) PsionM4Feats.RegisterPsionicFeat(f);
        Features = feats;
    }

    private static FeatureConfigurator Feat(string key, string guid, string en, string zh, string enDesc, string zhDesc, string prerequisite) {
        var baseFeat = BlueprintTool.Get<BlueprintFeature>(prerequisite);
        return FeatureConfigurator.New("QqyxPsionM5." + key, guid).SkipAddToSelections()
            .SetDisplayName(PsionClass.L("M5." + key + ".Name", en, zh))
            .SetDescription(PsionClass.L("M5." + key + ".Description", enDesc, zhDesc))
            .SetIcon(IconLoader.Load(Path.Combine("Psionics", "icon_" + key.Replace('-', '_') + ".png")) ?? baseFeat?.Icon)
            .SetRanks(1).SetGroups(FeatureGroup.MythicFeat)
            .AddComponent(new PrerequisiteFeature { m_Feature = BlueprintTool.GetRef<BlueprintFeatureReference>(prerequisite) });
    }

    private static bool Has(UnitEntityData unit, BlueprintFeature feat) =>
        feat != null && unit?.Descriptor?.Progression?.Features?.GetRank(feat) > 0;
    internal static bool HasTalent(UnitEntityData unit) => Has(unit, Talent);
    internal static bool HasPenetration(UnitEntityData unit) => Has(unit, Penetration);
    internal static bool HasOverchannel(UnitEntityData unit) => Has(unit, Overchannel);
}
