#if QQYX_3R_112
using Qqyx3RExpansion.NineSwords;
using System.Runtime.CompilerServices;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Blueprints.Configurators.UnitLogic.ActivatableAbilities;
using BlueprintCore.Blueprints.CustomConfigurators.UnitLogic.Buffs;
using BlueprintCore.Utils;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Buffs;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.ActivatableAbilities.Restrictions;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Alignments;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Components;
using Qqyx3RExpansion.Psionics;

namespace Qqyx3RExpansion.Bardic3R;

internal static class ThreeRBardic {
    internal const string Words = "919db2605fb440cc884e080775bd5080";
    internal const string WordsToggle = "919db2605fb440cc884e080775bd5081";
    internal const string WordsBuff = "919db2605fb440cc884e080775bd5082";
    internal const string FireFeat = "919db2605fb440cc884e080775bd5083";
    internal const string FireToggle = "919db2605fb440cc884e080775bd5084";
    internal const string Courage = "5250fe10c377fdb49be449dfe050ba70";
    internal const string Competence = "430ab3bb57f2cfc46b7b3a68afd4f74e";
    internal const string Greatness = "be36959e44ac33641ba9e0204f3d227b";
    internal const string Heroics = "a4ce06371f09f504fa86fcf6d0e021e4";
    internal const string Fascinate = "993908ad3fb81f34ba0ed168b7c61f58";
    internal const string CourageEffect = "6d6d9e06b76f5204a8b7856c78607d5d";
    internal const string CourageMythic = "c3b8fe0f71eb4744b2a544aa2261a97a";
    internal const string CompetenceEffect = "1fa5f733fa1d77743bf54f5f3da5a6b1";
    internal const string CompetenceMythic = "dacfe0c89faf4658b0dd6e1325d5b7e9";
    internal const string GreatnessEffect = "ec38c2e60d738584983415cb8a4f508d";
    internal const string HeroicsEffect = "1bf7ed0b96c6433c8c6763b429fec784";
    internal const string FascinateArea = "a4fc1c0798359974e99e1d790935501d";
    internal const string Bard = "772c83a25e2268e448e841dcd548235f";
    private const string InspireCourageFeat = "acb4df34b25ca9043a6aba1a4c92bc69";
    private const string DragonsDisciple = "72051275b1dbb2d42ba9118237794f7c";
    private const string DragonbloodShifter = "2d5b06e413a9408cbd5bb999b5a4cc4a";

    private static BlueprintBuff wordsState;
    private static BlueprintCharacterClass bardClass;
    private static BlueprintCharacterClass discipleClass;
    private static BlueprintArchetype shifterArchetype;
    internal static bool Ready;
    private static readonly Dictionary<string,string> NativeSongAreas = new(StringComparer.Ordinal);

    internal static string Id(BlueprintScriptableObject bp) => bp?.AssetGuid.ToString();
    internal static bool Good(UnitEntityData u) =>
        u != null && u.Descriptor.Alignment.ValueRaw.HasComponent(AlignmentComponent.Good);

    internal static void Configure() {
        if (Ready) return;
        var courage = BlueprintTool.Get<BlueprintActivatableAbility>(Courage);
        var heroics = BlueprintTool.Get<BlueprintActivatableAbility>(Heroics);
        var wordsIcon = IconLoader.Load("bard_words_creation.png");
        var wordsActionIcon = IconLoader.Load("Art2026/bard_words_toggle.png");
        var dragonfireIcon = IconLoader.Load("bard_dragonfire_inspiration.png");
        var fireActionIcon = IconLoader.Load("Art2026/bard_fire_song_toggle.png");
        bardClass = BlueprintTool.Get<BlueprintCharacterClass>(Bard);
        discipleClass = BlueprintTool.Get<BlueprintCharacterClass>(DragonsDisciple);
        shifterArchetype = BlueprintTool.Get<BlueprintArchetype>(DragonbloodShifter);
        var wn = PsionClass.L("Bardic3R.Words.Name","Words of Creation","创生圣言");
        var wd = PsionClass.L("Bardic3R.Words.Desc",
            "You have learned fragments of the words that shaped the world. While you are good, you may enable or disable Words of Creation as a free action. If enabled when you begin a performance:\nInspire Courage: double the bonuses to attacks, weapon damage, and saves against charm and fear. You take 1d4 nonlethal damage.\nInspire Competence: double the competence bonus to skills. You take 3d4 nonlethal damage.\nInspire Greatness: double its temporary hit points and bonuses to attacks and Fortitude. You take 9d4 nonlethal damage.\nInspire Heroics: double its saving throw and dodge AC bonuses. You take 15d4 nonlethal damage.\nThe cost applies once when the performance begins.",
            "你学到了创造世界时使用的只言片语。善良阵营的你可以用自由动作启用或关闭创生圣言。启用后，开始以下演奏时获得对应效果：\n激发勇气：攻击检定、武器伤害以及对抗魅惑与恐惧的豁免加值翻倍。你受到 1d4 点非致命伤害。\n激发才能：技能检定的表现加值翻倍。你受到 3d4 点非致命伤害。\n激发卓越：临时生命值、攻击及强韧豁免加值翻倍。你受到 9d4 点非致命伤害。\n激发英勇：豁免加值与 AC 的闪避加值翻倍。你受到 15d4 点非致命伤害。\n每次开始演奏时只支付一次代价。");
        wordsState = BuffConfigurator.New("Qqyx3R.WordsOfCreationMode", WordsBuff)
            .SetDisplayName(wn).SetDescription(wd).SetIcon(wordsActionIcon)
            .Configure();
        ActivatableAbilityConfigurator.New("Qqyx3R.WordsOfCreationToggle", WordsToggle)
            .SetDisplayName(wn).SetDescription(wd).SetIcon(wordsActionIcon)
            .SetBuff(BlueprintTool.GetRef<BlueprintBuffReference>(WordsBuff))
            .SetGroup(ActivatableAbilityGroup.None).SetActivationType(AbilityActivationType.Immediately)
            .SetActivateWithUnitCommand(UnitCommand.CommandType.Free)
            .SetIsOnByDefault(false).SetDeactivateIfCombatEnded(false)
            .AddComponent(new GoodWordsOnly()).Configure();
        FeatureConfigurator.New("Qqyx3R.WordsOfCreation", Words).SkipAddToSelections()
            .SetDisplayName(wn).SetDescription(wd).SetIcon(wordsIcon).SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteStatValue(StatType.Intelligence,15).AddPrerequisiteStatValue(StatType.Charisma,15)
            .AddPrerequisiteAlignment(AlignmentMaskType.Good)
            .AddComponent(new BardicBaseWill())
            .AddComponent(new AddFacts { m_Facts = new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(WordsToggle)} })
            .Configure();

        BardicDragonHeritage.Configure();
        var fn = PsionClass.L("Bardic3R.Fire.Name","Dragonfire Inspiration","龙火鼓舞");
        var fd = PsionClass.L("Bardic3R.Fire.Desc",
            "When you begin Inspire Courage, you can choose Dragonfire Inspiration instead. Affected allies keep the saving throw bonus but receive no attack or weapon damage bonuses from this performance. For each point of attack bonus the performance would normally provide, an affected ally's weapon hits instead deal an extra 1d6 energy damage. The type follows your chosen Draconic Heritage or existing draconic bloodline; if neither specifies a type, use fire. This performance shares the action and daily rounds of Inspire Courage.",
            "开始激发勇气时，你可以改为选择龙火鼓舞。受影响的盟友保留原有豁免加值，但不获得这次演奏的攻击检定和武器伤害加值。激发勇气原本每提供 1 点攻击加值，盟友的武器命中就额外造成 1d6 点能量伤害。伤害类型取决于你选择的龙之血脉或已有的龙族血脉；没有明确血脉类型时为火焰。此演奏沿用激发勇气的启动动作，消耗同一个演奏轮数池。");
        // Same native aura, cost, lingering behavior and activation group. The root context
        // identifies the alternate toggle all the way down to each recipient buff.
        var normalCourage=BlueprintTool.Get<BlueprintActivatableAbility>(Courage);
        var fireToggle=ActivatableAbilityConfigurator.New("Qqyx3R.DragonfireInspirationToggle",FireToggle)
            .CopyFrom(normalCourage.ToReference<BlueprintActivatableAbilityReference>(),_=>false)
            .SetDisplayName(fn).SetDescription(fd).SetIcon(fireActionIcon).SetIsOnByDefault(false);
        foreach(var component in normalCourage.ComponentsArray)
            fireToggle.AddComponent((BlueprintComponent)AccessTools.Method(typeof(object),"MemberwiseClone").Invoke(component,null));
        fireToggle.Configure();
        FeatureConfigurator.New("Qqyx3R.DragonfireInspiration", FireFeat).SkipAddToSelections()
            .SetDisplayName(fn).SetDescription(fd).SetIcon(dragonfireIcon).SetGroups(FeatureGroup.Feat)
            .AddPrerequisiteStatValue(StatType.Charisma,11)
            .AddPrerequisiteFeature(BlueprintTool.GetRef<BlueprintFeatureReference>(InspireCourageFeat))
            .AddComponent(new BardicDragonblood())
            .AddComponent(new AddFacts { m_Facts = new[]{BlueprintTool.GetRef<BlueprintUnitFactReference>(FireToggle)} })
            .Configure();

        FeatPools.AddToBasicFeats(BlueprintTool.GetRef<BlueprintFeatureReference>(Words),
            BlueprintTool.GetRef<BlueprintFeatureReference>(FireFeat),
            BlueprintTool.GetRef<BlueprintFeatureReference>(BardicDragonHeritage.SelectionId));
        foreach (string id in new[]{Courage,Competence,Greatness,Heroics,Fascinate}) {
            var toggle=BlueprintTool.Get<BlueprintActivatableAbility>(id);
            foreach (var source in toggle.Buff.GetComponents<AddAreaEffect>())
                if (Id(source.AreaEffect) is { } area && !NativeSongAreas.ContainsKey(area))
                    NativeSongAreas.Add(area,id);
        }
        Ready = true;
    }

    internal static int BardLevel(UnitEntityData u) =>
        u?.Descriptor.Progression.GetClassLevel(bardClass) ?? 0;
    internal static bool HasDragonblood(UnitDescriptor u) {
        if (u == null) return false;
        if (BardicDragonHeritage.QualifiedElement(u).HasValue) return true;
        if (discipleClass != null && u.Progression.GetClassLevel(discipleClass) > 0) return true;
        if (shifterArchetype != null &&
            u.Progression.Classes.Any(c => c.Archetypes.Contains(shifterArchetype))) return true;
        // Stock and Fey/Crossblooded/Seeker variants use the same BP name family.
        return u.Progression.Features.Enumerable.Any(f => f.Blueprint?.name is { } n &&
            (n.IndexOf("BloodlineDraconic",StringComparison.OrdinalIgnoreCase)>=0 ||
             n.StartsWith("BloodragerDragon",StringComparison.OrdinalIgnoreCase) && n.EndsWith("Bloodline",StringComparison.OrdinalIgnoreCase)));
    }

    private const AbilitySharedValue SnapshotSlot = AbilitySharedValue.DungeonBoonValue;
    private const int Marker = 0x31571000;
    private const int HolyFlag = 1;
    private const int VestFlag = 2;
    private const int HeartFlag = 32;
    private const int BoostFlag = 64;
    private const int BadgeFlag = 128;
    private const int ExtraSongMask = HeartFlag | BoostFlag | BadgeFlag;
    private const string FrighteningTuneArea = "55c526a79761a3c48a3cc974a09bfef7";
    private static bool IsPacked(int value) => (value & ~255) == Marker;
    private static int ExtraSongFlags(MechanicsContext ctx) =>
        ctx?.Root is { } root && IsPacked(root[SnapshotSlot]) ? root[SnapshotSlot] & ExtraSongMask : 0;
    private static bool IsCourageSong(string song)=>song is Courage or FireToggle;
    private static MechanicsContext StrengthenableSong(UnitEntityData caster) {
        if (caster == null) return null;
        // The applied buff has its own blueprint context. The toggle lives in
        // the parent/root context, not in AppliedBuff.Context.AssociatedBlueprint.
        foreach (var ability in caster.ActivatableAbilities.Enumerable) {
            if (!ability.IsOn || !IsCourageSong(CompatibleSong(ability.Blueprint)) ||
                ability.AppliedBuff is not { Active:true, IsSuppressed:false, IsDisposed:false } buff ||
                buff.Context?.Root is not { } root || !ReferenceEquals(root.MaybeCaster,caster) ||
                (ExtraSongFlags(root)&BadgeFlag)!=0) continue;
            return root;
        }
        return null;
    }
    internal static bool CanStrengthenCourage(UnitEntityData caster)=>StrengthenableSong(caster)!=null;
    internal static void StrengthenCourage(UnitEntityData caster) {
        if (StrengthenableSong(caster) is not { } root) return;
        int packed=root[SnapshotSlot];
        root[SnapshotSlot]=(IsPacked(packed)?packed:PackSongSnapshot(0,BardicDragonHeritage.Element.Fire))|BadgeFlag;
        var state=Kingmaker.Game.Instance?.State;
        if (state==null) return;
        foreach (var unit in state.Units.ToArray()) {
            if (unit==null || !unit.IsInGame) continue;
            var effects=unit.Buffs.Enumerable.Where(effect=>effect.Active && !effect.IsSuppressed &&
                IsCourageEffect(Id(effect.Blueprint)) && ReferenceEquals(effect.Context?.Root,root)).ToArray();
            foreach(var effect in effects) if(!effect.IsDisposed && !effect.IsReapplying) effect.Reapply();
        }
    }
    private static int SongResourceBonus(MechanicsContext ctx,bool courage) =>
        AdditiveSongBonus(ExtraSongFlags(ctx),courage);
    internal static int AdditiveSongBonus(int flags,bool courage) =>
        ((flags&HeartFlag)!=0 ? 1 : 0)
        +(courage && (flags&BoostFlag)!=0 ? 1 : 0)
        +(courage && (flags&BadgeFlag)!=0 ? 1 : 0);
    private static int Flags(MechanicsContext ctx) {
        if (!Ready || ctx?.Root is not { } root) return 0;
        int value = root[SnapshotSlot];
        return IsPacked(value) ? value & 3 : 0;
    }
    internal static int PackSongSnapshot(int flags, BardicDragonHeritage.Element element) =>
        Marker | (flags & 3) | ((int)element << 2);
    internal static BardicDragonHeritage.Element SnapshotElement(int value) {
        if (!IsPacked(value)) return BardicDragonHeritage.Element.Fire;
        int element=(value >> 2) & 7;
        return element <= (int)BardicDragonHeritage.Element.Sonic
            ? (BardicDragonHeritage.Element)element : BardicDragonHeritage.Element.Fire;
    }
    private static bool Holy(MechanicsContext ctx) =>
        (Flags(ctx)&HolyFlag)!=0 && Good(ctx.MaybeCaster);
    private static bool Vest(MechanicsContext ctx) => (Flags(ctx)&VestFlag)!=0;
    private static bool Dragon(MechanicsContext ctx) => Id(ctx?.Root.AssociatedBlueprint)==FireToggle;
    private static bool IsCourageEffect(string id) => id is CourageEffect or CourageMythic or WhiteRavenSong.Morale or WhiteRavenSong.Mythic;
    private static readonly ConditionalWeakTable<RuleAttackRoll, object> DragonRiders = new();

    internal static int HolyDice(string song) => song switch {
        Courage or FireToggle => 1, Competence => 3, Greatness => 9, Heroics => 15, _ => 0,
    };
    private static string CompatibleSong(BlueprintActivatableAbility toggle) {
        string id=Id(toggle);
        if(id==WhiteRavenSong.Toggle)return Courage;
        if (id is Courage or FireToggle or Competence or Greatness or Heroics or Fascinate) return id;
        // Mod variants are compatible if they actually use an unchanged native aura.
        if (toggle.Group!=ActivatableAbilityGroup.BardicPerformance || toggle.Buff==null) return null;
        foreach (var effect in toggle.Buff.GetComponents<AddAreaEffect>())
            if (Id(effect.AreaEffect) is { } area && NativeSongAreas.TryGetValue(area,out string song))
                return song;
        return null;
    }
    internal static int FinalSongBonus(int finishedBonus,bool words) => words ? finishedBonus*2 : finishedBonus;
    internal static int FascinateBonus(int actualLevel, int vestLevels) =>
        (actualLevel+vestLevels)/2 - actualLevel/2;

    [HarmonyPatch(typeof(BuffCollection), nameof(BuffCollection.AddBuff),
        typeof(BlueprintBuff),typeof(MechanicsContext),typeof(TimeSpan?))]
    private static class SnapshotSong {
        private static void Prefix(BlueprintBuff blueprint, MechanicsContext parentContext, out int __state) {
            __state=0;
            if (!Ready || parentContext?.AssociatedBlueprint is not BlueprintActivatableAbility toggle ||
                toggle.Buff != blueprint || parentContext.ParentContext != null ||
                parentContext.MaybeCaster is not { } caster) return;
            string song = CompatibleSong(toggle);
            if (song is not (Courage or FireToggle or Competence or Greatness or Heroics or Fascinate)) return;
            int flags = 0;
            if (song != Competence && BardLevel(caster)>0 && BardVest.EquippedFeature != null &&
                caster.Descriptor.HasFact(BardVest.EquippedFeature)) flags |= VestFlag;
            if (HolyDice(song) is > 0 and var dice && Good(caster) && caster.Buffs.GetBuff(wordsState)!=null) {
                flags |= HolyFlag;
                __state = dice;
            }
            var element = song == FireToggle ? BardicDragonHeritage.QualifiedElement(caster.Descriptor) : null;
            int extras=BardicCourageExtras.HasHeart(caster) ? HeartFlag : 0;
            if (IsCourageSong(song) && BardicCourageExtras.BoostBuff is { } boost &&
                caster.Buffs.GetBuff(boost) is { Active: true, IsSuppressed: false }) {
                extras |= BoostFlag;
                __state |= 16;
            }
            parentContext[SnapshotSlot]=PackSongSnapshot(flags,element ?? BardicDragonHeritage.Element.Fire)|extras;
        }
        private static void Postfix(Buff __result, int __state) {
            if (__result?.Context?.MaybeCaster is not { } caster) return;
            if ((__state & 16)!=0 &&
                BardicCourageExtras.BoostBuff is { } boost) caster.Buffs.GetBuff(boost)?.Remove();
            int dice = __state & 15;
            if (dice<=0) return;
            var amount=Rulebook.Trigger(new RuleRollDice(caster,new DiceFormula(dice,DiceType.D4))).Result;
            caster.Ensure<PsionL6FireSubdual>().Add(amount);
        }
    }

    [HarmonyPatch(typeof(ContextRankConfig), "GetBaseValue")]
    private static class VestRanks {
        private static void Postfix(ContextRankConfig __instance, MechanicsContext context, ref int __result) {
            if (Id(__instance.OwnerBlueprint)==WhiteRavenSong.Morale && __instance.Type==AbilityRankType.Default)
                __result = WhiteRavenSong.EffectiveLevel(context?.MaybeCaster);
            if (IsCourageEffect(Id(__instance.OwnerBlueprint)) && __instance.Type == AbilityRankType.Default
                && Vest(context)) __result += BardVest.PerformanceLevelBonus;
        }
    }

    // All four songs write their final numeric bonuses through this stock overload.
    // Words operate here, after rank tables, divine/mythic and other additive
    // changes feeding the same modifier. Keep the native typed modifier and THP pool.
    private const int FireDiceMarker = 0x31572000;
    [HarmonyPatch(typeof(ModifiableValue), nameof(ModifiableValue.AddModifier),
        typeof(int),typeof(EntityFactComponent),typeof(ModifierDescriptor))]
    private static class SettleSongModifiers {
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(ModifiableValue __instance, ref int value, EntityFactComponent source) {
            if (!Ready || value==0 || source?.Fact is not Buff effect) return;
            var id=Id(effect.Blueprint);
            if (id is not (CourageEffect or CourageMythic or WhiteRavenSong.Morale or WhiteRavenSong.Mythic or CompetenceEffect or CompetenceMythic or GreatnessEffect or HeroicsEffect)) return;
            var stat=__instance.Type;
            bool saves=stat is StatType.SaveFortitude or StatType.SaveReflex or StatType.SaveWill;
            bool songModifier=id switch {
                CourageEffect or CourageMythic or WhiteRavenSong.Morale or WhiteRavenSong.Mythic => stat is StatType.AdditionalAttackBonus or StatType.AdditionalDamage ||
                    saves && source.SourceBlueprintComponent is SavingThrowContextBonusAgainstDescriptor,
                CompetenceEffect or CompetenceMythic => stat.IsSkill(),
                GreatnessEffect => stat is StatType.AdditionalAttackBonus or StatType.SaveFortitude or StatType.TemporaryHitPoints,
                HeroicsEffect => saves || stat == StatType.AC,
                _=>false,
            };
            if (songModifier) value+=SongResourceBonus(effect.Context,IsCourageEffect(id));
            value=FinalSongBonus(value,songModifier && Holy(effect.Context));
            if (!IsCourageEffect(id) || !Dragon(effect.Context)) return;
            if (stat==StatType.AdditionalAttackBonus) {
                // Record at the consumer, not in the rank formula. This is the exact
                // would-be attack modifier, including spell/mod and Words bonuses.
                int previous=ReadFireDice(effect.Context);
                int finalDice=Math.Min(999,Math.Max(0,value));
                if (source.SourceBlueprintComponent is AddContextStatBonus || finalDice>previous)
                    effect.Context[SnapshotSlot]=FireDiceMarker|finalDice;
                value=0;
            } else if (stat==StatType.AdditionalDamage) value=0;
        }
    }

    private static int ReadFireDice(MechanicsContext ctx) {
        int stored=ctx[SnapshotSlot];
        return (stored & ~1023)==FireDiceMarker ? stored & 1023 : -1;
    }

    [HarmonyPatch(typeof(ContextCalculateAbilityParamsBasedOnClass),
        nameof(ContextCalculateAbilityParamsBasedOnClass.Calculate), typeof(MechanicsContext))]
    private static class VestFascinate {
        private static void Postfix(ContextCalculateAbilityParamsBasedOnClass __instance, MechanicsContext context,
            ref AbilityParams __result) {
            if (__result==null) return;
            var id=Id(__instance.OwnerBlueprint);
            if (id is not (FascinateArea or FrighteningTuneArea)) return;
            int vest=id==FascinateArea && Vest(context) ? BardVest.PerformanceLevelBonus : 0;
            int heart=BardicCourageExtras.HasHeart(context?.MaybeCaster) ? 1 : 0;
            if (vest==0 && heart==0) return;
            __result=__result.Clone();
            __result.DC+=FascinateBonus(BardLevel(context.MaybeCaster),vest)+heart;
            __result.CasterLevel+=vest;
        }
    }

    // Both combat and the two UI projections read the same saved performance result.
    internal static int DragonfireDice(Buff effect) {
        if (!Ready || effect == null || !effect.Active || effect.IsSuppressed ||
            !IsCourageEffect(Id(effect.Blueprint)) || !Dragon(effect.Context)) return 0;
        int value=ReadFireDice(effect.Context);
        if (value>=0) return value;
        var bonus=effect.Blueprint.GetComponents<AddContextStatBonus>()
            .FirstOrDefault(c=>c.Stat==StatType.AdditionalAttackBonus);
        return bonus==null ? 0 : FinalSongBonus(
            bonus.CalculateBaseValue(effect.Context)+SongResourceBonus(effect.Context,true),Holy(effect.Context));
    }
    internal static BardicDragonHeritage.Element DragonfireElement(Buff source)=>
        SnapshotElement(source.Context.Root[SnapshotSlot]);
    internal static bool TryGetDragonfire(UnitEntityData unit,out Buff source,out int dice,
        out BardicDragonHeritage.Element element) {
        source=null; dice=0; element=default;
        if (!Ready || unit==null) return false;
        foreach(var effect in unit.Buffs.Enumerable) {
            int value=DragonfireDice(effect);
            if(value<=dice) continue;
            source=effect; dice=value;
        }
        if(dice<=0) return false;
        element=DragonfireElement(source);
        return true;
    }

    [HarmonyPatch(typeof(RulePrepareDamage),nameof(RulePrepareDamage.OnTrigger))]
    private static class DragonfireHit {
        private static void Postfix(RulePrepareDamage __instance) {
            if (!Ready || __instance.ParentRule.AttackRoll is not { IsHit:true, RuleAttackWithWeapon:not null } roll ||
                roll.Weapon == null || __instance.ParentRule.DamageBundle.Weapon != roll.Weapon ||
                !ReferenceEquals(roll.Target, __instance.Target) || DragonRiders.TryGetValue(roll,out _)) return;
            if (!TryGetDragonfire(__instance.Initiator,out var source,out int dice,out var element)) return;
            DragonRiders.Add(roll,new object());
            __instance.Add(new EnergyDamage(new DiceFormula(dice,DiceType.D6),0,BardicDragonHeritage.DamageType(element)) {
                CriticalApplied=DamageCritApplyType.None, SourceFact=source,
            });
        }
    }
}

[TypeId("919db2605fb440cc884e080775bd5091")]
public sealed class GoodWordsOnly : ActivatableAbilityRestriction {
    public override bool IsAvailable() => ThreeRBardic.Good(Owner);
}

[TypeId("919db2605fb440cc884e080775bd5092")]
public sealed class BardicBaseWill : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state) =>
        unit?.Stats.SaveWill.BaseValue>=5;
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Base Will save +5","基础意志豁免 +5");
}

[TypeId("919db2605fb440cc884e080775bd5093")]
public sealed class BardicDragonblood : Prerequisite {
    public override bool CheckInternal(FeatureSelectionState selectionState,UnitDescriptor unit,LevelUpState state) =>
        ThreeRBardic.HasDragonblood(unit);
    public override string GetUITextInternal(UnitDescriptor unit) =>
        PsionClass.Text("Dragonblooded: Draconic Heritage, draconic bloodline, Dragon Disciple or Dragonblood Shifter",
            "龙血：龙之血脉专长、龙族血脉、龙脉术士或龙血变形者");
}
#endif
