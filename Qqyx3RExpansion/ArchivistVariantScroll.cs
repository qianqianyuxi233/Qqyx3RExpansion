using System;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.DLC;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;

namespace Qqyx3RExpansion;

/// <summary>Only for a normal scroll whose native parent is not on the Archivist list, but whose
/// own casting ability is an explicitly listed variant. Not a global ExtractSpell patch.</summary>
internal static class ArchivistVariantScroll {
    private static readonly AccessTools.FieldRef<CopyScroll,BlueprintAbilityReference> Custom=
        AccessTools.FieldRefAccess<CopyScroll,BlueprintAbilityReference>("m_CustomSpell");
    private static readonly Action<CopyScroll,ItemEntity,UnitEntityData> NativeCopy=
        AccessTools.MethodDelegate<Action<CopyScroll,ItemEntity,UnitEntityData>>(
            AccessTools.Method(typeof(CopyScroll),"DoCopy"));
    private static bool Owned(ItemEntity item)=>item?.Count>0 && Game.Instance?.Player?.Inventory is {} inv && item.Collection==inv;
    internal static bool Eligible(Spellbook book,BlueprintAbility child,BlueprintAbility native,out int rank) {
        rank=-1;
        if(child==null||native==null||child.Type!=AbilityType.Spell||child.Parent is not {} parent||
           native!=parent||child.IsDlcRestricted()||native.IsDlcRestricted()||book?.Blueprint is not {} bp||
           bp.AssetGuid!=ArchivistDivineCatalog.OwnBook||!bp.CanCopyScrolls||
           bp.SpellList is not {} list||list.AssetGuid!=ArchivistDivineCatalog.OwnList||
           book.IsKnown(child)||book.IsKnown(parent)||list.Contains(parent))return false;
        rank=list.GetLevel(child);
        return rank>=0&&rank<=9;
    }
    internal static bool TryPick(CopyScroll copier,ItemEntity item,UnitEntityData actor,out Spellbook book,
                                 out BlueprintAbility child,out int rank) {
        book=null;child=null;rank=-1;
        try {
            if(actor?.Descriptor==null||item is not ItemEntityUsable u||u.Blueprint.Type!=UsableItemType.Scroll||!Owned(item))return false;
            var spell=u.Blueprint.Ability;
            if(spell?.Parent is not {} parent)return false;
            var custom=Custom(copier);var native=custom!=null && custom.Guid!=BlueprintGuid.Empty ? custom.Get() : parent;
            if(native!=parent)return false; // includes unresolved or unrelated custom refs. If custom==child, native already works.
            foreach(var candidate in actor.Descriptor.Spellbooks)
                if(Eligible(candidate,spell,native,out rank)){book=candidate;child=spell;return true;}
        }catch(Exception e){ArchivistDivineCatalog.Warn("scroll-check","跳过不能识别的卷轴："+e.Message);}
        return false;
    }
    internal static void Copy(CopyScroll copier,ItemEntity item,UnitEntityData actor,Spellbook book,BlueprintAbility child,int rank) {
        if(!Owned(item)||book.IsKnown(child))return;
        AbilityData learned=null;
        try { learned=book.AddKnown(rank,child,true); }
        catch(Exception e) {
            // A third-party learn-spell event can throw after native AddKnown already committed.
            // Charge for a successfully written spell, but never spend for a failed/no-op learning attempt.
            ArchivistDivineCatalog.Warn("scroll-add","抄写回调异常，按实际写入结果处理："+e.Message);
        }
        var written=book.GetKnownSpells(rank).FirstOrDefault(a=>a.Blueprint==child);
        if((learned??written)==null || !book.IsKnownOnLevel(child,rank)) {
            if(written!=null||book.IsKnownOnLevel(child,rank))book.RemoveSpell(child);
            return;
        }
        (learned??written).CopiedFromScroll=true;
        // Any other eligible spellbooks (e.g. wizard with the parent on its list) still receive
        // their own native spell at their own rank. The base CopyItem wrapper is bypassed, not run twice.
        try {NativeCopy(copier,item,actor);}
        catch(Exception e){ArchivistDivineCatalog.Warn("other-scroll","本次卷宗抄录已成功；其他法术书的原版抄录异常："+e.Message);}
        copier.RemoveItem(item,actor); // honor Hand of Magus Dan; never call Inventory.Remove a second time.
    }
}

