using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;

namespace Qqyx3RExpansion;

// Keep the original component identity for saved buffs. Dispel, suppression and
// destruction all deactivate the buff; none of them are a natural expiration.
[AllowedOn(typeof(BlueprintBuff), false)]
[TypeId("5192f5f45ae94be3bb15b587a9fc5409")]
public class HeartfreezeDeath : UnitBuffComponentDelegate {
    internal void Expire() {
        var owner = Owner;
        if (owner == null || owner.Descriptor == null || owner.State.IsDead) return;
        owner.Descriptor.State.MarkedForDeath = true;
        Main.Log?.Log("[心脏冻毙] " + owner.CharacterName + " 的心脏被冻碎了");
    }
}

[HarmonyPatch(typeof(BuffCollection), nameof(BuffCollection.TickBuff))]
internal static class HeartfreezeNaturalExpiration {
    // Original TickBuff ticks mechanics, then tests EndTime <= currentTime,
    // then calls its one RemoveFact. Insert at that expiration branch only.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        var codes = instructions.ToList();
        var remove = codes.Select((code,index)=>(code,index))
            .Where(x => x.code.operand is MethodInfo method && method.Name == "RemoveFact" &&
                        method.GetParameters().Length == 1).ToList();
        if (remove.Count != 1) {
            Main.Log?.Error("[心脏冻毙] 原版到期移除入口不唯一；禁用到期处决以免误杀。");
            return codes;
        }
        var i = remove[0].index;
        var load = new CodeInstruction(OpCodes.Ldarg_1);
        load.labels.AddRange(codes[i].labels);
        codes[i].labels.Clear();
        codes.InsertRange(i,new[] { load,new CodeInstruction(OpCodes.Ldarg_2),
            new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(HeartfreezeNaturalExpiration),nameof(ExpireIfEligible))) });
        return codes;
    }
    internal static void ExpireIfEligible(Buff buff, TimeSpan now) {
        if (buff == null || !buff.Active || buff.IsSuppressed || buff.EndTime > now || buff.EndTime == TimeSpan.MaxValue) return;
        buff.CallComponents<HeartfreezeDeath>(state=>state.Expire());
    }
}