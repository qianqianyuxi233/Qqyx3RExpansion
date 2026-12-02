using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;

namespace Qqyx3RExpansion;

/// <summary>
/// 「心脏冻毙」：buff 到期（或提前被移除）时，宿主心脏冻裂而死。
///
/// <para>
/// 为什么不用 <c>AddFactContextActions.Deactivated = ContextActionKill</c>：
/// 那个 action 依赖 <c>Context.Target</c>，而 buff 上下文里 target 往往是空的，
/// 杀不掉人。这里直接操作宿主自己的 <c>State.MarkedForDeath</c>，最可靠。
/// </para>
/// </summary>
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("5192f5f45ae94be3bb15b587a9fc5409")]
public class HeartfreezeDeath : UnitBuffComponentDelegate {

    public override void OnDeactivate() {
        var owner = base.Owner;
        if (owner == null || owner.Descriptor == null) {
            return;
        }

        owner.Descriptor.State.MarkedForDeath = true;
        Main.Log?.Log("[心脏冻毙] " + owner.CharacterName + " 的心脏被冻碎了");
    }
}
