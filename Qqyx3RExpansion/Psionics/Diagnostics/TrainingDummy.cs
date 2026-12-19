#if QQYX_TRAINING_DUMMY
using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.GameModes;
using Kingmaker.Localization;
using Kingmaker.UnitLogic;
using Kingmaker.View;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>Opt-in test builds only; never spawns automatically.</summary>
internal static class TrainingDummy {
    internal const string Guid = "8cc027c609dd44aa87104219a25808b0";
    private const string TemplateGuid = "a0f3db944ee83654682e83bacd33504b";
    private const int ArmorClass = 20, MaxHp = 100_000, SaveBonus = 5;
    private static readonly BlueprintGuid DummyId = BlueprintGuid.Parse(Guid);
    private static BlueprintUnit blueprint;
    private static UnitEntityData pendingUnit;
    private static string status = "请用测试存档，在空旷处召出。收回后再存档。";

    internal static void Configure() {
        if (blueprint != null) return;
        var template = BlueprintTool.Get<BlueprintUnit>(TemplateGuid);
        var unit = BlueprintTool.Create<BlueprintUnit>("QqyxTrainingDummy", Guid);
        var name = ScriptableObject.CreateInstance<SharedStringAsset>();
        name.String = LocalizationTool.CreateString("QqyxTrainingDummy.Name", "测试假人");
        unit.LocalizedName = name;
        unit.Prefab = template.Prefab;
        unit.Visual = template.Visual;
        unit.Gender = template.Gender;
        unit.m_Type = template.m_Type;
        unit.m_Race = template.m_Race;
        unit.CustomizationPreset = template.CustomizationPreset;
        // A missing portrait reference crashes the native turn-based initiative tracker.
        unit.PortraitSafe = Kingmaker.Blueprints.Root.BlueprintRoot.Instance.UIRoot.MalePlaceholderPortrait;
        unit.Faction = template.Faction;
        unit.FactionOverrides = template.FactionOverrides ?? new FactionOverrides();
        unit.Body.m_EmptyHandWeapon = template.Body.m_EmptyHandWeapon;
        unit.Skills = new BlueprintUnit.UnitSkills();
        unit.m_StartingInventory = Array.Empty<BlueprintItemReference>();
        unit.m_AdditionalTemplates = Array.Empty<BlueprintUnitTemplateReference>();
        unit.m_AddFacts = Array.Empty<BlueprintUnitFactReference>();
        unit.MaxHP = MaxHp;
        unit.OnEnable();
        blueprint = unit;
    }

    internal static void DrawGUI() {
        GUILayout.Space(8);
        GUILayout.Label("临时测试假人：AC 20 / HP 100,000 / 三项豁免 +5");
        if (GUILayout.Button("召出 / 重置测试假人")) Run(Spawn);
        if (GUILayout.Button("收回测试假人")) Run(Remove);
        GUILayout.Label(status);
    }

    private static void Run(Action action) {
        try {
            action();
        } catch (Exception ex) {
            status = "操作失败，请查看 UMM 日志：" + ex.Message;
            Main.Log?.Error("[测试假人] " + ex);
        }
    }

    private static void Spawn() {
        var game = Game.Instance;
        if (game?.CurrentlyLoadedArea == null || game.IsLoadingSave ||
            (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause)) {
            status = "请先进入地图，退出对话或过场。";
            return;
        }
        var hero = game.Player.MainCharacter.Value;
        var state = game.State.LoadedAreaState?.MainState;
        if (hero == null || hero.View == null || state == null) {
            status = "当前地图还没准备好。";
            return;
        }
        Configure();
        Vector3? spawnPoint = null;
        foreach (var angle in new[] { 0f, 60f, -60f, 120f, -120f, 180f }) {
            var point = hero.Position + Quaternion.Euler(0f, hero.Orientation + angle, 0f) * Vector3.forward * 3.5f;
            if (!ObstacleAnalyzer.IsPointInsideNavMesh(point)) continue;
            if (game.State.Units.Any(u => u != null && u.IsInGame && !IsDummy(u) && (u.Position - point).sqrMagnitude < 1.5f * 1.5f)) continue;
            spawnPoint = point;
            break;
        }
        if (spawnPoint == null) {
            status = "附近没有空地。请把主角挪到宽敞处再试。";
            return;
        }
        RemoveExisting(game);
        var unit = game.EntityCreator.SpawnUnit(blueprint, spawnPoint.Value,
            Quaternion.Euler(0f, hero.Orientation + 180f, 0f), state, null);
        if (unit == null) {
            status = "游戏未能召出假人，请看 UMM 日志。";
            return;
        }
        pendingUnit = unit;
        try {
            var conditions = unit.Descriptor.State;
            conditions.AddCondition(UnitCondition.CantMove);
            conditions.AddCondition(UnitCondition.CanNotAttack);
            conditions.AddCondition(UnitCondition.DisableAttacksOfOpportunity);
            conditions.AddCondition(UnitCondition.Unlootable);
            var stats = unit.Stats;
            Tune(stats.HitPoints, MaxHp);
            Tune(stats.AC, ArmorClass);
            Tune(stats.SaveFortitude, SaveBonus);
            Tune(stats.SaveReflex, SaveBonus);
            Tune(stats.SaveWill, SaveBonus);
            Tune(stats.AttackOfOpportunityCount, 0);
            status = $"已召出。AC {stats.AC.ModifiedValue}，HP {stats.HitPoints.ModifiedValue}，"
                + $"强韧/反射/意志 {stats.SaveFortitude.ModifiedValue}/{stats.SaveReflex.ModifiedValue}/{stats.SaveWill.ModifiedValue}。";
            Main.Log?.Log("[测试假人] " + status);
        } catch {
            unit.MarkForDestroy();
            throw;
        }
    }

    private static void Tune(ModifiableValue stat, int target) {
        stat.BaseValue += target - stat.ModifiedValue;
    }

    private static void Remove() {
        if (Game.Instance?.State?.LoadedAreaState == null) {
            status = "请先读入测试存档。";
            return;
        }
        int count = RemoveExisting(Game.Instance);
        status = count == 0 ? "当前地图没有测试假人。" : "已收回。关掉 UMM 后确认假人已经消失，再保存或换区。";
    }

    private static bool IsDummy(UnitEntityData unit) => unit.Blueprint?.AssetGuid == DummyId;

    private static int RemoveExisting(Game game) {
        var targets = game.State.Units
            .Where(u => u != null && !u.Destroyed && !u.DestroyMark && IsDummy(u))
            .ToList();
        if (pendingUnit != null && !pendingUnit.Destroyed && !pendingUnit.DestroyMark && !targets.Contains(pendingUnit))
            targets.Add(pendingUnit);
        foreach (var target in targets) target.MarkForDestroy();
        pendingUnit = null;
        return targets.Count;
    }
}
#endif
