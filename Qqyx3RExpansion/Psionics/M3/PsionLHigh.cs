using Kingmaker.EntitySystem.Entities;
using Kingmaker.Utility;

namespace Qqyx3RExpansion.Psionics;

internal static class PsionLHigh {
    internal static readonly PsionLearning.Power[] TenthRank = {
        new(PsionL10.Iron, PsionL10.IronBlueprint, "Iron Defense", "铁壁防御", 10, 19, 2),
        new(PsionL10.Destruction, PsionL10.DestructionBlueprint, "Absolute Destruction", "绝对毁灭", 10, 19, 1),
        new(PsionL10.Slash, PsionL10.SlashBlueprint, "Thousand-Thought Slaughter Field", "千念斩域", 10, 19, 1),
#if QQYX_3R_112
        new(PsionL10LegendaryDispel.Id,PsionL10LegendaryDispel.Blueprint,PsionL10LegendaryDispel.NameEn,
            PsionL10LegendaryDispel.NameZh,10,PsionL10.BaseCost,1),
#endif
    };

    // Group by ownership, never by a global display sort. Catalog order remains stable.
    internal static readonly PsionLearning.Power[] Powers=PsionL6Offense.Powers.Concat(PsionL6Support.Powers)
        .Concat(PsionL6Null.Powers).Concat(PsionL6Temporal.Powers)
        .Concat(PsionL7.Powers).Concat(PsionL8.Powers).Concat(PsionL9.Powers).Concat(TenthRank).ToArray();

    internal static void Configure() {
        ConfigureGroup("sixth offense",PsionL6Offense.Configure);
        ConfigureGroup("sixth support",PsionL6Support.Configure);
        ConfigureGroup("null field",PsionL6Null.Configure);
        ConfigureGroup("temporal acceleration",PsionL6Temporal.Configure);
        ConfigureGroup("seventh",PsionL7.Configure);
        ConfigureGroup("eighth",PsionL8.Configure);
        ConfigureGroup("ninth",PsionL9.Configure);
        ConfigureGroup("tenth",PsionL10.Configure);
#if QQYX_3R_112
        ConfigureGroup("legendary dispel",PsionL10LegendaryDispel.Configure);
#endif
        var missing=Powers.Where(p=>!p.TryAbility(out _)).Select(p=>p.Id).ToArray();
        if(missing.Length>0) throw new InvalidOperationException("Unregistered high rank powers: "+string.Join(", ",missing));
        if(Powers.Any(p=>p.Rank is <6 or >10 || p.Cost!=2*p.Rank-1)
            || PsionLearning.Catalog.Select(p=>p.Guid).Distinct(StringComparer.Ordinal).Count()!=PsionLearning.Catalog.Length)
            throw new InvalidOperationException("High rank catalog or GUID mismatch.");
        Main.Log?.Log("[Psionics] High ranks: "+string.Join("/",Enumerable.Range(6,5).Select(r=>Powers.Count(p=>p.Rank==r))));
    }
    private static void ConfigureGroup(string name,Action action) {
        try {action();}
        catch(Exception ex){Main.Log?.Error("[Psionics] "+name+" registration: "+ex);}
    }

    internal static bool ValidTarget(ManifestPlan plan,UnitEntityData caster,TargetWrapper target)=>
        plan.PowerLevel switch {
            6=>PsionL6Offense.Powers.Any(p=>p.Id==plan.Power.Id)?PsionL6Offense.ValidTarget(plan,caster,target):
                PsionL6Support.Powers.Any(p=>p.Id==plan.Power.Id)?PsionL6Support.ValidTarget(plan,caster,target):
                PsionL6Temporal.Powers.Any(p=>p.Id==plan.Power.Id)?PsionL6Temporal.ValidTarget(plan,caster,target):
                PsionL6Null.ValidTarget(plan,caster,target),
            7=>PsionL7.ValidTarget(plan,caster,target),
            8=>PsionL8.ValidTarget(plan,caster,target),
            9=>PsionL9.ValidTarget(plan,caster,target),
#if QQYX_3R_112
            10 when plan.Power.Id==PsionL10LegendaryDispel.Id=>PsionL10LegendaryDispel.ValidTarget(plan,caster,target),
#endif
            10=>PsionL10.ValidTarget(plan,caster,target),
            _=>false,
        };

    internal static int? Range(string id,int ml)=>id switch {
        "disintegrate-psionic" or "energy-barrage" or "energy-trap" or "crystallize" or "stygian-conflagration"=>100+10*ml,
        "decerebrate" or "psionic-banishment" or "dispelling-buffer" or "time-hop-mass" or "microcosm"=>25+5*(ml/2),
        "tornado-blast"=>400+40*ml,
        PsionL10.Destruction=>PsionL10.LongRange(ml),
        PsionL10.Slash=>PsionL10.SlashRange,
#if QQYX_3R_112
        PsionL10LegendaryDispel.Id=>PsionL10LegendaryDispel.RangeFeet(ml),
#endif
        "stygian-bolt"=>120,
        _=>null,
    };
}
