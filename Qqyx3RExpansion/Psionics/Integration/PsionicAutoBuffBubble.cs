#if QQYX_3R_112
using System.Collections;
using System.IO;
using System.Reflection;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules.Abilities;
using Qqyx3RExpansion.Polymorph3R;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.Utility;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

/// <summary>Optional adapter for the locally verified Bubble Buffs 5.2.3. No dependency on its binary.</summary>
internal static class PsionicAutoBuffBubble
{
    // The verified build's loaded assembly identity; also works if UMM loads a cached copy from bytes.
    private static readonly Guid SupportedModule = new("0439d078-9e75-4cb1-bcf4-13be7c67277b");
    private sealed record Effect(string BuffId, bool Long = true);
    private sealed record Queued(AbilityData Ability, TargetWrapper Target);
    private static readonly Dictionary<string, Effect> Effects = new(StringComparer.Ordinal)
    {
        [PsionPowers.Armor] = new(PsionPowers.ArmorBuff),
        [PsionPowers.Vigor] = new(PsionPowers.VigorBuff),
        [PsionM3.Screen] = new(PsionM3.ScreenBuff),
        [PsionM3.Feedback] = new(PsionM3.FeedbackBuff),
        [PsionL1Buffs.Defense] = new(PsionL1Buffs.DefenseBuff),
        [PsionL1Buffs.Thicken] = new(PsionL1Buffs.ThickenBuff),
        [PsionL2Buffs.Conceal] = new(PsionL2Buffs.ConcealBuff),
        [PsionL2Buffs.Foresee] = new(PsionL2Buffs.ForeseeBuff),
        [PsionL3Buffs.Conceal] = new(PsionL3Buffs.ConcealBuff, false),
        [PsionL4Buffs.Freedom] = new(PsionL4Buffs.FreedomBuff),
        [PsionL4Buffs.Inertial] = new(PsionL4Buffs.InertialBuff),
        [PsionL5.Resistance] = new(PsionL5.ResistanceBuff),
        [PsionL5.Seeing] = new(PsionL5.SeeingBuff),
        [PsionL7.MindBlank] = new(PsionL7.MindBlankBuff),
        [PsionL8.Blank] = new("7d58979ad3ed4aebafde136e571d8102"),
        [PsionL8.Metabolism] = new("7d58979ad3ed4aebafde136e571d8104"),
    };

    private static FieldInfo effectCache, nameCache, emptyEffect, taskAbility, taskTarget;
    private static MethodInfo settingsPath;
    private static bool saveGuardInstalled;
    private static bool warnedStorage;
    private static Type effectInterface;
    private static ConstructorInfo combinedCtor, longCtor, shortCtor;
    private static bool patched;

    internal static void Configure()
    {
        if (Main.HarmonyInstance == null) return;
        var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a =>
            !a.IsDynamic && a.GetName().Name == "BubbleBuffs" && a.ManifestModule.ModuleVersionId == SupportedModule);
        if (assembly == null) return;
        // Recovery of Bubble's own window must not depend on successful psionic discovery.
        InstallStorageGuard(assembly);
        if (patched) return;
        try { InstallPsionicBridge(assembly); }
        catch (Exception error) {
            Main.Log?.Warning("[Psionics] Bubble Buffs psionic bridge skipped: " + error.GetBaseException().Message);
        }
    }

    private static void InstallStorageGuard(Assembly assembly)
    {
        if (saveGuardInstalled) return;
        var controller = assembly.GetType("BubbleBuffs.BubbleBuffSpellbookController", false);
        var state = assembly.GetType("BubbleBuffs.BufferState", false);
        if (controller == null || state == null) return;
        settingsPath = AccessTools.PropertyGetter(controller, "SettingsPath");
        var save = AccessTools.Method(state, "Save", new[] { typeof(bool) });
        if (settingsPath?.IsStatic != true || settingsPath.ReturnType != typeof(string) || save?.ReturnType != typeof(void))
            return;
        var prefix = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(EnsureSettingsDirectory));
        var finalizer = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(KeepWindowOpenOnStorageError));
        try {
            Main.HarmonyInstance.Patch(save, prefix: new HarmonyMethod(prefix), finalizer: new HarmonyMethod(finalizer));
            saveGuardInstalled = true;
        } catch (Exception error) {
            Main.HarmonyInstance.Unpatch(save, prefix);
            Main.HarmonyInstance.Unpatch(save, finalizer);
            Main.Log?.Warning("[Psionics] Bubble Buffs settings guard skipped: " + error.GetBaseException().Message);
        }
    }

    private static void EnsureSettingsDirectory()
    {
        try {
            if (settingsPath.Invoke(null, null) is not string file || !Path.IsPathRooted(file)) return;
            string name = Path.GetFileName(file);
            string parent = Path.GetDirectoryName(file);
            if (name.StartsWith("bubblebuff-", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(parent), "UserSettings", StringComparison.OrdinalIgnoreCase)
                && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
        } catch (Exception error) {
            // Let Bubble update its in-memory preferences as usual. The finalizer below
            // suppresses owned file I/O failures without suppressing unrelated bugs.
            WarnStorageOnce(error.GetBaseException());
        }
    }

    private static Exception KeepWindowOpenOnStorageError(Exception __exception)
    {
        if (__exception is not (IOException or UnauthorizedAccessException)) return __exception;
        WarnStorageOnce(__exception);
        return null;
    }

    private static void WarnStorageOnce(Exception error)
    {
        if (warnedStorage) return;
        warnedStorage = true;
        Main.Log?.Warning("[Psionics] Bubble Buffs settings could not be saved. The buff window remains usable: " + error.Message);
    }

    private static void InstallPsionicBridge(Assembly assembly)
    {
        Type Required(string name) => assembly.GetType("BubbleBuffs." + name, throwOnError: true);
        var state = Required("BufferState");
        var task = Required("CastTask");
        var taskList = typeof(List<>).MakeGenericType(task);
        effectInterface = Required("IBeneficialEffect");
        var combined = Required("AbilityCombinedEffects");
        var concrete = Required("BuffEffect");
        emptyEffect = AccessTools.Field(combined, "Empty");
        var addBuff = AccessTools.Method(state, "AddBuff");
        var instant = AccessTools.Method(Required("InstantExecutionEngine"), "Cast", new[] { task });
        var animated = AccessTools.Method(Required("AnimatedExecutionEngine"), "CreateSpellCastRoutine", new[] { taskList });
        effectCache = AccessTools.Field(state, "SpellsWithBeneficialBuffs");
        nameCache = AccessTools.Field(state, "SpellNames");
        taskAbility = AccessTools.Field(task, "SpellToCast");
        taskTarget = AccessTools.Field(task, "Target");
        combinedCtor = AccessTools.Constructor(combined, new[] { typeof(IEnumerable<>).MakeGenericType(effectInterface) });
        longCtor = AccessTools.Constructor(concrete, new[] { typeof(Guid) });
        shortCtor = AccessTools.Constructor(concrete, new[] { typeof(ContextActionApplyBuff) });
        if (addBuff?.GetParameters() is not { Length: 10 } args || args[2].ParameterType != typeof(AbilityData)
            || instant?.ReturnType != typeof(RuleCastSpell) || animated?.ReturnType != typeof(IEnumerator)
            || effectCache == null || nameCache == null || taskAbility?.FieldType != typeof(AbilityData)
            || taskTarget?.FieldType != typeof(TargetWrapper) || emptyEffect?.FieldType != typeof(bool)
            || combinedCtor == null || longCtor == null || shortCtor == null) {
            Main.Log?.Warning("[Psionics] Bubble Buffs 5.2.3 compatibility skipped: unexpected native interface.");
            return;
        }

        var harmony = Main.HarmonyInstance;
        var scan = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(DescribeEffect));
        var fast = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(HandleInstantPsionicCast));
        var queue = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(SeparatePsionicCasts));
        var finish = AccessTools.Method(typeof(PsionicAutoBuffBubble), nameof(AppendPsionicCasts));
        try
        {
            harmony.Patch(addBuff, prefix: new HarmonyMethod(scan));
            harmony.Patch(instant, prefix: new HarmonyMethod(fast));
            harmony.Patch(animated, prefix: new HarmonyMethod(queue), postfix: new HarmonyMethod(finish));
            // Bubble's ordinary ability queue does not know about PP. It may pick a
            // provider and target, but only the game's native cast spends the pool.
            patched = true;
            Main.Log?.Log("[Psionics] Bubble Buffs 5.2.3 compatibility active (PP settled by the native cast).");
        }
        catch
        {
            harmony.Unpatch(addBuff, scan);
            harmony.Unpatch(instant, fast);
            harmony.Unpatch(animated, queue);
            harmony.Unpatch(animated, finish);
            throw;
        }
    }

    // Populate Bubble's read-only effect classification, not the actual ability action list.
    // This includes no extra executable actions and never adds a buff to any unit.
    private static void DescribeEffect(AbilityData __2)
    {
        if (!patched) return;
        try
        {
            if (__2?.Blueprint == null || __2.Blueprint.HasVariants
                || __2.SourceItem != null || __2.Blueprint.StickyTouch != null) return;
            Effect info;
            if (PsionicAbilityAdapter.Mark(__2) is { } mark && Effects.TryGetValue(mark.PowerId, out var power)) {
                info = power;
            } else if (__2.Blueprint.GetComponent<ThreeRShapeSpellRestriction>() is { } form &&
                ThreeRPolymorphSpells.SelectedParent(__2) != null &&
                form.IsAbilityRestrictionPassed(__2)) {
                info = new Effect(ThreeRShapeRuntime.StableGuid("buff", form.Tier, form.FormId));
            } else return;
            if (effectCache.GetValue(null) is not IDictionary cache || nameCache.GetValue(null) is not IDictionary names) return;
            Guid ability = Guid.Parse(__2.Blueprint.AssetGuid.ToString());
            // A prior scan can cache a negative result before this bridge is active.
            // Preserve any real native effect entries; correct only cached empty powers.
            if (cache.Contains(ability) && cache[ability] is { } prior
                && emptyEffect.GetValue(prior) is false) return;
            var buff = BlueprintTool.GetRef<BlueprintBuffReference>(info.BuffId);
            if (buff.Get() == null) return;
            var sample = info.Long
                ? longCtor.Invoke(new object[] { Guid.Parse(info.BuffId) })
                : shortCtor.Invoke(new object[] { new ContextActionApplyBuff {
                    m_Buff = buff, DurationValue = new ContextDurationValue { Rate = DurationRate.Rounds }
                } });
            var effects = Array.CreateInstance(effectInterface, 1);
            effects.SetValue(sample, 0);
            cache[ability] = combinedCtor.Invoke(new object[] { effects });
            names[ability] = __2.Name;
        }
        catch (Exception error)
        {
            Main.Log?.Warning("[Psionics] Bubble Buffs discovery was skipped: " + error.Message);
        }
    }

    // Use the actual fast engine entry point; do not append commands after its coroutine.
    // Keep ordinary spells on the original Bubble path, including their slot handling.
    private static bool HandleInstantPsionicCast(object __0, ref RuleCastSpell __result)
    {
        if (!patched || __0 == null) return true;
        var ability = (AbilityData)taskAbility.GetValue(__0);
        if (PsionicAbilityAdapter.Mark(ability) is not { } marker) return true;
        try {
            var target = (TargetWrapper)taskTarget.GetValue(__0);
            if (Effects.ContainsKey(marker.PowerId) && CanQueue(ability, target))
                __result = PsionicHarmonyPatches.CastQueuedBeneficialPower(ability, target);
        } catch (Exception error) {
            Main.Log?.Warning("[Psionics] Bubble Buffs instant power skipped: " + error.GetBaseException().Message);
        }
        return false;
    }

    // Animated casting still uses ordinary native commands.
    private static void SeparatePsionicCasts(object[] __args, out List<Queued> __state)
    {
        __state = null;
        if (!patched || __args[0] is not IList input || input.Count == 0) return;
        var normal = (IList)Activator.CreateInstance(input.GetType());
        var psionic = new List<Queued>();
        bool found = false;
        foreach (var item in input)
        {
            if (item == null) continue;
            var ability = (AbilityData)taskAbility.GetValue(item);
            if (PsionicAbilityAdapter.Mark(ability) is not { } marker)
            {
                normal.Add(item);
                continue;
            }
            found = true;
            if (!Effects.ContainsKey(marker.PowerId)) continue;
            var target = (TargetWrapper)taskTarget.GetValue(item);
            if (CanQueue(ability, target))
                psionic.Add(new Queued(ability, target));
        }
        if (!found) return;
        __args[0] = normal;
        __state = psionic;
    }

    private static void AppendPsionicCasts(List<Queued> __state, ref IEnumerator __result)
    {
        if (__state is { Count: > 0 }) __result = Run(__result, __state);
    }

    // Only check that the saved target and caster are still present and friendly.
    // OnStart uses the caster's live augment and Overchannel settings, validates
    // range and target, and reserves PP through the same path as manual casting.
    private static bool CanQueue(AbilityData ability, TargetWrapper target)
    {
        var caster = ability?.Caster?.Unit;
        var unit = target?.Unit;
        try
        {
            return ability?.Blueprint != null && ability.SourceItem == null && ability.SourceItemForTouch == null
                && caster is { IsInGame: true, IsPlayerFaction: true } && unit is { IsInGame: true }
                && !caster.State.IsDead && !unit.State.IsDead && !caster.IsInCombat && !unit.IsInCombat
                && (ReferenceEquals(caster, unit) || caster.IsAlly(unit));
        }
        catch (Exception error)
        {
            Main.Log?.Warning("[Psionics] Bubble Buffs could not read a queued target: " + error.Message);
            return false;
        }
    }

    private static IEnumerator Run(IEnumerator normal, List<Queued> queued)
    {
        // Yield the original Unity coroutine, retaining its own delays and error handling.
        if (normal != null) yield return normal;
        foreach (var item in queued)
        {
            if (!CanQueue(item.Ability, item.Target))
                continue;
            var caster = item.Ability.Caster.Unit;
            UnitUseAbility command;
            try
            {
                command = UnitUseAbility.CreateCastCommand(item.Ability, item.Target) as UnitUseAbility;
                if (command == null) continue;
                caster.Commands.Run(command);
            }
            catch (Exception error)
            {
                Main.Log?.Warning("[Psionics] Bubble Buffs native command was skipped: " + error.Message);
                continue;
            }
            float until = Time.realtimeSinceStartup + 30f;
            while (!command.IsFinished && caster.Commands.ContainsOrQueued(command))
            {
                // Do not wait forever or replace an existing cast if the game pauses, changes area, or combat starts.
                if (!caster.IsInGame || caster.State.IsDead || caster.IsInCombat || Time.realtimeSinceStartup >= until)
                    yield break;
                yield return null;
            }
        }
    }
}
#endif
