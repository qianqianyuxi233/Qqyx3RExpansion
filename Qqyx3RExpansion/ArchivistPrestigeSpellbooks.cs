using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.CustomConfigurators.Classes.Selection;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Designers.Mechanics.Buffs;

namespace Qqyx3RExpansion;

/// <summary>
/// 让原版进阶职业「博学士」（Loremaster）与「地狱骑士持节士」（Hellknight Signifer）
/// 能够把等级加到**卷宗学者法术书**上。
///
/// 游戏原版的实现方式（见原版蓝图 <c>Classes/Loremaster/LoremasterDivineSpellbooks/*</c>
/// 与 <c>Classes/HellknightSignifer/HellknightSigniferDivineSpellbook/*</c>）是：
///   1. 每个可提升的施法职业做一对蓝图：
///        - <c>XxxLevelUp</c>：<see cref="Kingmaker.Designers.Mechanics.Facts.AddSpellbookLevel"/>
///          组件，Ranks = 10，每级把对应法术书的 BaseLevel +1；
///        - <c>XxxProgression</c>：与进阶职业绑定（m_Classes），1~10 级各给一次
///          上面的 LevelUp 特性，并带 <c>PrerequisiteClassSpellLevel</c>
///          （要求基础职业能施放 3 环法术）。
///   2. 把 Progression 加进进阶职业的选择池：
///        - 博学士：<c>LoremasterSpellbookSelection</c>
///        - 持节士：<c>HellknightSigniferSpellbook</c>
///
/// 原版只给已有职业做了这些条目，自建职业不会自动出现，所以必须在这里补登记。
/// 社区 mod（Expanded Content 的 PrestigeClassSpellbooks、Tabletop Tweaks 的
/// ChannelerOfTheUnknown 等）用的也是同一套做法。
/// </summary>
internal static class ArchivistPrestigeSpellbooks {

    // ---------- 原版引用 ----------

    /// <summary>Classes/Loremaster/LoremasterClass</summary>
    private const string LoremasterClassGuid = "4a7c05adfbaf05446a6bf664d28fb103";
    /// <summary>Classes/Loremaster/LoremasterSpellbookSelection</summary>
    private const string LoremasterSelectionGuid = "7a28ab4dfc010834eabc770152997e87";

    /// <summary>Classes/HellknightSignifer/HellknightSigniferClass</summary>
    private const string HellknightSigniferClassGuid = "ee6425d6392101843af35f756ce7fefd";
    /// <summary>Classes/HellknightSignifer/HellknightSigniferSpellbook</summary>
    private const string HellknightSigniferSelectionGuid = "68782aa7a302b6d43a42a71c6e9b5277";

    /// <summary>Classes/MysticTheurge/MysticTheurgeClass</summary>
    private const string MysticTheurgeClassGuid = "0920ea7e4fd7a404282e3d8b0ac41838";
    /// <summary>Classes/MysticTheurge/MysticTheurgeDivineSpellbook/MysticTheurgeDivineSpellbookSelection</summary>
    private const string MysticTheurgeDivineSelectionGuid = "7cd057944ce7896479717778330a4933";

    /// <summary>
    /// Tabletop Tweaks（TTT Base）的博学士 Bugfix 会把原版博学士 1 级的
    /// <c>LoremasterSpellbookSelection</c> 整体替换成它自己的
    /// <c>LoremasterSpellbookSelectionTTT</c>（guid 固定）。
    /// 因此装了 TTT 时，只往原版 selection 里追加条目是**看不到**的，
    /// 还必须同时追加到 TTT 的 selection。TTT 未安装时这个 guid 不存在，跳过即可。
    /// </summary>
    private const string TabletopTweaksLoremasterSelectionGuid = "af469dfbc8c3424ab2eba33b754c3077";

    // ---------- 本 mod 新增蓝图 GUID（发布后不可更改）----------

    private const string LoremasterLevelUpGuid = "79b891bbc3d143cf99e6eb2e79611d2c";
    private const string LoremasterProgressionGuid = "6675317372ba4a6ca06e3109846f77ec";
    private const string HellknightSigniferLevelUpGuid = "1beb86b29eff416480d9b74eec5c7a0d";
    private const string HellknightSigniferProgressionGuid = "f2f2ae185d95416b81fa989c7daf5321";
    private const string MysticTheurgeLevelUpGuid = "50738a99a3264510915b6ec9eb1fcb90";
    private const string MysticTheurgeProgressionGuid = "c4a7a397caa341839c4e88a0232769aa";

    internal static void Configure() {
        Register(
            prestigeName: "博学士",
            keyPrefix: "ArchivistLoremaster",
            levelUpGuid: LoremasterLevelUpGuid,
            progressionGuid: LoremasterProgressionGuid,
            prestigeClassGuid: LoremasterClassGuid,
            selectionGuid: LoremasterSelectionGuid,
            group: FeatureGroup.ReplaceSpellbook,
            requiredSpellLevel: 3,
            // 兼容 Tabletop Tweaks：它的博学士 Bugfix 会替换掉原版选择池
            mirroredSelectionGuids: new[] { TabletopTweaksLoremasterSelectionGuid });

        Register(
            prestigeName: "地狱骑士持节士",
            keyPrefix: "ArchivistHellknightSignifer",
            levelUpGuid: HellknightSigniferLevelUpGuid,
            progressionGuid: HellknightSigniferProgressionGuid,
            prestigeClassGuid: HellknightSigniferClassGuid,
            selectionGuid: HellknightSigniferSelectionGuid,
            group: FeatureGroup.HellknightSigniferSpellbook,
            requiredSpellLevel: 3);

        // 神秘主义者是奥术 + 神术双修进阶：卷宗学者是神术职业，
        // 因此只登记到它的「神术法术书」选择池。
        Register(
            prestigeName: "神秘主义者",
            keyPrefix: "ArchivistMysticTheurge",
            levelUpGuid: MysticTheurgeLevelUpGuid,
            progressionGuid: MysticTheurgeProgressionGuid,
            prestigeClassGuid: MysticTheurgeClassGuid,
            selectionGuid: MysticTheurgeDivineSelectionGuid,
            group: FeatureGroup.MysticTheurgeDivineSpellbook,
            requiredSpellLevel: 2,   // 神秘主义者的前置就是 2 环神术
            mysticTheurgeClassGuid: MysticTheurgeClassGuid);
    }

    /// <summary>
    /// 为一个进阶职业注册「卷宗学者施法等级」条目。
    /// </summary>
    private static void Register(
            string prestigeName,
            string keyPrefix,
            string levelUpGuid,
            string progressionGuid,
            string prestigeClassGuid,
            string selectionGuid,
            FeatureGroup group,
            int requiredSpellLevel,
            string mysticTheurgeClassGuid = null,
            params string[] mirroredSelectionGuids) {

        // 每级 +1 施法者等级（与进阶职业的 1~10 级一一对应）
        var levelUp = FeatureConfigurator.New(keyPrefix + "LevelUp", levelUpGuid)
            .SetDisplayName(LocalizationTool.CreateString(
                keyPrefix + "LevelUp.Name", "卷宗学者"))
            .SetDescription(LocalizationTool.CreateString(
                keyPrefix + "LevelUp.Description",
                "你在" + prestigeName + "的等级与卷宗学者等级相加，用以决定卷宗学者的"
                + "每日法术数量与已知法术（但不会获得卷宗学者的其他职业能力）。"))
            .SetRanks(10)
            .SetIsClassFeature()
            .SetHideInUI()
            .AddSpellbookLevel(BlueprintTool.GetRef<BlueprintSpellbookReference>(Archivist.SpellbookGuid))
            .Configure();

        var progressionBuilder = ProgressionConfigurator.New(keyPrefix + "Progression", progressionGuid)
            .SetDisplayName(LocalizationTool.CreateString(
                keyPrefix + "Progression.Name", "卷宗学者"))
            .SetDescription(LocalizationTool.CreateString(
                keyPrefix + "Progression.Description",
                "每获得一级" + prestigeName + "等级，卷宗学者的施法者等级提升 1 级，"
                + "每日法术数量与已知法术相应提升。\n"
                + "选择一个施法职业（此处为卷宗学者）继续提升其施法能力。"
                + "只有能施放 " + requiredSpellLevel + " 环卷宗学者法术的人才能选择。"))
            .SetClasses(prestigeClassGuid)              // 与进阶职业绑定，等级取该职业等级
            .SetGroups(group)                           // 决定升级选择时的处理组
            .SetIsClassFeature()
            .SetHideInUI()
            .SetHideNotAvailibleInUI()
            .SetGiveFeaturesForPreviousLevels(false)    // 不追溯已获得的进阶职业等级
            // 前置与原版对应条目一致（博学士 / 持节士 3 环，神秘主义者 2 环）
            .AddPrerequisiteClassSpellLevel(
                BlueprintTool.GetRef<BlueprintCharacterClassReference>(Archivist.ClassGuid),
                requiredSpellLevel: requiredSpellLevel)
            .AddToLevelEntry(1, levelUp)
            .AddToLevelEntry(2, levelUp)
            .AddToLevelEntry(3, levelUp)
            .AddToLevelEntry(4, levelUp)
            .AddToLevelEntry(5, levelUp)
            .AddToLevelEntry(6, levelUp)
            .AddToLevelEntry(7, levelUp)
            .AddToLevelEntry(8, levelUp)
            .AddToLevelEntry(9, levelUp)
            .AddToLevelEntry(10, levelUp);

        // 神秘主义者额外需要 MysticTheurgeSpellbook 组件：它把「卷宗学者法术书」
        // 登记为神秘主义者的神术法术书（原版每个神术职业都有这一条）。
        if (mysticTheurgeClassGuid != null) {
            progressionBuilder.AddComponent(new MysticTheurgeSpellbook {
                m_CharacterClass = BlueprintTool
                    .GetRef<BlueprintCharacterClassReference>(Archivist.ClassGuid),
                m_MysticTheurge = BlueprintTool
                    .GetRef<BlueprintCharacterClassReference>(mysticTheurgeClassGuid),
            });
        }

        var progression = progressionBuilder.Configure();

        // 把条目加进进阶职业的选择池（原版共享蓝图，必须在所有蓝图加载后同步修改）
        AppendToSelection(selectionGuid, progression, required: true);
        foreach (var mirrored in mirroredSelectionGuids) {
            AppendToSelection(mirrored, progression, required: false);
        }

        Main.Log?.Log($"[卷宗学者] 已把卷宗学者登记为{prestigeName}的施法者等级提升选项");
    }

    /// <summary>
    /// 把 progression 追加到指定选择池。
    /// <paramref name="required"/> 为 true 时选择池必须存在（原版蓝图）；
    /// 为 false 时允许不存在（兼容其他 mod 的替换选择池）。
    /// </summary>
    private static void AppendToSelection(
            string selectionGuid, BlueprintProgression progression, bool required) {
        BlueprintFeatureSelection selection;
        if (required) {
            selection = BlueprintTool.Get<BlueprintFeatureSelection>(selectionGuid);
        } else if (!BlueprintTool.TryGet<BlueprintFeatureSelection>(selectionGuid, out selection)) {
            Main.Log?.Log($"[卷宗学者] 未找到可选的选择池 {selectionGuid}，跳过（对应 mod 未安装）");
            return;
        }

        FeatureSelectionConfigurator
            .For(selection.ToReference<BlueprintFeatureSelectionReference>())
            .AddToAllFeatures(progression.ToReference<BlueprintFeatureReference>())
            .Configure();
    }
}
