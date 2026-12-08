using System;
using Kingmaker;
using UnityEngine;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionicsEngine {
#if QQYX_TRAINING_DUMMY
    internal static readonly bool DiagnosticsEnabled =
        Environment.GetEnvironmentVariable("QQYX_PSIONICS_DIAGNOSTICS") == "1";
#else
    internal static readonly bool DiagnosticsEnabled = false;
#endif

    public static void Configure() {
        PsionicAbilityAdapter.RegisterAdditionalPoints(PsionPowerLink.RacialPP);
#if QQYX_TRAINING_DUMMY
        if (DiagnosticsEnabled) DiagnosticPower.Configure();
#endif
    }

    public static void DrawDiagnostics() {
#if QQYX_TRAINING_DUMMY
        if (!DiagnosticsEnabled || DiagnosticPower.Grant == null) return;
        var unit = Game.Instance?.Player?.MainCharacter.Value;
        if (unit == null) return;
        if (GUILayout.Button("授予 M1 灵能诊断能力")) DiagnosticPower.GrantTo(unit);
        var pool = unit.Get<UnitPartPsionicPool>();
        if (pool != null) GUILayout.Label($"PP {pool.Current}/{pool.Maximum} ({pool.Available})");
#endif
    }
}
