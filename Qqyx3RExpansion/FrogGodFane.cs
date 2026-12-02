using BlueprintCore.Blueprints.References;

namespace Qqyx3RExpansion;

/// <summary>
/// 「蛙神寺（The Frog God's Fane）」——3.5《Manual of the Planes》里的地点奖励，
/// 在「传说地点」商店出售。2000 GP，库存 99。
///
/// <para>
/// 原文：她获得她选择的知识（历史、自然或宗教）的技能专攻作为奖励专长。
/// 游戏里没有「历史」技能，所以三种做成：知识（世界）/ 自然 / 宗教。
/// </para>
///
/// <para>
/// 实现见 <see cref="LegendaryPlaceItem"/>：消耗品使用后直接给对应的现成专长蓝图
/// （<c>SkillFocusKnowledgeWorld</c> / <c>SkillFocusLoreNature</c> / <c>SkillFocusLoreReligion</c>）。
/// 图标统一用书本。
/// </para>
/// </summary>
internal static class FrogGodFane {

    // ---------- 本 mod 新增蓝图 GUID ----------

    // 知识世界
    private const string WorldItemGuid    = "973ff9316c1f4b47b03c1e025886c8fd";
    private const string WorldAbilityGuid = "c012d10bbbf942f4999cf49fecbe04ca";

    // 自然
    private const string NatureItemGuid     = "c7c5e671f024435aa185386db9517bf1";
    private const string NatureAbilityGuid  = "aae792e00d884d9d9c43a86019ff777c";

    // 宗教
    private const string ReligionItemGuid    = "0818d781a6b1447e90f0baca76d4bc2b";
    private const string ReligionAbilityGuid = "e4ae4789ae77438cbbaa16413a9d1b58";

    private const int Cost = 2000;

    internal static void Configure() {
        LegendaryPlaceItem.Create("FrogGodFaneWorld",
            "蛙神寺（知识世界）",
            "你曾在蛙神寺的祭司指引下研读古代文明、失落城邦与世界的沿革。\n"
            + "你获得「技能专攻（知识世界）」作为奖励专长。",
            FeatureRefs.SkillFocusKnowledgeWorld.ToString(),
            WorldItemGuid, WorldAbilityGuid, Cost);

        LegendaryPlaceItem.Create("FrogGodFaneNature",
            "蛙神寺（自然）",
            "你曾在蛙神寺的祭司指引下研习荒野、草药与自然的律法。\n"
            + "你获得「技能专攻（自然）」作为奖励专长。",
            FeatureRefs.SkillFocusLoreNature.ToString(),
            NatureItemGuid, NatureAbilityGuid, Cost);

        LegendaryPlaceItem.Create("FrogGodFaneReligion",
            "蛙神寺（宗教）",
            "你曾在蛙神寺的祭司指引下研读诸神的教诲与仪式。\n"
            + "你获得「技能专攻（宗教）」作为奖励专长。",
            FeatureRefs.SkillFocusLoreReligion.ToString(),
            ReligionItemGuid, ReligionAbilityGuid, Cost);
    }
}
