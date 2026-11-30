using System.Collections.Generic;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.UnitLogic.FactLogic;

namespace Qqyx3RExpansion;

/// <summary>
/// 3.5 专长「额外驱散 Extra Turning」：每天可以额外驱散/斥喝不死生物 4 次，可多次选取。
///
/// 游戏原版把 PF1 的「额外引导 Extra Channel」按引导能量来源拆成了 6 个变体
/// （`Feats/ExtraChannel*.jbp`），因为各职业的引导能量用的是**各自独立的资源蓝图**：
///
/// | 变体 | 引导能力 feature | 资源 |
/// |---|---|---|
/// | ExtraChannel（牧师） | `ChannelEnergyFeature` / `ChannelNegativeFeature` | `ChannelEnergyResource` |
/// | ExtraChannelOracle | `OracleRevelationChannel` | `OracleRevelationChannelResource` |
/// | ExtraChannelShaman | `ShamanLifeSpiritChannelEnergyFeature` / `WitchDoctorChannelPositiveFeature` | 两套萨满资源 |
/// | ExtraChannelHospitaler | `ChannelEnergyHospitalerFeature` | `ChannelEnergyHospitalerResource` |
/// | ExtraChannelHexChanneler | `HexChannelerChannelFeature` | `HexChannelerChannelResource` |
/// | ExtraChannelEmpyrealSorcerer | `ChannelEnergyEmpyrealFeature` | `ChannelEnergyEmpyrealResource` |
///
/// 3.5 的 Extra Turning 只有一条：「能驱散或斥喝不死生物」。所以本专长**直接读取这 6 个变体**
/// 的前置组件与资源组件，合并成一个专长：
///
/// - 前置：所有 `PrerequisiteFeature` / `PrerequisiteFeaturesFromList` 统一改成 `GroupType.Any`。
///   `BlueprintFeature.MeetsPrerequisites` 里 `GroupType.Any` 走的是「或」运算，
///   所以「拥有任意一种引导能量能力」即可选取（牧师正/负、先知、萨满、圣武士医院骑士、
///   女巫通灵者、术士天界血脉都算）。
/// - 效果：每个变体的 `IncreaseResourceAmount` 都抄过来，数值从原版的 +2 改成 **+4**。
///   `IncreaseResourceAmount` 是 `IResourceAmountBonusHandler`，只在角色**确实拥有**该资源时
///   参与上限计算，所以多挂几条不拥有的资源没有任何副作用。
///
/// 另加本 mod 的「神圣驱魔师」引导槽位，让它和牧师一样受益。
/// 图标沿用原版牧师版「额外引导」。
/// </summary>
internal static class ExtraTurning3R {

    /// <summary>本 mod 新增蓝图 GUID（发布后不可更改）</summary>
    private const string FeatGuid = "90128c96adf74aff851e415f9421c38d";

    /// <summary>3.5 每次选取 +4 次（原版额外引导每次 +2 次）</summary>
    private const int BonusPerSelection = 4;

    /// <summary>原版牧师版「额外引导」，借它的图标</summary>
    private const string ClericExtraChannelGuid = "cd9f19775bd9d3343a31a065e93f0c47";

    /// <summary>原版 6 个「额外引导」变体</summary>
    private static readonly string[] ExtraChannelVariantGuids = {
        "cd9f19775bd9d3343a31a065e93f0c47", // ExtraChannel          牧师（正/负）
        "53da6bf487997e947960bd6c02be9adf", // ExtraChannelOracle    先知
        "4cc73e43ab814bc48ade2e291729b359", // ExtraChannelShaman    萨满
        "8d4f82fdb4d09b247ae8cd1ae7ce02de", // ExtraChannelHospitaler 圣武士·医院骑士
        "88f426f13de236642b9585efcb82f1d8", // ExtraChannelHexChanneler 女巫·通灵者
        "347e8d794c9598e4abed70adda868ccd", // ExtraChannelEmpyrealSorcerer 术士·天界血脉
    };

    internal static void Configure() {
        var feat = FeatureConfigurator.New("ExtraTurning3R", FeatGuid).SkipAddToSelections()
            .SetDisplayName(LocalizationTool.CreateString("ExtraTurning3R.Name", "额外驱散（3r）"))
            .SetDescription(LocalizationTool.CreateString("ExtraTurning3R.Description",
                "你可以比平常更频繁地驱散或斥喝不死生物。\n"
                + "先决条件：引导能量（驱散或斥喝不死生物）能力。\n"
                + "专长效果：你每天可以额外驱散或斥喝不死生物 4 次。\n"
                + "特殊：你可以多次选取本专长，效果累加。"));

        // 图标照抄原版「额外引导」
        var iconSource = BlueprintTool.Get<BlueprintFeature>(ClericExtraChannelGuid);
        if (iconSource != null) {
            feat.SetIcon(iconSource.Icon);
        }

        // 同一套资源可能被多个变体共享，避免重复加值
        var seenResources = new HashSet<BlueprintAbilityResource>();
        int prereqCount = 0, resourceCount = 0;

        foreach (var variantGuid in ExtraChannelVariantGuids) {
            BlueprintFeature variant;
            try {
                variant = BlueprintTool.Get<BlueprintFeature>(variantGuid);
            } catch (System.Exception e) {
                Main.Log?.Error($"[额外驱散] 读取原版变体 {variantGuid} 失败：{e.Message}");
                continue;
            }
            if (variant == null) {
                Main.Log?.Error($"[额外驱散] 找不到原版额外引导变体 {variantGuid}");
                continue;
            }

            foreach (var component in variant.ComponentsArray) {
                switch (component) {
                    case PrerequisiteFeature prerequisite when prerequisite.m_Feature != null:
                        // 统一改成「或」：任意一种引导能量能力都能选本专长
                        feat.AddComponent(new PrerequisiteFeature {
                            name = $"$ExtraTurning3R$Prerequisite${variantGuid}",
                            Group = Prerequisite.GroupType.Any,
                            CheckInProgression = prerequisite.CheckInProgression,
                            HideInUI = prerequisite.HideInUI,
                            m_Feature = prerequisite.m_Feature,
                        });
                        prereqCount++;
                        break;

                    case PrerequisiteFeaturesFromList fromList
                        when fromList.m_Features != null && fromList.m_Features.Length > 0:
                        feat.AddComponent(new PrerequisiteFeaturesFromList {
                            name = $"$ExtraTurning3R$PrerequisiteList${variantGuid}",
                            Group = Prerequisite.GroupType.Any,
                            CheckInProgression = fromList.CheckInProgression,
                            HideInUI = fromList.HideInUI,
                            m_Features = fromList.m_Features,
                            Amount = fromList.Amount,
                        });
                        prereqCount++;
                        break;

                    case IncreaseResourceAmount increase:
                        var resource = increase.m_Resource == null ? null : increase.m_Resource.Get();
                        if (resource == null || !seenResources.Add(resource)) {
                            break;
                        }
                        feat.AddComponent(new IncreaseResourceAmount {
                            name = $"$ExtraTurning3R$Resource${variantGuid}",
                            m_Resource = increase.m_Resource,
                            Value = BonusPerSelection,
                        });
                        resourceCount++;
                        break;
                }
            }
        }

        // 神圣驱魔师（本 mod）的引导槽位：进阶条件已经要求牧师的引导能量，
        // 这里补上前置与资源，保证「牧师 + 神圣驱魔师」两个槽各 +4。
        feat.AddPrerequisiteFeature(
            BlueprintTool.GetRef<BlueprintFeatureReference>(SacredExorcist.ChannelFeatureGuid),
            group: Prerequisite.GroupType.Any);
        feat.AddComponent(new IncreaseResourceAmount {
            name = "$ExtraTurning3R$SacredExorcistSlot",
            m_Resource = BlueprintTool.GetRef<BlueprintAbilityResourceReference>(
                SacredExorcist.ChannelResourceGuid),
            Value = BonusPerSelection,
        });

        feat.AddFeatureTagsComponent(FeatureTag.ClassSpecific)
            // 原版额外引导可以选 10 次，这里保持一致
            .SetRanks(10)
            .SetGroups(FeatureGroup.Feat)
            .Configure();

        FeatPools.AddToBasicFeats(BlueprintTool.Get<BlueprintFeature>(FeatGuid));
        Main.Log?.Log($"[额外驱散] 已注册：{prereqCount} 条前置（任一引导能力）、"
            + $"{resourceCount + 1} 个资源各 +{BonusPerSelection}，最多可选取 10 次");
    }
}
