using Qqyx3RExpansion.NineSwords;

static void Equal<T>(T expected,T actual,string scenario) {
    if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"{scenario}: expected {expected}, got {actual}");
    Console.WriteLine("PASS " + scenario);
}
Equal(4,CrusaderCareerPolicy.SoulBonus(4,0),"no source grace: full CHA");
Equal(0,CrusaderCareerPolicy.SoulBonus(4,4),"native grace with equal bonus must not stack");
Equal(0,CrusaderCareerPolicy.SoulBonus(3,5),"stronger grace is not reduced");
Equal(2,CrusaderCareerPolicy.SoulBonus(4,2),"capped/weaker grace remains and only excess is added");
Equal(0,CrusaderCareerPolicy.SoulBonus(-2,0),"no penalty from negative CHA");
Equal(true,CrusaderCareerPolicy.CanSpendSmite(true,true,true,false,6,1),"only on the first committed real melee attack");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(false,true,true,false,6,1),"ranged/fake cannot spend");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(true,true,true,true,6,1),"a repeated calculation cannot spend twice");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(true,false,true,false,6,1),"no combat: no spend");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(true,true,true,false,5,1),"career level, not total character level or IL");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(true,true,true,false,18,0),"no available resource");
Equal(false,CrusaderCareerPolicy.CanSpendSmite(true,true,false,false,18,1),"not armed");
Equal(true,CrusaderCareerPolicy.NegatesMettleDamage(true,true,true,true,true,false,false),"successful fort/will half damage is negated");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,true,true,false,true,false,false),"reflex: untouched");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,true,false,true,true,false,false),"failed save: untouched");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,false,true,true,true,false,false),"other target's save: untouched");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(false,true,true,true,true,false,false),"unrelated damage packet: untouched");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,true,true,true,false,false,false),"asleep/unconscious: untouched");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,true,true,true,true,true,false),"native evasion path remains unmodified");
Equal(false,CrusaderCareerPolicy.NegatesMettleDamage(true,true,true,true,true,false,true),"mixed damage/critical state writer: untouched");
