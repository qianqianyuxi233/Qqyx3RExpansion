#if QQYX_3R_112
using System.Security.Cryptography;
using System.Text;
using BlueprintCore.Blueprints.Configurators.Items.Equipment;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Loot;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Qqyx3RExpansion.Counterspells;
using Qqyx3RExpansion.Polymorph3R;
using Qqyx3RExpansion.Psionics;
using Qqyx3RExpansion.Reactions;

namespace Qqyx3RExpansion;

internal static class ThreeRScrollVendor {
    internal const int Quantity=99;
    // This is the scroll vendor table used by the war-camp chaplains and
    // Arsinoe in Drezen, not the generic magical gear / jeweler tables.
    internal const string ScrollMerchant="cdd7aa16e900b9146bc6963ca53b8e71";
    internal const string FallbackMerchant="a8c181f20ae888b4aa7227c2903207e4";
    private const string NativeScrollTemplate="63caf94a780472b448f50d0bc183c38f";

    private sealed record Entry(string Root,int Rank,bool LearnOnly=false);
    // Authored, visible spells only. Preserve the listed normal arcane rank
    // where there is an arcane and a divine list entry at different levels.
    private static readonly Entry[] Spells={
        new("a4fe60b668ea405cbf498a2bfd33eab9",1), // Conviction
        new("e1f28a1864b14e87a8f855e2b2aa03f5",2), // Wraithstrike
        new("5058f289d761488888d7aa2c86963b19",2), // Luminous Armor
        new("004d8d71bd2a4e9ca0facbac7ba33893",3), // Arrowsplit
        new("50ce610ce5c943d8bce740bb6f83269d",3), // Mass Conviction
        new("112bfce98e5f4de2b1483a07851b8490",3), // Darkfire
        new("286bad46941d40209891d8c2d4b77750",4), // Recitation; normal cleric rank
        new("b1625f14b8c04c92b75b833f055de6c8",4), // Divine Power 3R
        new("938b3c5058ca4fdca79be8566ad42559",4), // Greater Resistance
        new("a1318d93b7df4643b07cccea8272fb24",4), // Greater Luminous Armor
        new("9271d48631674830922715470dd696d3",4), // Sirine's Grace
        new("975070e0beb8426cb7e0eb4c3416caf6",5), // Draconic Might (arcane)
        new("bc9c691a44df46d2a941f43c2ecf2e97",5), // Lucent Lance (arcane)
        new("c649af6cd90d4606810a2a891c3e6036",6), // Superior Resistance
        new("72c295925052485da5ec82162cefea55",6), // Freezing Glance
        new("219878414d984b218318288a58ebc167",6), // Heartfreeze
        new("8c8c00d9156f4ed3ac9cdd44cc3bc962",6), // Snowsong
        new("e880635150524ab3a79917b8364307b4",7), // Giant Size
        new("bb838551280942f7b6bd61172e851a27",7), // Stun Ray
        new("051daa7ef55049b2acdfd1bcd3a5bc98",8), // Necrotic Empowerment
        new("fece27a8a7de4b7398fb016b9699cd55",9), // Choose Destiny
        new(ReactionSpells.LesserGuid,2,true), new(ReactionSpells.CelerityGuid,4,true),
        new(ReactionGreaterMirrorImage.SpellGuid,4),
        new(CounterspellContent.BattlemagicPerceptionGuid,3),
        new(CounterspellContent.DispelMagicGuid,3),new(CounterspellContent.GreaterDispelMagicGuid,6),
        new(ThreeRPolymorphSpells.AlterGuid,2),new(ThreeRPolymorphSpells.PolymorphGuid,4),
        new(ThreeRPolymorphSpells.DraconicGuid,5),
        new(PsionL6Null.Arcane,6),new(ArcaneTimeStop.SpellGuid,9),
        new(Bardic3R.BardicCourageExtras.BoostSpell,1),new(Bardic3R.BardicCacophony.SpellId,3),
    };
    private static readonly Dictionary<string,BlueprintItemEquipmentUsable> Items=new(StringComparer.Ordinal);
    private static bool ready;

    internal static bool EligibleRoot(string id) =>
        id!=Anyspell.OrdinaryId && id!=Anyspell.GreaterId && !string.IsNullOrEmpty(id);
    internal static int BaseCasterLevel(int rank,int formHD=0) => Math.Max(2*rank-1,formHD);
    internal static int Price(int rank,int casterLevel) => 25*rank*casterLevel;

    internal static void Configure() {
        if(ready)return;
        var reference=BlueprintTool.GetRef<BlueprintItemEquipmentUsableReference>(NativeScrollTemplate);
        var template=reference.Get();
        if(template?.Type!=UsableItemType.Scroll)throw new InvalidOperationException("3R scroll template is not a native scroll.");
        string vendorId=HasMerchant(ScrollMerchant)?ScrollMerchant:FallbackMerchant;
        var vendor=SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(vendorId));
        int count=0, covered=0;
        foreach(var spec in Spells) {
            if(!EligibleRoot(spec.Root))continue;
            try {
                var root=BlueprintTool.Get<BlueprintAbility>(spec.Root);
                if(root?.Type!=AbilityType.Spell) {
                    Main.Log?.Log("[3R Scrolls] No registered player spell for "+spec.Root);
                    continue;
                }
                int made=0;
                foreach(var cast in Variants(root)) {
                    var id=cast.AssetGuid.ToString();
                    if(!Items.TryGetValue(id,out var scroll)){
                        scroll=MakeScroll(reference,root,cast,spec);
                        Items.Add(id,scroll);
                    }
                    vendor.AddComponent(new LootItemsPackFixed {
                        name="$Vendor$QqyxScroll$"+id,
                        m_Item=new LootItem { m_Type=LootItemType.Item,m_Item=scroll.ToReference<BlueprintItemReference>() },
                        m_Count=Quantity,
                    });
                    count++;made++;
                }
                if(made>0)covered++;
            } catch(Exception ex) { Main.Log?.Error("[3R Scrolls] Could not prepare "+spec.Root+": "+ex); }
        }
        vendor.Configure();
        ready=true;
        Main.Log?.Log($"[3R Scrolls] {count} scroll listings for {covered} player spells, {Quantity} each.");
    }

    private static bool HasMerchant(string id) {
        try {return BlueprintTool.Get<BlueprintSharedVendorTable>(id)!=null;}
        catch(Exception){return false;}
    }

    private static IEnumerable<BlueprintAbility> Variants(BlueprintAbility root) {
        if(root.GetComponent<AbilityVariants>() is not { } variants) { yield return root; yield break; }
        foreach(var child in variants.Variants)
            if(child?.Type==AbilityType.Spell && !CounterspellContent.IsDispelCounterVariant(child))
                yield return child;
    }

    private static int RequiredFormHD(BlueprintAbility cast,BlueprintAbility root) {
        if(cast.GetComponent<ThreeRShapeSpellRestriction>() is not { } restriction)return 0;
        if(restriction.Tier!=ThreeRShapeTier.Alter && restriction.Tier!=ThreeRShapeTier.Polymorph)return 0;
        return ThreeRShapeRuntime.Find(restriction.Tier,restriction.FormId)?.HD??0;
    }

    private static BlueprintItemEquipmentUsable MakeScroll(BlueprintItemEquipmentUsableReference template,
        BlueprintAbility root,BlueprintAbility cast,Entry spec) {
        string spell=cast.AssetGuid.ToString();
        string id=ItemGuid(spell);
        int level=BaseCasterLevel(spec.Rank,RequiredFormHD(cast,root));
        var cfg=ItemEquipmentUsableConfigurator.New("Qqyx3RScroll."+cast.name,id)
            .CopyFrom(template,_=>false)
            .SetAbility(cast.ToReference<BlueprintAbilityReference>())
            .SetCost(Price(spec.Rank,level))
            .SetCasterLevel(level)
            .SetSpendCharges(true).SetCharges(1).SetRestoreChargesOnRest(false)
            .OnConfigure(b=>{ b.Type=UsableItemType.Scroll; b.SpellLevel=spec.Rank; b.DC=0; })
            // Native polymorph and dispel scrolls cast one variant but copy the
            // root. This also lets Anyspell classify the canonical source spell.
            .AddComponent(new CopyScroll { name="$CopyScroll$"+spell,m_CustomSpell=root.ToReference<BlueprintAbilityReference>() });
        if(spec.LearnOnly)
            cfg.SetDescriptionText(PsionClass.L("Qqyx3RScroll.LearningOnly."+spell,
                "For copying into a spellbook only. The learned spell can be used through the Reaction panel.",
                "此卷轴仅供抄录。学会并准备法术后，请在反应面板使用。"));
        return cfg.Configure();
    }

    private static string ItemGuid(string spell) {
        using var sha=SHA256.Create();
        var value=sha.ComputeHash(Encoding.UTF8.GetBytes("Qqyx3R.Scroll."+spell));
        return BitConverter.ToString(value,0,16).Replace("-","").ToLowerInvariant();
    }
}
#endif
