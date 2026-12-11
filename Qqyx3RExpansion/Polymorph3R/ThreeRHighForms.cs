#if QQYX_3R_112
using Kingmaker.Enums;

namespace Qqyx3RExpansion.Polymorph3R;

internal static class ThreeRHighForms
{
    // Shared by Polymorph and Draconic Polymorph. HD and physical stats describe
    // the selected form, not its visual proxy's combat blueprint or challenge rating.
    // Where no ground movement was supplied, use the proxy's grounded movement.
    // The Astral Deva proxy has a single movement value, used for the Warden's flight.
    internal static readonly ThreeRFormSpec[] All =
    {
        // Ash Giant: upright giant with working equipment slots.
        new("bladerager-troll", "Bladerager Troll", "刀刃狂暴巨魔", 7, ThreeRCreatureKind.Giant,
            Size.Large, 5, 30, "4ddefbd20c9ab204c902de574d83fdb8", true,
            Strength: 28, Dexterity: 16, Constitution: 28, Pounce: true),

        // Standard Treant: its branches deliver slams, not held weapons.
        new("treant", "Treant", "树人", 7, ThreeRCreatureKind.Plant,
            Size.Huge, 13, 30, "0ef5c65ca08a0204cba840f01cd415af", false,
            Strength: 29, Dexterity: 8, Constitution: 21, SlamCount: 2, SlamDie: 6),

        // Large Earth Elemental: a bulky model with two arms; use the Hulk's actual attacks.
        new("umber-hulk", "Umber Hulk", "土巨怪", 8, ThreeRCreatureKind.Aberration,
            Size.Large, 8, 20, "6345d091fc79e0840b14b908a4e65d4d", false,
            Strength: 23, Dexterity: 13, Constitution: 19,
            BiteCount: 1, BiteDice: 2, BiteDie: 8, SecondaryBite: true,
            ClawCount: 2, ClawDice: 2, ClawDie: 4),

        // Astral Deva: winged celestial, with humanoid weapon slots.
        new("warden-archon", "Warden Archon", "卫戍神使", 8, ThreeRCreatureKind.Outsider,
            Size.Large, 12, 30, "8f3bd0ecea704277a9f2b09296a7b01e", true,
            Strength: 27, Dexterity: 11, Constitution: 17, Winged: true, FlyFeet: 50,
            ImmuneElectricity: true, ImmunePetrification: true),

        // Stock and advanced Hydra prefabs; bite counts are independent of visible heads.
        new("hydra-eight", "Eight-Headed Hydra", "多头蛇蜥（八头）", 8, ThreeRCreatureKind.MagicalBeast,
            Size.Huge, 9, 20, "68e28734693629841a336655091c4de4", false,
            Strength: 19, Dexterity: 12, Constitution: 20,
            BiteCount: 8, BiteDie: 10, Pounce: true, ReachFeet: 10),

        new("hydra-nine", "Nine-Headed Hydra", "多头蛇蜥（九头）", 9, ThreeRCreatureKind.MagicalBeast,
            Size.Huge, 10, 20, "e135463f804adb541b402bae3f657af4", false,
            Strength: 21, Dexterity: 12, Constitution: 20,
            BiteCount: 9, BiteDie: 10, Pounce: true, ReachFeet: 10),

        new("succubus", "Succubus", "欲魔", 9, ThreeRCreatureKind.Outsider,
            Size.Medium, 8, 40, "c146d2de3b6f263429870795f5f1c071", true,
            Strength: 21, Dexterity: 21, Constitution: 21, Winged: true, FlyFeet: 50),

        // Hill Giant: upright cave-dwelling giant, visually distinct from the Bladerager proxy.
        new("cave-troll", "Cave Troll", "洞穴巨魔", 9, ThreeRCreatureKind.Giant,
            Size.Large, 11, 40, "61dd71e874b16f742a0f783314105553", true,
            Strength: 29, Dexterity: 13, Constitution: 27, Pounce: true),

        // Fiendish Smilodon: matching quadruped silhouette and a natural-attack-only body.
        new("blood-lion", "Blood Lion Demon", "血狮魔", 10, ThreeRCreatureKind.Outsider,
            Size.Large, 14, 40, "ecf1e525bf634ef2afd4549a8aa68226", false,
            Strength: 35, Dexterity: 29, Constitution: 27,
            BiteCount: 1, BiteDie: 8, ClawCount: 2, ClawDie: 6, Pounce: true),

        // Nabasu: a medium winged fiend; no native gaze/talons transfer from the proxy.
        new("assassin-devil", "Assassin Devil", "暗杀魔", 12, ThreeRCreatureKind.Outsider,
            Size.Medium, 15, 40, "04a9f9082b5d1e8488088b61fceb2984", true,
            Strength: 21, Dexterity: 31, Constitution: 16,
            Winged: true, FlyFeet: 60, SneakDice: 8),
    };
}
#endif
