#if QQYX_3R_112
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Abilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Blueprints.References;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.DLC;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Newtonsoft.Json;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion;

internal static class Anyspell {
    internal const string MagicDomainList = "f997258a28a9e5f4192d973433edec5f";
    internal const string OrdinaryId = "513caf3616914f388583f2b7bbcf1ee1",
        GreaterId = "513caf3616914f388583f2b7bbcf1ee2",
        OrdinaryWindow = "513caf3616914f388583f2b7bbcf1ee3",
        GreaterWindow = "513caf3616914f388583f2b7bbcf1ee4";
    internal const int WindowSeconds=120;
    private const int OrdinaryRank=3, GreaterRank=6;
    private static BlueprintBuff ordinaryWindow, greaterWindow;
    internal static BlueprintAbility OrdinarySpell { get; private set; }
    internal static BlueprintAbility GreaterSpell { get; private set; }
    private static BlueprintSpellList[] arcaneLists;
    private sealed record CopyChoice(ItemEntity Item, BlueprintAbility Spell, Spellbook Book, int Level, Buff Window);
    private static readonly Func<CopyScroll,ItemEntity,BlueprintAbility> Extract =
        AccessTools.MethodDelegate<Func<CopyScroll,ItemEntity,BlueprintAbility>>(
            AccessTools.Method(typeof(CopyScroll),"ExtractSpell",new[]{typeof(ItemEntity)}));

    private static readonly Action<Spellbook,int,BlueprintSpellList,BlueprintAbility> AddSpecial =
        AccessTools.MethodDelegate<Action<Spellbook,int,BlueprintSpellList,BlueprintAbility>>(
            AccessTools.Method(typeof(Spellbook),"AddSpecial",new[]{typeof(int),typeof(BlueprintSpellList),typeof(BlueprintAbility)}));

    internal static void Configure() {
        if(OrdinarySpell!=null && GreaterSpell!=null)return;
        var icon = IconLoader.Load("Art2026/anyspell.png");
        var greaterIcon = IconLoader.Load("Art2026/greater_anyspell.png");
        if(OrdinarySpell==null) {
            ordinaryWindow=MakeWindow(false,icon);
            OrdinarySpell=MakeSpell(false,icon);
        }
        if(GreaterSpell==null) {
            greaterWindow=MakeWindow(true,greaterIcon);
            GreaterSpell=MakeSpell(true,greaterIcon);
        }
        Main.Log?.Log("[3R Anyspell] Registered 3rd and 6th rank in the native Magic domain.");
    }

    private static BlueprintBuff MakeWindow(bool greater,UnityEngine.Sprite icon) {
        var key=greater?"Greater":"Ordinary";
        return BuffConfigurator.New("QqyxAnyspell.Window."+key,greater?GreaterWindow:OrdinaryWindow)
            .SetDisplayName(PsionClass.L("Anyspell.Window."+key,greater?"Greater Anyspell: Scribe a Scroll":"Anyspell: Scribe a Scroll",
                greater?"高等任意法术：抄录卷轴":"任意法术：抄录卷轴"))
            .SetDescription(PsionClass.L("Anyspell.Window.Desc."+key,
                greater?"Right-click one eligible arcane scroll (up to rank 5) and choose Copy to learn it as a rank 6 divine spell."
                    :"Right-click one eligible arcane scroll (up to rank 2) and choose Copy to learn it as a rank 3 divine spell.",
                greater?"右键一张不超过 5 环的可用奥术卷轴并选择抄录，将其学为 6 环神术。"
                    :"右键一张不超过 2 环的可用奥术卷轴并选择抄录，将其学为 3 环神术。"))
            .SetIcon(icon).OnConfigure(b=>b.Stacking=StackingType.Replace)
            .AddComponent(new QqyxAnyspellWindow()).Configure();
    }

    private static BlueprintAbility MakeSpell(bool greater,UnityEngine.Sprite icon) {
        var key=greater?"Greater":"Ordinary";
        int rank=greater?GreaterRank:OrdinaryRank;
        return AbilityConfigurator.New("QqyxAnyspell."+key,greater?GreaterId:OrdinaryId)
            .SetDisplayName(PsionClass.L("Anyspell."+key,greater?"Greater Anyspell":"Anyspell",greater?"高等任意法术":"任意法术"))
            .SetDescription(PsionClass.L("Anyspell.Desc."+key,
                $"For 2 minutes you may copy one arcane scroll of rank {rank-1} or lower from your inventory. Copying consumes the scroll and permanently learns its spell as a rank {rank} divine spell in the spellbook that cast this spell. Prepare it in ordinary slots, not domain slots.",
                $"在 2 分钟内，你可以从背包抄录一张不超过 {rank-1} 环的奥术卷轴。抄录消耗卷轴，并将其作为 {rank} 环神术永久加入施放本法术的法术书。抄入的法术使用普通法术位，不占用领域位。"))
            .SetIcon(icon).SetType(AbilityType.Spell).SetRange(AbilityRange.Personal).SetCanTargetSelf(true)
            .SetActionType(UnitCommand.CommandType.Standard)
            .AddComponent(new SpellComponent { School=SpellSchool.Transmutation })
            .AddComponent(new QqyxAnyspellRestriction())
            .AddComponent(new AbilityEffectRunAction { Actions=new ActionList { Actions=new GameAction[] {new QqyxAnyspellOpen { Greater=greater }} } })
            .AddToSpellList(rank,BlueprintTool.GetRef<BlueprintSpellListReference>(MagicDomainList))
            .OnConfigure(b=>{
                b.m_AutoUseIsForbidden=true;
                b.SpellResistance=false;
                b.LocalizedDuration=PsionClass.L("Anyspell.TwoMinutes","2 minutes","2 分钟");
            }).Configure();
    }

    internal static bool DivineSource(AbilityData ability) =>
        ability?.SourceItem==null && ability?.Spellbook?.Blueprint is { IsArcane:false };

    internal static void Open(AbilityData ability,UnitEntityData caster,MechanicsContext context,bool greater) {
        if(caster==null || context==null || !DivineSource(ability) || ability.Caster?.Unit!=caster) return;
        var bp=greater?greaterWindow:ordinaryWindow;
        if(bp==null)return;
        var buff=caster.Buffs.AddBuff(bp,context,TimeSpan.FromSeconds(WindowSeconds));
        QqyxAnyspellWindow.SetBook(buff,ability.Spellbook.Blueprint.AssetGuid.ToString());
    }

    private static BlueprintSpellList[] ArcaneLists() {
        if(arcaneLists!=null)return arcaneLists;
        var progression=BlueprintRoot.Instance?.Progression;
        if(progression==null)return Array.Empty<BlueprintSpellList>();
        var lists=new HashSet<BlueprintSpellList>();
        void Add(BlueprintSpellbook book) {
            if(book is { IsArcane:true } && book.SpellList!=null) lists.Add(book.SpellList);
        }
        foreach(var cls in progression.CharacterClasses) {
            if(cls==null)continue;
            Add(cls.Spellbook);
            foreach(var archetype in cls.Archetypes)
                if(archetype!=null)Add(archetype.ReplaceSpellbook);
        }
        if(lists.Count==0)return Array.Empty<BlueprintSpellList>();
        return arcaneLists=lists.ToArray();
    }

    internal static bool ValidPair(int scrollLevel,int destination) =>
        destination is OrdinaryRank or GreaterRank && scrollLevel>=0 && scrollLevel<destination;

    private static bool IsArcaneScroll(BlueprintAbility spell,int level) =>
        ArcaneLists().Any(list=>list.SpellsByLevel.Any(row=>row!=null && row.SpellLevel==level &&
            row.SpellsRefs.Any(x=>x?.Get()==spell)));

    private static bool InventoryOwns(ItemEntity item) =>
        item!=null && item.Count>0 && Game.Instance?.Player?.Inventory is { } inventory && item.Collection==inventory;

    private static bool reportedPickError;
    private static CopyChoice SafePick(CopyScroll copier,ItemEntity item,UnitEntityData actor) {
        try { return Pick(copier,item,actor); }
        catch(Exception ex) {
            // A rejected/modded scroll must never stop the entire inventory.
            if(!reportedPickError) {
                reportedPickError=true;
                Main.Log?.Error("[3R Anyspell] Could not inspect a scroll; native inventory remains available: "+ex);
            }
            return null;
        }
    }

    private static CopyChoice Pick(CopyScroll copier,ItemEntity item,UnitEntityData actor) {
        if((ordinaryWindow==null && greaterWindow==null) || copier==null ||
            actor?.IsInGame!=true || actor.Descriptor?.State is not { IsDead:false, CanAct:true } ||
            !InventoryOwns(item) || item is not ItemEntityUsable usable || usable.Blueprint.Type!=UsableItemType.Scroll)
            return null;
        int rank=usable.Blueprint.SpellLevel;
        var simple=ordinaryWindow==null?null:actor.Buffs.GetBuff(ordinaryWindow);
        var greater=greaterWindow==null?null:actor.Buffs.GetBuff(greaterWindow);
        if(simple==null && greater==null || !ValidPair(rank,GreaterRank))return null;
        var spell=Extract(copier,item);
        if(spell==null || spell.Type!=AbilityType.Spell || spell.IsDlcRestricted() || !IsArcaneScroll(spell,rank))return null;
        CopyChoice Match(Buff window,int dest) {
            if(!ValidPair(rank,dest) || window?.Active!=true || window.IsSuppressed || window.TimeLeft<=TimeSpan.Zero)
                return null;
            var saved=QqyxAnyspellWindow.GetBook(window);
            if(string.IsNullOrEmpty(saved))return null;
            var book=actor.Descriptor.Spellbooks.FirstOrDefault(b=>b.Blueprint is { IsArcane:false } &&
                b.Blueprint.AssetGuid.ToString()==saved);
            return book==null || book.MaxSpellLevel<dest || book.IsKnown(spell)
                ? null : new CopyChoice(item,spell,book,dest,window);
        }
        // If both windows are present, use the cheaper one when it qualifies.
        return Match(simple,OrdinaryRank) ?? Match(greater,GreaterRank);
    }

    private static void SaveCopy(CopyChoice choice) {
        var (item,spell,book,level,window)=choice;
        if(!InventoryOwns(item) || book.IsKnown(spell))return;
        AbilityData learned;
        try {
            learned=book.AddKnown(level,spell,true);
            if(learned==null || !book.IsKnownOnLevel(spell,level)) {
                if(book.IsKnownOnLevel(spell,level)) book.RemoveSpell(spell);
                return;
            }
        } catch(Exception ex) {
            if(book.IsKnownOnLevel(spell,level))book.RemoveSpell(spell);
            Main.Log?.Error("[3R Anyspell] Could not add scroll to the spellbook: "+ex);
            return;
        }
        if(Game.Instance.Player.Inventory.Remove(item,1)==null) {
            book.RemoveSpell(spell);
            return;
        }
        learned.CopiedFromScroll=true;
        window.Remove();
        Main.Log?.Log($"[3R Anyspell] {spell.name} scribed as a rank {level} divine spell.");
    }

    // Native saves keep a cached copy of special known spells. Add only our
    // missing entries to a book that already actually has the Magic domain.
    private static void RefreshExistingMagicDomain(Spellbook book) {
        if(book?.Blueprint is not { IsArcane:false } || OrdinarySpell==null || GreaterSpell==null) return;
        var domain=book.SpecialLists.FirstOrDefault(list=>list?.AssetGuid.ToString()==MagicDomainList);
        if(domain==null)return;
        void Ensure(int rank,BlueprintAbility spell) {
            if(book.MaxSpellLevel>=rank && !book.GetSpecialSpells(rank).Any(a=>a.Blueprint==spell))
                AddSpecial(book,rank,domain,spell);
        }
        Ensure(OrdinaryRank,OrdinarySpell);
        Ensure(GreaterRank,GreaterSpell);
    }
    [HarmonyPatch(typeof(Spellbook),"PostLoad",typeof(UnitDescriptor))]
    private static class RestoreDomainChoices {
        private static void Postfix(Spellbook __instance) {
            try { RefreshExistingMagicDomain(__instance); }
            catch(Exception ex) { Main.Log?.Error("[3R Anyspell] Could not refresh an existing Magic domain book: "+ex); }
        }
    }

    [HarmonyPatch(typeof(CopyScroll),nameof(CopyScroll.CanCopy))]
    private static class Eligibility {
        private static void Postfix(CopyScroll __instance,ItemEntity item,UnitEntityData unit,ref bool __result) {
            if(!__result && (SafePick(__instance,item,unit)!=null ||
                ArchivistVariantScroll.TryPick(__instance,item,unit,out _,out _,out _)))__result=true;
        }
    }
    [HarmonyPatch(typeof(CopyItem),nameof(CopyItem.Copy))]
    private static class Execution {
        private static bool Prefix(CopyItem __instance,ItemEntity item,UnitEntityData unit) {
            if(__instance is not CopyScroll copier)return true;
            if(SafePick(copier,item,unit) is { } choice) {
                SaveCopy(choice);
                return false; // Never let CopyItem remove the scroll a second time.
            }
            if(ArchivistVariantScroll.TryPick(copier,item,unit,out var book,out var child,out var rank)) {
                ArchivistVariantScroll.Copy(copier,item,unit,book,child,rank);
                return false; // This path owns native scroll removal exactly once.
            }
            return copier.CanCopy(item,unit); // Normal legal copying remains native.
        }
    }
}

[TypeId("513caf3616914f388583f2b7bbcf1ee5")]
public sealed class QqyxAnyspellWindow : UnitBuffComponentDelegate<QqyxAnyspellWindow.Memory> {
    public sealed class Memory { [JsonProperty] public string Book; }
    // Inventory probes are not Owlcat fact callbacks. Bind explicitly to
    // this Buff instance rather than the blueprint delegate's ambient Data.
    private static ComponentRuntime RuntimeFor(Buff window) =>
        window is { IsDisposed:false }
            ? window.GetComponentWithRuntime<QqyxAnyspellWindow>().Runtime as ComponentRuntime
            : null;

    internal static string GetBook(Buff window) => RuntimeFor(window)?.MaybeData?.Book;

    internal static void SetBook(Buff window,string book) {
        if(RuntimeFor(window) is { } runtime)runtime.Data.Book=book;
    }
}

public sealed class QqyxAnyspellRestriction : BlueprintComponent,IAbilityRestriction {
    public bool IsAbilityRestrictionPassed(AbilityData ability) => Anyspell.DivineSource(ability);
    public string GetAbilityRestrictionUIText() =>
        PsionClass.Text("Cast from a divine spellbook.","请使用神术法术书施放。");
}

public sealed class QqyxAnyspellOpen : ContextAction {
    public bool Greater;
    public override string GetCaption() => "Open a two-minute scroll-copying window in the casting divine spellbook";
    public override void RunAction() => Anyspell.Open(Context?.SourceAbilityContext?.Ability,Context?.MaybeCaster,Context,Greater);
}
#endif
