using BlueprintCore.Utils;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics.Actions;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 「冰魅杀手」：把目标的蓝图再生成一个，设成**玩家阵营**，并挂上寒系 buff。
///
/// <para>
/// 写法参考 Toybox 的 Copy Unit / Paste Unit：
/// <c>Game.Instance.EntityCreator.SpawnUnit(blueprint, position, rotation, state, null)</c>。
/// 复制的是**蓝图级**的复制品（同模板），目标的临时 buff / 临时装备不会带过去。
/// </para>
///
/// <para>
/// 阵营用 <c>UnitEntityData.SwitchFactions(PlayerFaction, true)</c>：
/// 生成出来的单位会按玩家阵营的攻击列表行动，也就是为玩家作战。
/// </para>
///
/// <para>
/// 同一时间只保留一个：新生成的会把上一个标记为死亡（<c>MarkedForDeath</c>）。
/// </para>
/// </summary>
[TypeId("5a86c9feabfd4f50b4209095c0dcb41c")]
public class ContextActionSpawnIceAssassin : ContextAction {

    /// <summary>冰之复制品身上的寒系 buff（免疫寒冷）。</summary>
    public BlueprintBuffReference m_FrostBuff;

    private static UnitEntityData s_Current;

    public override string GetCaption() {
        return "Spawn ice assassin copy of target";
    }

    public override void RunAction() {
        var target = base.Target.Unit;
        if (target == null || target.Blueprint == null) {
            Main.Log?.Error("[冰魅杀手] 目标无效");
            return;
        }

        var state = Game.Instance.State.LoadedAreaState.MainState;
        if (state == null) {
            Main.Log?.Error("[冰魅杀手] 拿不到当前场景状态");
            return;
        }

        var spawned = Game.Instance.EntityCreator.SpawnUnit(
            target.Blueprint, target.Position, Quaternion.identity, state, null);
        if (spawned == null) {
            Main.Log?.Error("[冰魅杀手] 生成失败");
            return;
        }

        // 注册为施法者的「克隆宠物」：宠物槽负责跨地图跟随与长休保留
        var caster = base.Context.MaybeCaster;
        if (caster != null) {
            caster.Descriptor.Ensure<UnitPartPetMaster>().AddPet(spawned, PetType.Clone);
        } else {
            // 拿不到施法者时退回普通场景单位
            spawned.SwitchFactions(Game.Instance.BlueprintRoot.PlayerFaction, true);
        }

        // 寒系：免疫寒冷
        var buff = m_FrostBuff == null ? null : m_FrostBuff.Get();
        if (buff != null) {
            spawned.Descriptor.Buffs.AddBuff(buff, null, null);
        }

        // 同一时间只能有一个
        if (s_Current != null && s_Current != spawned && s_Current.Descriptor != null) {
            s_Current.Descriptor.State.MarkedForDeath = true;
        }
        s_Current = spawned;

        Main.Log?.Log("[冰魅杀手] 生成了 " + target.CharacterName + " 的冰之复制品");
    }
}
