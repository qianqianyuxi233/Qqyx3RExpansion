using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using QqyxCore.UI;
using UnityEngine;

namespace Qqyx3RExpansion.Spellthief;

/// <summary>UI-only adapter: rules, saved actor state, candidates and native actions
/// belong to the runtime. No game facts are created or consumed by this presenter.</summary>
internal static partial class SpellthiefPanel {
    internal enum Method {
        Disabled, Auto, Spell, Effect, Resistance, SpellLike, Supernatural, Basic, SpellResistance
    }
    internal enum Preference { HighCasterLevel, Permanent, Innate }
    internal enum Element { Auto, Acid, Cold, Electricity, Fire, Sonic }
    internal enum Basic { Auto, BAB, Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma, AllSaves }
    internal enum Bucket { Castable, Temporary, Permanent }

    internal sealed record Hand(Method Method, Element Element = Element.Auto, Basic Basic = Basic.Auto);

    /// <summary>Mutable controls are actor-specific and written together only through the backend.
    /// A fresh IReadOnlyList must be used when changing AllowedMethods.</summary>
    internal sealed record Configuration(
        bool Enabled, Hand First, Hand Second, Preference Preference,
        IReadOnlyList<Method> AllowedMethods, bool Fallback, int Budget, bool AutoAbsorb=true);

    /// <summary>One already owned entry, keyed by its durable transaction/instance ID, not a blueprint NAME.
    /// SourceKind should distinguish spell, innate Sp/Su, temporary transfer, etc. Remaining and Status
    /// are current display strings only. Null CL/DC/rank means unknown or not applicable, never zero.
    /// CanInvokeFromPanel must be true only for a proven native targeting route that does not pre-spend.
    /// CanSwift/CanStandard are the corresponding actual usable action statuses, not merely nominal eligibility.
    /// CanConvertKnownSpell denotes an implemented native conversion route for this specific item.</summary>
    internal sealed record Loot(
        string Id, Bucket Bucket, string Name, Sprite Icon = null,
        string Source = null, string SourceKind = null, int? CL = null, int? DC = null,
        int? Rank = null, int? Uses = null, string Remaining = null,
        string Action = null, string Outcome = null, string Status = null, bool Ready = false,
        bool CanSwift = false, bool CanInvokeFromPanel = false, string DisabledReason = null,
        string NativeHint = null, string SwiftHint = null, bool Innate = false,
        bool CanStandard = true, bool CanConvertKnownSpell = false);

    /// <summary>Read is a cheap snapshot of THIS actor, not a scan of enemies or all blueprints.
    /// Revisions should only increment for structural changes. Advance Remaining text independently.
    /// EnabledMethods lists currently implemented/unlocked methods (never the selector Auto/Disabled).
    /// BudgetCap is the settings limit, SneakDice the current per-hit estimate; neither is an expendable reserve.
    /// Capacity is in half-ring units. Loot/EnabledMethods may be empty; never expose unvalidated enemy choices.</summary>
    internal sealed record Snapshot(
        int Level, int SneakDice, int BudgetCap, int UsedHalfUnits, int CapacityHalfUnits,
        bool DoubleUsed, Configuration Config, IReadOnlyList<Method> EnabledMethods,
        IReadOnlyList<Loot> Loot, long ConfigRevision = 0, long LootRevision = 0,
        long ContextRevision = 0, string LastResult = null, string LastLootId = null);

    internal interface IBackend {
        bool Visible(UnitEntityData unit);
        Snapshot Read(UnitEntityData unit);
        bool TryUpdate(UnitEntityData unit, long expectedConfigRevision, Configuration next, out string reason);
        bool TryUse(UnitEntityData unit, string lootId, long expectedLootRevision, bool swift, out string reason);
    }

    private static IDisposable registration;
    private static IBackend backend;
    internal const string PageId = "qqyx3r.spellthief";

    /// <summary>Main-thread registration. Reattaching the same backend is idempotent.</summary>
    internal static void Attach(IBackend state) {
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (registration != null) {
            if (ReferenceEquals(state, backend)) return;
            throw new InvalidOperationException("Spellthief page already registered.");
        }
        backend = state;
        try {
            registration = PanelPages.Register(PageId, L("Spellthief", "盗法"), Mount, 230,
                u => backend?.Visible(u) == true);
        } catch { backend = null; throw; }
    }

    internal static void Detach() {
        var old = registration;
        registration = null;
        backend = null;
        old?.Dispose();
    }

    internal static string L(string en, string zh) => Kingmaker.Localization.LocalizationManager.CurrentLocale ==
        Kingmaker.Localization.Shared.Locale.zhCN ? zh : en;

    private static void Mount(PageContext page) {
        var current = backend;
        if (current == null || page?.Unit == null) return;
        new Ledger(page, current).Open();
    }
}
