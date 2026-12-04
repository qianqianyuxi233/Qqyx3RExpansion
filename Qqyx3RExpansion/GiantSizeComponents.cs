using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Mechanics.Actions;

namespace Qqyx3RExpansion;

/// <summary>
/// 「巨兽术」：按施法者等级选体型档位。
///
/// <list type="bullet">
/// <item>CL 1–15：超大型（Huge）</item>
/// <item>CL 16–18：巨型（Gargantuan）</item>
/// <item>CL 19+：超巨型（Colossal）</item>
/// </list>
/// </summary>
[TypeId("40c6b80ecc0546b3aac35167525d2129")]
public class ContextActionGiantSize : ContextAction {

    public BlueprintBuffReference m_Huge;
    public BlueprintBuffReference m_Gargantuan;
    public BlueprintBuffReference m_Colossal;

    public override string GetCaption() {
        return "Apply Giant Size by caster level";
    }

    public override void RunAction() {
        var unit = base.Target.Unit;
        if (unit == null) {
            return;
        }

        int cl = base.Context == null ? 0 : base.Context.Params.CasterLevel;
        var reference = cl >= 19 ? m_Colossal : cl >= 16 ? m_Gargantuan : m_Huge;
        var buff = reference == null ? null : reference.Get();
        if (buff == null) {
            Main.Log?.Error("[巨兽术] buff 缺失");
            return;
        }

        unit.Descriptor.Buffs.AddBuff(buff, null, null);
        Main.Log?.Log("[巨兽术] CL=" + cl + " → " + buff.Name);
    }
}
