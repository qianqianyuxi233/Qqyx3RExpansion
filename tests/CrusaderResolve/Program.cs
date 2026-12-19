using Qqyx3RExpansion.NineSwords;

int checks=0;
void Check<T>(T expected, T actual) where T : notnull {
    checks++;
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"#{checks}: expected={expected} actual={actual}");
}
foreach (var (lv, cap) in new[] {(0,0),(1,5),(3,5),(4,10),(7,10),(8,15),(12,20),(16,25),(20,30),(28,30)})
    Check(cap, CrusaderResolvePolicy.Capacity(lv));
foreach (var (debt, bonus) in new[] {(0,0),(1,1),(4,1),(5,1),(9,1),(10,2),(14,2),(15,3),(20,4),(25,5),(29,5),(30,6)})
    Check(bonus, CrusaderResolvePolicy.Counterstrike(debt));
Check(3, CrusaderResolvePolicy.Deferred(5, 2, 8));
Check(0, CrusaderResolvePolicy.Deferred(5, 5, 1));
Check(0, CrusaderResolvePolicy.Deferred(5, 0, 0));
Check((4,2), CrusaderResolvePolicy.SplitHealing(4,5,6,false));
Check((1,5), CrusaderResolvePolicy.SplitHealing(4,5,6,true));
Check((0,3), CrusaderResolvePolicy.SplitHealing(0,5,3,false));
Check((4,5), CrusaderResolvePolicy.SplitHealing(4,5,20,true));
Check((4,5), CrusaderResolvePolicy.SplitHealing(4,5,20,false));
Check((0,0), CrusaderResolvePolicy.SplitHealing(4,5,-2,false));
int next=2, following=3;
Check(2, CrusaderResolvePolicy.Mature(ref next, ref following));
Check((3,0),(next,following));
Check(3, CrusaderResolvePolicy.Mature(ref next, ref following));
Check(0, CrusaderResolvePolicy.Mature(ref next, ref following));
next=2; following=3;
Check(3, CrusaderResolvePolicy.HealDebt(ref next, ref following, 3));
Check((0,2),(next,following));
Check(2, CrusaderResolvePolicy.HealDebt(ref next, ref following, 25));
Check((0,0),(next,following));
Console.WriteLine($"{checks} Crusader resolve policy checks passed.");