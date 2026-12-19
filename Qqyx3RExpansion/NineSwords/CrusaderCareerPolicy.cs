namespace Qqyx3RExpansion.NineSwords;

internal static class CrusaderCareerPolicy {
    // The native Divine Grace contribution remains installed; add only the excess.
    internal static int SoulBonus(int charisma, int grace) =>
        System.Math.Max(0, System.Math.Max(0, charisma)-System.Math.Max(0,grace));

    internal static bool CanSpendSmite(bool realMeleeWeaponAttack,bool inCombat,bool isArmed,
        bool alreadyCommitted,int careerLevel,int usesRemaining) =>
        realMeleeWeaponAttack&&inCombat&&isArmed&&!alreadyCommitted&&careerLevel>=6&&usesRemaining>0;

    internal static bool NegatesMettleDamage(bool declaresHalfOnSave,bool sameTarget,bool successful,
        bool fortOrWill,bool awake,bool nativeEvasion,bool writesCritical) =>
        declaresHalfOnSave&&sameTarget&&successful&&fortOrWill&&awake&&!nativeEvasion&&!writesCritical;
}
