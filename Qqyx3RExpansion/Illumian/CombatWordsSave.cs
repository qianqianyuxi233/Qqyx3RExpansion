using System.Reflection.Emit;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Enums;
using Kingmaker.RuleSystem.Rules;
namespace Qqyx3RExpansion.Illumian;

// Arm in advance. Consume at the native real save's throw site, not on preview, an
// intercepted or replaced save, a dead unit, or an earlier result of a d20.
[HarmonyPatch(typeof(RuleSavingThrow),nameof(RuleSavingThrow.OnTrigger))]
internal static class IllumianSaveAtRoll {
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
        var roll=AccessTools.Method(typeof(RuleSavingThrow),"RollD20");
        var claim=AccessTools.Method(typeof(IllumianSaveAtRoll),nameof(Claim));
        foreach(var op in instructions){
            if(op.Calls(roll)){
                var dup=new CodeInstruction(OpCodes.Dup);
                dup.labels.AddRange(op.labels);op.labels.Clear();
                yield return dup;yield return new CodeInstruction(OpCodes.Call,claim);
            }
            yield return op;
        }
    }
    static void Claim(RuleSavingThrow rule){
        var unit=rule.Initiator;
        if(unit==null||unit.State.IsDead||!IllumianCombat.Owned(unit,CombatWord.Save))return;
        foreach(var buff in unit.Buffs.Enumerable){
            if(!buff.IsActive||buff.IsSuppressed||buff.Blueprint.GetComponent<IllumianCombatEffect>() is not {Word:CombatWord.Save} active)continue;
            rule.AddModifier(active.Level,buff,ModifierDescriptor.Insight);buff.Remove();return;
        }
    }
}
