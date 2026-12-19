using Qqyx3RExpansion.NineSwords;

var blocked = new Ally("finishing reaction",true,false);
var noRoute = new Ally("no route",false,true);
var willing = new Ally("can react",true,true);
var candidates = WhiteRavenPolicy.ChargeBonusCandidates(new []{blocked,noRoute,willing,blocked},a=>a.WeaponAndRoute);
Expect(candidates.SequenceEqual(new[]{blocked,willing}),"count route and weapon, not reaction eligibility; deduplicate");
Expect(candidates.Where(a=>a.ReactionAvailable).SequenceEqual(new[]{willing}),"drop legal attack candidates that cannot react for prompts");
Expect(WhiteRavenPolicy.ChargeAttackBonus(candidates.Length)==6,"2 per eligible including leader");
Expect(WhiteRavenPolicy.ChargeAttackBonus(0)==2,"leader alone");
var order = new List<string>();
WhiteRavenPolicy.AbortSequence(()=>order.Add("strike"),()=>order.Add("lead"),()=>order.Add("delivery"));
Expect(order.SequenceEqual(new[]{"strike","lead","delivery"}),"cancels pending real attacks before interrupting delivery");
Expect(!WhiteRavenPolicy.AttackSequenceFinished(true,true,false,false),"running pounce blocks next ally");
Expect(!WhiteRavenPolicy.AttackSequenceFinished(true,true,true,true),"projectile blocks next ally");
Expect(WhiteRavenPolicy.AttackSequenceFinished(true,true,true,false),"advance only after native attack and projectile finish");
Expect(WhiteRavenPolicy.AttackSequenceFinished(true,false,false,false),"failed path ends when delivery settles");
Console.WriteLine("PASS 9 White Raven sequence checks");
static void Expect(bool value,string description){if(!value)throw new InvalidOperationException(description);}
record Ally(string Name,bool WeaponAndRoute,bool ReactionAvailable);
