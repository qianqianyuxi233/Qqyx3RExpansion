using System.Collections.Generic;
using HarmonyLib;
using Kingmaker.EntitySystem;
using System.Linq;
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

    // Legacy records have no proven ownership; never delete them.
    [JsonProperty]
    private readonly Dictionary<string,string> m_Owned = new();

    internal void ForgetOwnership(Feature feature) {
        if(feature != null && m_Owned.TryGetValue(feature.Blueprint.AssetGuid.ToString(),out var id)
           && id == feature.UniqueId) m_Owned.Remove(feature.Blueprint.AssetGuid.ToString());
    }

    public bool HasGranted {
        get { return m_Granted.Count > 0; }
    }

    /// <summary>发放奖励：专长 + 标记特性。</summary>
    public void Grant(BlueprintFeature feat, BlueprintFeature marker) {
        if (feat != null) {
            var guid = feat.AssetGuid.ToString();
            if (!Owner.HasFact(feat)) {
                var granted = Owner.Descriptor.Progression.Features.AddFeature(feat, null);
                if (granted != null && !string.IsNullOrEmpty(granted.UniqueId) && granted.Source == null)
                    m_Owned[guid] = granted.UniqueId;
            }
            m_Granted.Add(guid);
        }
        if (marker != null) {
            base.Owner.Descriptor.Progression.Features.AddFeature(marker, null);
        }
    }

    /// <summary>遣散：删掉当初给的专长与标记特性。</summary>
    public void Dispel(BlueprintFeature marker) {
        foreach (var owned in new Dictionary<string,string>(m_Owned)) {
            var feat = BlueprintTool.Get<BlueprintFeature>(owned.Key);
            var existing = feat == null ? null : Owner.Descriptor.Progression.Features.Enumerable
                .FirstOrDefault(f => f.Blueprint == feat && f.UniqueId == owned.Value);
            if (existing != null && existing.Source == null && existing.SourceItem == null && existing.Rank == 1)
                Owner.RemoveFact(existing);
        }
        m_Owned.Clear();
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

[HarmonyPatch(typeof(FeatureCollection),"PrepareFactForAttach")]
internal static class MetamagicStormSharedFeature {
    // Native merges same-blueprint facts even at the rank cap. A later
    // grant is not attributable to this effect, so preserve the shared fact.
    private static void Postfix(Feature fact, Feature __result) {
        if (__result != null && fact != null && !ReferenceEquals(fact,__result))
            __result.Owner?.Unit?.Get<UnitPartMetamagicStorm>()?.ForgetOwnership(__result);
    }
}
