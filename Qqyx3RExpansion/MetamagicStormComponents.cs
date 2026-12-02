using System.Collections.Generic;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;
using UnityEngine;

namespace Qqyx3RExpansion;

/// <summary>
/// 记录「超魔风暴」已经给过哪些奖励专长。
///
/// <para>
/// 超魔风暴每份只能吃一次：用过之后获得「超魔风暴（已激活）」标记特性，
/// 在标记存在期间再用任何一份超魔风暴都无效；必须使用「遣散超魔风暴力量」
/// 把标记和当初拿到的专长一起删掉，才能重新吃。
/// </para>
/// </summary>
public class UnitPartMetamagicStorm : UnitPart {

    /// <summary>已经发放的奖励专长（蓝图 GUID 字符串，便于存档）。</summary>
    [JsonProperty]
    private readonly List<string> m_Granted = new List<string>();

    public bool HasGranted {
        get { return m_Granted.Count > 0; }
    }

    /// <summary>发放奖励：专长 + 标记特性。</summary>
    public void Grant(BlueprintFeature feat, BlueprintFeature marker) {
        if (feat != null) {
            base.Owner.Descriptor.Progression.Features.AddFeature(feat, null);
            m_Granted.Add(feat.AssetGuid.ToString());
        }
        if (marker != null) {
            base.Owner.Descriptor.Progression.Features.AddFeature(marker, null);
        }
    }

    /// <summary>遣散：删掉当初给的专长与标记特性。</summary>
    public void Dispel(BlueprintFeature marker) {
        foreach (var guid in m_Granted) {
            var feat = BlueprintTool.Get<BlueprintFeature>(guid);
            if (feat != null) {
                base.Owner.RemoveFact(feat);
            }
        }
        m_Granted.Clear();

        if (marker != null) {
            base.Owner.RemoveFact(marker);
        }

        // 没有内容了就让部件自己消失
        base.RemoveSelf();
    }
}

/// <summary>
/// 「使用一份超魔风暴」：如果身上已经有「超魔风暴（已激活）」就什么也不做，
/// 否则发放对应专长 + 标记特性。
/// </summary>
[TypeId("5fadfa4ddebb42ba9a81fdaba617dd0b")]
public class ContextActionGrantMetamagicStorm : ContextAction {

    [SerializeField]
    public BlueprintFeatureReference m_Feature;

    [SerializeField]
    public BlueprintFeatureReference m_Marker;

    public BlueprintFeature Feature {
        get { return m_Feature == null ? null : m_Feature.Get(); }
    }

    public BlueprintFeature Marker {
        get { return m_Marker == null ? null : m_Marker.Get(); }
    }

    public override string GetCaption() {
        return "Grant metamagic storm feat (once)";
    }

    public override void RunAction() {
        var unit = base.Target.Unit;
        if (unit == null) {
            Main.Log?.Error("[超魔风暴] 目标不是单位");
            return;
        }

        var part = unit.Ensure<UnitPartMetamagicStorm>();
        if (part.HasGranted) {
            Main.Log?.Log("[超魔风暴] " + unit.CharacterName + " 已有超魔风暴的恩惠，本次无效");
            return;
        }

        part.Grant(Feature, Marker);
        Main.Log?.Log("[超魔风暴] " + unit.CharacterName + " 获得了超魔风暴的恩惠");
    }
}

/// <summary>「遣散超魔风暴力量」：删掉当初的专长与「超魔风暴（已激活）」标记。</summary>
[TypeId("bc439dbc5ab34bc39496fea89968ddd7")]
public class ContextActionDispelMetamagicStorm : ContextAction {

    [SerializeField]
    public BlueprintFeatureReference m_Marker;

    public BlueprintFeature Marker {
        get { return m_Marker == null ? null : m_Marker.Get(); }
    }

    public override string GetCaption() {
        return "Dispel metamagic storm";
    }

    public override void RunAction() {
        var unit = base.Target.Unit;
        if (unit == null) {
            return;
        }

        var part = unit.Get<UnitPartMetamagicStorm>();
        if (part == null) {
            return;
        }

        part.Dispel(Marker);
        Main.Log?.Log("[超魔风暴] " + unit.CharacterName + " 已遣散超魔风暴的力量");
    }
}
