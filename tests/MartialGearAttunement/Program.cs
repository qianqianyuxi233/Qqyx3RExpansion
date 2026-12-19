using P=Qqyx3RExpansion.NineSwords.MartialGearAttunementPolicy;
var now=TimeSpan.FromHours(27);
var ready=P.Deadline(now);
Expect(ready-now==TimeSpan.FromHours(24),"one full game day");
Expect(!P.Ready("lead","lead",ready,ready-TimeSpan.FromTicks(1)),"not one tick early");
Expect(P.Ready("lead","lead",ready,ready),"unlocks at exact deadline");
Expect(!P.Ready("lead","battleCharge",ready,ready),"wrong variant denied");
Expect(!P.Ready(null,"lead",ready,ready),"unequipped/reset has no active choice");
Expect(!P.StartTimer("lead","lead"),"same selection does not refresh timestamp");
Expect(P.StartTimer("lead","battleCharge"),"new selection restarts timer");
Expect(P.StartTimer(null,"lead"),"fresh equip can choose");
Expect(P.MaximumRank(0)==0 && P.MaximumRank(1)==1 && P.MaximumRank(2)==1 &&
       P.MaximumRank(3)==2 && P.MaximumRank(4)==2 && P.MaximumRank(5)==3 && P.MaximumRank(20)==3,"novice tiers 1/3/5 and cap 3");
Console.WriteLine("PASS 9 attunement policy checks");
static void Expect(bool yes,string label){if(!yes)throw new Exception(label);}
