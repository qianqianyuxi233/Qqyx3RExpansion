namespace Qqyx3RExpansion.NineSwords;

internal static class CrusaderResolvePolicy {
    internal static int Capacity(int level) => level <= 0 ? 0 : 5 * Math.Min(6, 1 + level / 4);
    internal static int Counterstrike(int pending) => pending <= 0 ? 0 : Math.Max(1, pending / 5);
    internal static int Deferred(int capacity, int pending, int hpDamage) =>
        Math.Min(Math.Max(0, capacity - pending), Math.Max(0, hpDamage));
    internal static (int Hp, int Debt) SplitHealing(int damage, int debt, int amount, bool debtFirst) {
        amount = Math.Max(0, amount);
        int debtHeal = Math.Min(debt, debtFirst ? amount : Math.Max(0, amount - damage));
        return (Math.Min(damage, amount - debtHeal), debtHeal);
    }
    internal static int HealDebt(ref int next, ref int following, int amount) {
        amount = Math.Min(Math.Max(0, amount), next + following);
        int fromNext = Math.Min(next, amount);
        next -= fromNext;
        following -= amount - fromNext;
        return amount;
    }
    internal static int Mature(ref int next, ref int following) {
        int due = next;
        next = following;
        following = 0;
        return due;
    }
}