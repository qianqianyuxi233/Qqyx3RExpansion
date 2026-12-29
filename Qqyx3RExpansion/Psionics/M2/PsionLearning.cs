using BlueprintCore.Utils;
using Newtonsoft.Json;
using Kingmaker.Blueprints;
using Kingmaker.UnitLogic;
using Kingmaker.Utility;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.PubSubSystem;

namespace Qqyx3RExpansion.Psionics;

// Track exact fact IDs in the save. Old saves have no proof of source;
// retain unknown native facts instead of deleting an external mod's grant.
public sealed class UnitPartPsionLearningOwnership : UnitPart {
    [JsonProperty] private readonly Dictionary<string,string> m_Owned = new();

    internal void Record(Ability fact) {
        if (fact != null && !string.IsNullOrEmpty(fact.UniqueId))
            m_Owned[fact.Blueprint.AssetGuid.ToString()] = fact.UniqueId;
    }
    internal void Retract(BlueprintAbility blueprint) {
        if (!m_Owned.TryGetValue(blueprint.AssetGuid.ToString(),out var id)) return;
        m_Owned.Remove(blueprint.AssetGuid.ToString());
        var fact = Owner.Abilities.GetAbility(blueprint);
        if (fact != null && fact.UniqueId == id && fact.SourceItem == null)
            Owner.RemoveFact(fact);
    }
}

internal static class PsionLearning {
    internal sealed record Power(string Id, string Guid, string En, string Zh,
        int Rank, int Cost, int Step, int Discipline = -1) {
        internal string Name => PsionClass.Text(En, Zh);
        internal BlueprintAbility Ability => BlueprintTool.Get<BlueprintAbility>(Guid);
        internal bool TryAbility(out BlueprintAbility ability) {
            // A partially registered blueprint can exist after its Configure block failed.
            ability = null;
            try {
                var candidate = Ability;
                if (candidate == null || candidate.Icon == null || candidate.IsCantrip) return false;
                var variants = candidate.GetComponent<AbilityVariants>();
                if (variants == null) {
                    if (!HasManifestation(candidate)) return false;
                } else {
                    if (variants.m_Variants == null || variants.m_Variants.Length == 0
                        || variants.Variants.Count() != variants.m_Variants.Length
                        || variants.Variants.Any(x => !HasManifestation(x))) return false;
                }
                ability = candidate;
                return true;
            } catch (Exception) {
                // Old selections remain recorded even when an individual blueprint cannot resolve.
                return false;
            }
        }

        private bool HasManifestation(BlueprintAbility ability) {
            if (ability == null || ability.Icon == null) return false;
            var mark = ability.GetComponent<PsionicAbilityComponent>();
            return mark?.SourceId == PsionClass.Source && mark.PowerId == Id;
        }
    }

    internal static readonly Power[] Catalog = new Power[] {
#if QQYX_3R_112
        new(Reactions.ReactionSpells.SyncId, Reactions.ReactionSpells.SyncGuid, "Synchronicity", "同步术", 1, 1, 2),
#endif
        new(PsionPowers.Ectoplasm, PsionPowers.EctoplasmBlueprint, "Entangling Ectoplasm", "星质纠缠", 1, 1, 2),
        new(PsionPowers.Vigor, PsionPowers.VigorBlueprint, "Vigor", "活力术", 1, 1, 1),
        new(PsionPowers.Armor, PsionPowers.ArmorBlueprint, "Inertial Armor", "惰性护甲", 1, 1, 2),
        new(PsionM3.Crystal, PsionM3.CrystalBp, "Crystal Shard", "水晶碎片", 1, 1, 1),
        new(PsionM3.Ray, PsionM3.RayBp, "Energy Ray", "能量射线", 1, 1, 1),
        new(PsionM3.Screen, PsionM3.ScreenBp, "Force Screen", "力场屏障", 1, 1, 4),
        new(PsionM3.Thrust, PsionM3.ThrustBp, "Mind Thrust", "心灵戳刺", 1, 1, 1),
        new(PsionM3.Burst, PsionM3.BurstBp, "Burst", "速度爆发", 1, 1, 0, 4),
        new(PsionM3.Destiny, PsionM3.DestinyBp, "Destiny Dissonance", "体验命运", 1, 1, 0, 0),
        new(PsionM3General.Deceleration, PsionM3General.DecelerationBlueprint, "Deceleration", "减速术", 1, 1, 2),
        new(PsionM3General.Demoralize, PsionM3General.DemoralizeBlueprint, "Demoralize", "打压士气", 1, 1, 2),
        new(PsionL1Buffs.Defense, PsionL1Buffs.DefenseBp, "Defensive Precognition", "防御预知", 1, 1, 3),
        new(PsionL1Buffs.Thicken, PsionL1Buffs.ThickenBp, "Thicken Skin", "皮肤增厚", 1, 1, 3, 3),
        new(PsionL1Control.PowerId, PsionL1Control.Blueprint, "Control Object", "操控物体", 1, 1, 0, 2),
        new(PsionL1Astral.Id, PsionL1Astral.Blueprint, "Astral Construct", "星质构装体", 1, 1, 2, 1),
        new(PsionLevelOneChoices.Charm, "d90763c10f3d491583672ff098d7aa3f", "Psionic Charm", "灵能魅惑术", 1, 1, 0, 5),
        new(PsionPowers.Missile, PsionPowers.MissileBlueprint, "Energy Missile", "能量飞弹", 2, 3, 1, 2),
        new(PsionM3.Feedback, PsionM3.FeedbackBp, "Biofeedback", "生物反馈", 2, 3, 3),
        new(PsionL2Buffs.Conceal, PsionL2Buffs.ConcealBp, "Concealing Amorpha", "隐蔽膜", 2, 3, 0),
        new(PsionL2Attack.RecallAgony, PsionL2Attack.RecallAgonyBlueprint, "Recall Agony", "体验剧痛", 2, 3, 1),
        new(PsionL2Attack.SwarmOfCrystals, PsionL2Attack.SwarmOfCrystalsBlueprint, "Swarm of Crystals", "水晶集群", 2, 3, 1),
        new(PsionL2Attack.EgoWhip, PsionL2Attack.EgoWhipBlueprint, "Ego Whip", "自性鞭击", 2, 3, 4),
        new(PsionL2Choices.EnergyAdaptation, PsionL2Buffs.EnergyBp, "Specified Energy Adaptation", "特定能量适应", 2, 3, 0),
        new(PsionL2Attack.EnergyStun, PsionL2Attack.EnergyStunBlueprint, "Energy Stun", "能量震慑", 2, 3, 1),
        new(PsionL2Choices.Concussion, "3b77e8d9c2b44be0b1d3d67ce7b36fe3", "Concussion Blast", "冲击波", 2, 3, 2),
        new(PsionL2Choices.Pain, "9aadaef597e74c9a92f0051ee8f045ab", "Inflict Pain", "造成痛苦", 2, 3, 2),
        new(PsionL2Mental.Id, PsionL2Mental.Blueprint, "Mental Disruption", "精神瓦解", 2, 3, 2),
        new(PsionL2Choices.Animal, PsionL2Buffs.AnimalBp, "Animal Affinity", "仿生术", 2, 3, 5, 3),
        new(PsionL2Choices.Swap, "731245e284b54878a2fd4a733d79cb4e", "Dimension Swap", "相位互换", 2, 3, 2, 4),
        new("foresee-danger", PsionL2Buffs.ForeseeBp, "Foresee Danger", "预见危机", 2, 3, 1, 0),
        new("psionic-repair-damage", "cec82c87da0f47d29375d30da9dbc348", "Psionic Repair Damage", "灵能修复伤害", 2, 3, 2, 1),
        new(PsionL2Choices.Brain, "68db5c05d41d48f8b165f2989876458a", "Brain Lock", "脑力锁定", 2, 3, 2, 5),
        new("body-adjustment", "5c373588a18b49dc9fb7680c8ea80301", "Body Adjustment", "身体调节", 3, 5, 2),
        new("body-purification", "5c373588a18b49dc9fb7680c8ea80302", "Body Purification", "身体净化", 3, 5, 1),
        new("dispel-psionics", "32512a9df5154331a5bac9ea4256c4bd", "Dispel Psionics", "解除灵能", 3, 5, 1),
        new("energy-bolt", "a7c351b6003c479a91cabf3ea0d37750", "Energy Bolt", "能量束", 3, 5, 1),
        new("energy-burst", "a2fb31ffae8f49d28aeaa3101366ff21", "Energy Burst", "能量爆发", 3, 5, 1),
        new("energy-retort", "24e352fa8ac3416bae51ba3952540182", "Energy Retort", "能量反击", 3, 5, 1),
        new("energy-wall", "ff97b4eec2994e26adbc11bf1505d4e2", "Energy Wall", "能量墙", 3, 5, 0),
        new("keen-edge-psionic", "5c373588a18b49dc9fb7680c8ea80303", "Keen Edge, Psionic", "锐锋术", 3, 5, 0),
        new("mental-barrier", "5c373588a18b49dc9fb7680c8ea80305", "Mental Barrier", "精神障壁", 3, 5, 1),
        new("psionic-blast", "9a294c0f6ca74a908dc52e70e3543b52", "Psionic Blast", "灵能震爆", 3, 5, 2),
        new("touchsight", "c7583b6bf7764737aeda5db0d4116986", "Touchsight", "触感视域", 3, 5, 2),
        new("time-hop", "d919f0bfaa0a4a549462b28162dd87b7", "Time Hop", "时间跳跃", 3, 5, 2),
        new("hustle", "4b966bae37ba4e09bfe334d54fb0aacf", "Hustle", "急速术", 3, 5, 0, 3),
        new("energy-cone", "e143b1af06d64c3db03aaba11958e6ae", "Energy Cone", "能量锥", 3, 5, 1, 2),
        new("concealing-amorpha-greater", "5c373588a18b49dc9fb7680c8ea80304", "Greater Concealing Amorpha", "高等隐蔽膜", 3, 5, 0, 1),
        new("ectoplasmic-cocoon", "63eb0da91eba44829e20721b65db23f7", "Ectoplasmic Cocoon", "星质茧", 3, 5, 0, 1),
        new("empathic-transfer-hostile", "677534eb1e67489989faf8f470421453", "Hostile Empathic Transfer", "恶意伤痛转移", 3, 5, 1, 5),
        new("dimension-door-psionic", "581c3c277df544d8bcada0557a577d1e", "Psionic Dimension Door", "灵能任意门", 4, 7, 0),
        new("freedom-of-movement-psionic", "d00ab494f1fe4469a5a120cb2c700401", "Psionic Freedom of Movement", "灵能行动自如", 4, 7, 0),
        new("energy-adaptation", "d00ab494f1fe4469a5a120cb2c700402", "Energy Adaptation", "能量适应", 4, 7, 0),
        new("empathic-feedback", "279a171f8750481daab14f8882d727ba", "Empathic Feedback", "伤痛反馈", 4, 7, 1),
        new("mindwipe", "0ce515b187304819a58df7b1318921c8", "Mindwipe", "一扫心灵", 4, 7, 0),
        new("death-urge", "d3e79830a416470a964a8f16d84e39ca", "Death Urge", "死亡冲动", 4, 7, 4),
        new("intellect-fortress", "d00ab494f1fe4469a5a120cb2c700405", "Intellect Fortress", "智力堡垒", 4, 7, 1),
        new("energy-flash", "21b9f74947ff44e6ac84d5b10085ddea", "Energy Flash", "能量闪光", 4, 7, 1),
        new("gemstone-breath", "c44ea8ff4f6f4a038eb712b00053f8ee", "Gemstone Breath", "宝石吐息", 4, 7, 0),
        new("planar-apotheosis", "d00ab494f1fe4469a5a120cb2c700404", "Planar Apotheosis", "位面化身", 4, 7, 0),
        new("psychic-vampire", "e724af9f365b4c138b8cfedb982a4003", "Psychic Vampire", "心力吸取", 4, 7, 0, 3),
        new("metamorphosis", "3603dcc3747d4f17aeba14ea0a9c9289", "Metamorphosis", "超态变化", 4, 7, 0, 3),
        new("energy-ball", "99035bf259c94dbe93f4ecf6a051cd0c", "Energy Ball", "能量球", 4, 7, 1, 2),
        new("inertial-barrier", "d00ab494f1fe4469a5a120cb2c700403", "Inertial Barrier", "惰性障壁", 4, 7, 0, 2),
        new("dismissal-psionic", "27a860cfe44f4417a332a92a622a8c48", "Psionic Dismissal", "驱逐术", 4, 7, 0, 4),
        new("dimensional-anchor-psionic", "f08c6193563c4f9793fed2994a59b7f0", "Psionic Dimensional Anchor", "次元锚", 4, 7, 0, 4),
        new("dominate-psionic", "e724af9f365b4c138b8cfedb982a4001", "Psionic Dominate", "支配术", 4, 7, 0, 5),
        new("burrowing-bonds", "e724af9f365b4c138b8cfedb982a4002", "Burrowing Bonds", "水晶荆棘", 4, 7, 0, 1),
        new("grease-psionic", "d8392c13729e4f6585a7a82013710201", "Psionic Grease", "灵能油腻术", 1, 1, 0),
        new("offensive-precognition", "d8392c13729e4f6585a7a82013710202", "Offensive Precognition", "战斗预知", 1, 1, 3),
        new("matter-agitation", "e724af9f365b4c138b8cfedb982a4004", "Matter Agitation", "物质激灼", 1, 1, 0),
        new("amethyst-burst", "d8392c13729e4f6585a7a82013710203", "Amethyst Burst", "紫晶爆发", 2, 3, 2),
        new("crystalstorm", "341c948eb10f47aa80d49e649ed5086a", "Crystalstorm", "水晶风暴", 2, 3, 0),
        new("energy-push", "0aee10863d8241f09065d2c743887140", "Energy Push", "能量冲撞", 2, 3, 2),
        new("dimension-twist", "d8392c13729e4f6585a7a82013710204", "Dimension Twister", "次元扭曲", 3, 5, 0),
        new("heavy-earth", "6d970ee1678640e39ef9b4dbd721ebf0", "Heavy Earth", "沉重大地", 3, 5, 0),
    }.Concat(PsionL5.Powers).Concat(PsionLHigh.Powers)
        .Where(power=>PsionL4Utility.MetamorphosisEnabled || power.Id!=PsionL4Utility.Morph)
#if QQYX_3R_112
        .Where(power=>Reactions.ReactionSpells.SynchronicityEnabled || power.Id!=Reactions.ReactionSpells.SyncId)
#endif
        .ToArray();

    internal static void VerifyFourthRankRegistration() {
        var powers=Catalog.Where(p=>p.Rank==4).ToArray();
        var disciplines=Enumerable.Range(0,6).Select(d=>powers.Count(p=>p.Discipline==d)).ToArray();
        int metamorphosis = PsionL4Utility.MetamorphosisEnabled ? 1 : 0;
        if(powers.Length!=17+metamorphosis || powers.Count(p=>p.Discipline<0)!=10
            || !disciplines.SequenceEqual(new[]{0,1,2,1+metamorphosis,2,1})
            || Catalog.Select(p=>p.Guid).Distinct(StringComparer.Ordinal).Count()!=Catalog.Length)
            throw new InvalidOperationException("Incorrect M3 rank-four catalog totals");
        var missing=powers.Where(p=>!p.TryAbility(out _)).Select(p=>p.Id).ToArray();
        if(missing.Length>0) throw new InvalidOperationException("Unregistered fourth-rank powers: "+string.Join(", ",missing));
        Main.Log?.Log("[Psionics] Fourth rank: 10 general; disciplines "+string.Join("/",disciplines));
    }

    internal static void VerifyThirdRankRegistration() {
        var powers = Catalog.Where(p => p.Rank == 3).ToArray();
        var disciplines = Enumerable.Range(0,6).Select(d => powers.Count(p=>p.Discipline==d)).ToArray();
        if (powers.Length != 19 || powers.Count(p => p.Discipline < 0) != 14
            || !disciplines.SequenceEqual(new[]{0,2,1,1,0,1})
            || Catalog.Select(p=>p.Guid).Distinct(StringComparer.Ordinal).Count()!=Catalog.Length)
            throw new InvalidOperationException("Incorrect M3 rank-three catalog totals");
        var missing = powers.Where(p=>!p.TryAbility(out _)).Select(p=>p.Id).ToArray();
        if (missing.Length>0) throw new InvalidOperationException("Unregistered third-rank powers: "+string.Join(", ",missing));
        Main.Log?.Log("[Psionics] Third rank: 14 general; disciplines "+string.Join("/",disciplines));
    }

    internal static void VerifySecondRankRegistration() {
        var powers = Catalog.Where(p => p.Rank == 2).ToArray();
        if (powers.Length != 19 || powers.Count(p => p.Discipline < 0) != 13
            || Enumerable.Range(0, 6).Any(d => powers.Count(p => p.Discipline == d) != 1)
            || Catalog.Select(p => p.Guid).Distinct(StringComparer.Ordinal).Count() != Catalog.Length)
            throw new InvalidOperationException("Incorrect M3 rank-two catalog totals");
        foreach (var power in powers) {
            if (!power.TryAbility(out _))
                throw new InvalidOperationException("Unregistered rank-two power or incomplete variant: " + power.Id);
        }
        Main.Log?.Log("[Psionics] Second rank: 13 general, disciplines 1/1/1/1/1/1");
    }

    internal static void VerifyFirstRankRegistration() {
        var rankOne = Catalog.Where(power => power.Rank == 1).ToArray();
        if (rankOne.Select(power => power.Guid).Distinct(StringComparer.Ordinal).Count() != rankOne.Length)
            throw new InvalidOperationException("Duplicate first-rank power blueprint");
        int general = rankOne.Count(power => power.Discipline < 0);
        var schools = Enumerable.Range(0, 6).Select(school => rankOne.Count(power => power.Discipline == school)).ToArray();
#if QQYX_3R_112
        int extraGeneralPowers = Reactions.ReactionSpells.SynchronicityEnabled ? 1 : 0;
#else
        const int extraGeneralPowers = 0;
#endif
        if (rankOne.Length != 19 + extraGeneralPowers || general != 13 + extraGeneralPowers || schools.Any(count => count != 1))
            throw new InvalidOperationException("First-rank power coverage below approved minimum");
        foreach (var power in rankOne) {
            if (!power.TryAbility(out _))
                throw new InvalidOperationException("Unregistered first-rank power or incomplete variant: " + power.Id);
        }
        Main.Log?.Log($"[Psionics] First rank: {general} general; disciplines {string.Join("/", schools)}");
    }

    internal static int BaseCostFor(string id) => id!=null&&ById.TryGetValue(id,out var power)?power.Cost:1;
    // Ordinary/Expanded Knowledge pickers use Catalog only. Auto-only powers still need native facts, PP lookup and a casting UI.
    internal static readonly Power[] AllPowers = Catalog.Concat(PsionAzataMythicBook.Powers).ToArray();
    private static readonly Dictionary<string, Power> ById = AllPowers.ToDictionary(p => p.Id, StringComparer.Ordinal);
    internal static readonly IReadOnlyDictionary<string, int> Empty = new Dictionary<string, int>();
    internal static string BaseLine(int rank, int pp) => rank > 0
        ? PsionClass.Text($"Power level {rank} · Base cost {pp} PP", $"基础环级：{rank} 环 · 基础消耗：{pp} PP")
        : PsionClass.Text("Dismiss action · 0 PP", "解消动作 · 0 PP");
    internal static Kingmaker.Localization.LocalizedString Description(string key, string en, string zh) {
        var id = key.StartsWith("missile.", StringComparison.Ordinal) ? PsionPowers.Missile : key.Split('.')[0];
        ById.TryGetValue(id, out var power);
        string header = BaseLine(power?.Rank ?? 0, power?.Cost ?? 0);
        return PsionClass.L(key + ".Description.v2",
            header + "\n\n" + en, header + "\n\n" + zh);
    }

    internal static int EarnedAt(int slot) {
        for (int level = 1; level <= 20; level++)
            if (slot > 0 && slot <= PsionClass.KnownCapacity(level)) return level;
        return int.MaxValue;
    }

    // Slots are earned by SML, including prestige advancement. A deferred slot
    // keeps the rank cap of the progression level at which it was earned.
    internal static int SlotLimit(int slot, int sml) {
        int earned = EarnedAt(slot);
        return earned <= sml ? PsionClass.MaximumLevel(earned) : 0;
    }
    private static bool Permitted(UnitEntityData unit, Power power) =>
        power.Discipline < 0 || PsionClass.HasDiscipline(unit, power.Discipline);
    private static bool Valid(UnitEntityData unit, int slot, Power power, int sml) =>
        !PsionAzataMythicBook.IsExclusive(power.Id) && power.Rank <= SlotLimit(slot, sml) && Permitted(unit, power);

    internal static IReadOnlyDictionary<string, int> GetKnown(UnitEntityData unit, Dictionary<int, string> learned) {
        int level = PsionClass.Level(unit);
        if (level <= 0) return Empty;
        int sml = PsionClass.EffectiveManifestingLevel(unit);
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in learned)
            if (entry.Value != null && ById.TryGetValue(entry.Value, out var power) && Valid(unit, entry.Key, power, sml))
                known[power.Id] = power.Rank;
        foreach(var extra in PsionM4Expanded.ValidLearned(unit))
            if(!known.ContainsKey(extra.Id))known.Add(extra.Id,extra.Rank);
        // Epic powers are derived from current SML, not stored as learning choices.
        // SyncFacts also retracts them after a respec or loss of eligible advancement.
        if (PsionClass.GrantsTenthRank(sml))
            foreach (var epic in PsionLHigh.TenthRank)
                known[epic.Id] = epic.Rank;
        PsionAzataMythicBook.AddEligible(unit, sml, known);
        return known;
    }

    internal static int NormalKnownCount(UnitEntityData unit,UnitPartPsionicPool pool) {
        int sml=PsionClass.EffectiveManifestingLevel(unit);
        return pool.LearnedPsionPowers.Count(entry=>entry.Value!=null && ById.TryGetValue(entry.Value,out var power)
            && Valid(unit,entry.Key,power,sml));
    }
    internal static int LearningSlot(UnitEntityData unit, UnitPartPsionicPool pool, Power power, IReadOnlyDictionary<string,int> known) {
#if QQYX_3R_112
        if(!Reactions.ReactionSpells.SynchronicityEnabled && power.Id==Reactions.ReactionSpells.SyncId)return 0;
#endif
        int sml = PsionClass.EffectiveManifestingLevel(unit);
        if (sml <= 0 || PsionAzataMythicBook.IsExclusive(power.Id) || power.Rank >= 10 || known.ContainsKey(power.Id) || PsionM4Expanded.HasChoice(unit,power.Id) || !Permitted(unit, power) || !power.TryAbility(out _)
            || unit.Stats.Intelligence.CalculatePermanentValueWithoutEnhancement() < 10 + power.Rank) return 0;
        var entries = pool.LearnedPsionPowers;
        for (int slot = 1; slot <= PsionClass.KnownCapacity(sml); slot++) {
            if (!Valid(unit, slot, power, sml)) continue;
            // Reserve an already-learned paused choice without granting or showing it.
            if(!PsionL4Utility.MetamorphosisEnabled && entries.TryGetValue(slot,out var retired) &&
                retired==PsionL4Utility.Morph)continue;
#if QQYX_3R_112
            if(!Reactions.ReactionSpells.SynchronicityEnabled &&
                entries.TryGetValue(slot,out var paused) && paused==Reactions.ReactionSpells.SyncId)continue;
#endif
            if (!entries.TryGetValue(slot, out var id) || id == null
                || !ById.TryGetValue(id, out var occupied) || !Valid(unit, slot, occupied, sml))
                return slot;
        }
        return 0;
    }
    internal static bool Learn(UnitEntityData unit, UnitPartPsionicPool pool, Power power) {
        int slot = LearningSlot(unit, pool, power, pool.KnownFor(unit));
        if (slot <= 0 || !power.TryAbility(out var blueprint)) return false;

        // The engine owns the Ability and its conversions. Attach and verify it before committing
        // the slot; never make an uncastable choice permanent or grant a variant as a separate fact.
        if (!TryGrant(unit, blueprint, out var native, out var firstAdded)) return false;
        var learned = pool.LearnedPsionPowers;
        var hadPrevious = learned.TryGetValue(slot, out var previous);
        learned[slot] = power.Id;
        // Grant events can cause a synchronous refresh before the slot is written.
        // Verify the canonical grant once more against the committed known powers.
        if (!TryGrant(unit, blueprint, out native, out _)) {
            if (hadPrevious) learned[slot] = previous;
            else learned.Remove(slot);
            if (firstAdded) unit.Get<UnitPartPsionLearningOwnership>()?.Retract(blueprint);
            return false;
        }
        NotifyNativeMenu(native);
        RefreshFacts(unit);
        return true;
    }

    internal static void RefreshFacts(UnitEntityData unit) {
        if (!PsionPowers.Ready || !PsionM3.Ready || unit == null || PsionClass.Level(unit) <= 0) return;
        var known = unit.Get<UnitPartPsionicPool>()?.KnownFor(unit) ?? Empty;
        SyncFacts(unit, known);
    }

    internal static void RemoveFacts(UnitEntityData unit) {
        if (PsionPowers.Ready && PsionM3.Ready && unit != null) SyncFacts(unit, Empty);
    }

    internal static bool TryGrant(UnitEntityData unit, BlueprintAbility blueprint, out Ability native, out bool added) {
        native = null;
        added = false;
        bool hadFact = unit.HasFact(blueprint);
        Ability created = null;
        try {
            if (unit.Abilities.GetAbility(blueprint) == null && !hadFact) {
                unit.Descriptor.AddFact(blueprint);
                created = unit.Abilities.GetAbility(blueprint);
            }
            var current = unit.Abilities.GetAbility(blueprint);
            if (current?.Data == null || current.Hidden
                || !ReferenceEquals(current.Data.Caster?.Unit, unit))
                throw new InvalidOperationException("Missing visible ability in the native ability collection");
            var variants = blueprint.GetComponent<AbilityVariants>();
            if (variants != null) {
                var conversions = current.Data.GetConversions();
                if (conversions == null || variants.Variants.Any(child =>
                    !conversions.Any(c => c?.Blueprint == child && ReferenceEquals(c.Caster?.Unit, unit))))
                    throw new InvalidOperationException("Incomplete native ability variants");
            }
            native = current;
            added = created != null && ReferenceEquals(created,current);
            if (added) unit.Ensure<UnitPartPsionLearningOwnership>().Record(current);
            return true;
        } catch (Exception error) {
            // Undo only a new native fact, leaving any pre-existing fact or saved selection untouched.
            if (created != null && ReferenceEquals(unit.Abilities.GetAbility(blueprint),created)) {
                try { unit.RemoveFact(created); }
                catch (Exception undoError) { Main.Log?.Log("[Psionics] Could not roll back ability: " + undoError.Message); }
            }
            Main.Log?.Log("[Psionics] Could not verify native ability " + blueprint.AssetGuid + ": " + error.Message);
            return false;
        }
    }

    internal static void NotifyNativeMenu(Ability native) {
        try {
            // ActionBarVM handles this standard event by rebuilding its data even without a
            // selection change. Do not fake a selection or change/pin the player's toolbar.
            EventBus.RaiseEvent<IPlayerAbilitiesHandler>(handler => handler.HandleAbilityAdded(native));
        } catch (Exception error) {
            Main.Log?.Log("[Psionics] Could not refresh native ability menu: " + error.Message);
        }
    }

    private static void SyncFacts(UnitEntityData unit, IReadOnlyDictionary<string, int> known) {
        // Repair an existing selection without writing any learned slot; remove stale prototype
        // grants independently. A broken blueprint must not prevent other powers being restored.
        foreach (var power in AllPowers) {
            if (known.ContainsKey(power.Id)) {
                if (power.TryAbility(out var blueprint) && TryGrant(unit, blueprint, out var native, out bool added) && added)
                    NotifyNativeMenu(native);
            } else Reconcile(unit, power.Guid, false,PsionAzataMythicBook.IsExclusive(power.Id));
        }
#if QQYX_TRAINING_DUMMY
        if (PsionL5StandardProbe.Ready)
            Reconcile(unit,PsionL5StandardProbe.Guid,PsionClass.EffectiveManifestingLevel(unit)>=9);
#endif
        if(!PsionL4Utility.MetamorphosisEnabled)Reconcile(unit,PsionL4Utility.MorphBlueprint,false);
        Reconcile(unit, PsionPowers.DismissBlueprint, known.ContainsKey(PsionPowers.Armor));
        Reconcile(unit, PsionM3.DismissBp, known.ContainsKey(PsionM3.Feedback));
        Reconcile(unit, PsionL2Buffs.DismissConcealBp, known.ContainsKey(PsionL2Buffs.Conceal));
        Reconcile(unit, "5c373588a18b49dc9fb7680c8ea80306", known.ContainsKey("concealing-amorpha-greater"));
        Reconcile(unit, "299ee2d1cdc54f21806c613239c06ac9", known.ContainsKey("touchsight"));
        Reconcile(unit, PsionL1Buffs.DismissDefense, known.ContainsKey(PsionL1Buffs.Defense));
        Reconcile(unit, PsionL1Astral.DismissBlueprint, known.ContainsKey(PsionL1Astral.Id));
        Reconcile(unit, PsionL7.DismissEyes, known.ContainsKey("eyes-of-basilisk"));
        Reconcile(unit, PsionL7.DismissOak, known.ContainsKey("oak-body"));
        Reconcile(unit, PsionL4Control.DismissBondsBp, known.ContainsKey(PsionL4Choices.Bonds));
    }
    private static void Reconcile(UnitEntityData unit, string guid, bool enabled, bool exclusive=false) {
        try {
            var ability = BlueprintTool.Get<BlueprintAbility>(guid);
            if (ability == null) return;
            if (enabled && !unit.HasFact(ability)) {
                unit.Descriptor.AddFact(ability);
                var granted = unit.Abilities.GetAbility(ability);
                if (granted != null) unit.Ensure<UnitPartPsionLearningOwnership>().Record(granted);
            } else if (!enabled) {
                unit.Get<UnitPartPsionLearningOwnership>()?.Retract(ability);
                // These six exact blueprints are reserved solely for qualifying Azata
                // merged spellbooks, never for normal learning. Older legitimate saves
                // predate the ownership ledger, but must still lose the exclusive ability
                // when the rule is disabled or eligibility is lost. An active effect is
                // a different Buff blueprint and must not be removed here.
                if(exclusive && unit.Abilities.GetAbility(ability) is {SourceItem:null} legacy)
                    unit.RemoveFact(legacy);
            }
        } catch (Exception error) {
            Main.Log?.Log("[Psionics] Could not synchronize native ability " + guid + ": " + error.Message);
        }
    }
}
