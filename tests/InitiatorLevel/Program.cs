using System;
using System.Collections.Generic;
using Kingmaker.Blueprints.Classes;
using Kingmaker.UnitLogic;
using Qqyx3RExpansion.NineSwords;

int checks = 0;
void Equal(int expected, int actual, string label) {
    if (expected != actual) throw new Exception($"{label}: expected {expected}, got {actual}");
    checks++;
}
var crusader = new BlueprintCharacterClass(1);
var sword = new BlueprintCharacterClass(2);
var war = new BlueprintCharacterClass(3);
var fighter = new BlueprintCharacterClass(4);
var rogue = new BlueprintCharacterClass(5);
var advancing = new BlueprintCharacterClass(6);
var ordinaryPrestige = new BlueprintCharacterClass(7);
var mythic = new BlueprintCharacterClass(8, true);
UnitProgressionData Levels(params (BlueprintCharacterClass Class, int Level)[] entries) {
    var p = new UnitProgressionData();
    foreach (var e in entries) p.Classes.Add(new ClassData(e.Class, e.Level));
    return p;
}
int IL(UnitProgressionData p, BlueprintCharacterClass track, BlueprintCharacterClass pending = null) =>
    InitiatorLevel.Calculate(p, track, c => c.AssetGuid == advancing.AssetGuid, pending);
Equal(9, IL(Levels((crusader,7),(sword,5)),crusader), "ToB p39 Crusader");
Equal(8, IL(Levels((crusader,7),(sword,5)),sword), "ToB p39 Swordsage");
Equal(4, IL(Levels((war,3),(fighter,1),(rogue,1)),war), "two half-levels add before rounding");
var mixed = Levels((war,4),(sword,3),(crusader,1),(fighter,3),(ordinaryPrestige,1),(advancing,2),(mythic,10));
Equal(10, IL(mixed,war), "Warblade from all other regular classes");
Equal(9, IL(mixed,sword), "Swordsage separately");
Equal(8, IL(mixed,crusader), "Crusader separately");
Equal(10, IL(mixed,new BlueprintCharacterClass(war.AssetGuid)), "stable class ID not reference identity");
Equal(4, IL(Levels((fighter,9),(mythic,10)),null), "standalone feat: half character levels, not mythic");
Equal(6, IL(Levels((fighter,8),(advancing,2)),null), "advancing prestige without base adept");
Equal(2, IL(Levels((war,1),(advancing,1)),war), "full prestige is not counted twice");

var before = Levels((war,2),(fighter,1));
Equal(2, IL(before,war), "before choosing level");
Equal(3, IL(before,war,fighter), "nonadept level can raise existing IL");
Equal(3, IL(before,war,war), "projected adept level exactly once");
Equal(2, IL(before,war,mythic), "mythic level-up does not grant IL");
Equal(3, IL(Levels((fighter,4)),war,war), "first adept level after multiclassing");
Equal(2, IL(before,war), "preview cannot mutate source class levels");
int[] ranks = {0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,8,8,9,9,9,9};
for (var level = 0; level < ranks.Length; ++level)
    Equal(ranks[level], InitiatorLevelRules.HighestManeuverRank(level), $"rank at IL {level}");
Equal(9, InitiatorLevelRules.HighestManeuverRank(int.MaxValue), "rank ceiling");
for (int level = 0; level <= 20; level++) {
    var p = WarbladeProgression.At(level);
    Equal(level == 0 ? 0 : level == 1 ? 3 : level == 2 ? 4 : 4 + (level - 1) / 2,
        p.Known, $"Warblade known maneuvers at {level}");
    Equal(level == 0 ? 0 : level < 4 ? 3 : level < 10 ? 4 : level < 15 ? 5 : 6,
        p.Readied, $"Warblade readied maneuvers at {level}");
    Equal(level == 0 ? 0 : level < 4 ? 1 : level < 10 ? 2 : level < 16 ? 3 : 4,
        p.Stances, $"Warblade stances at {level}");
    Equal(level >= 4 && level % 2 == 0 ? 1 : 0, WarbladeProgression.MayReplaceManeuverAt(level) ? 1 : 0,
        $"Warblade replacement at {level}");
}
Equal(3, WarbladeProgression.At(1).Readied, "multiclass effective rank never awards a class slot");
Equal(6, WarbladeProgression.At(25).Readied, "20th-level class table ends at six slots");
Equal(2,WhiteRavenPolicy.ChargeAttackBonus(0),"leader always counts");
Equal(8,WhiteRavenPolicy.ChargeAttackBonus(3),"eligible count determines the fixed attack bonus");
Equal(0,WhiteRavenPolicy.AttackSequenceFinished(false,false,false,false)?1:0,"movement delivery pending");
Equal(0,WhiteRavenPolicy.AttackSequenceFinished(true,true,false,false)?1:0,"native pounce command still running");
Equal(0,WhiteRavenPolicy.AttackSequenceFinished(true,true,true,true)?1:0,"wait for active projectile");
Equal(1,WhiteRavenPolicy.AttackSequenceFinished(true,true,true,false)?1:0,"advance after actual attack completes");
Equal(1,WhiteRavenPolicy.AttackSequenceFinished(true,false,false,false)?1:0,"invalid charge with no queued attack completes");
Equal(0,WhiteRavenPolicy.ShouldStun(true,false,false)?1:0,"leader only is not enough");
Equal(0,WhiteRavenPolicy.ShouldStun(false,true,false)?1:0,"ally only is not enough");
Equal(0,WhiteRavenPolicy.ShouldStun(true,true,true)?1:0,"no repeat stun per batch");
Equal(1,WhiteRavenPolicy.ShouldStun(true,true,false)?1:0,"both sources hit");
Console.WriteLine($"Passed {checks} checks.");

namespace Kingmaker.Blueprints.Classes {
    internal sealed class BlueprintCharacterClass(int id, bool mythic = false) {
        internal int AssetGuid { get; } = id;
        internal bool IsMythic { get; } = mythic;
    }
}
namespace Kingmaker.UnitLogic {
    internal sealed record ClassData(BlueprintCharacterClass CharacterClass, int Level);
    internal sealed class UnitProgressionData {
        internal List<ClassData> Classes { get; } = new();
    }
}
