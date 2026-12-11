namespace Qqyx3RExpansion.Psionics;

internal static class PsionL4Choices {
    internal const string Door="dimension-door-psionic", Morph="metamorphosis", Planar="planar-apotheosis",
        Mindwipe="mindwipe", Dominate="dominate-psionic", Bonds="burrowing-bonds", Vampire="psychic-vampire",
        Crystal="crystalstorm", Twist="dimension-twist", Breath="gemstone-breath", Forecast="offensive-precognition";

    internal static bool HasPanel(string id) => id is Door or Morph or Planar or Mindwipe or Dominate
        or Bonds or Vampire or Crystal or Twist or Breath or PsionL5Feedback.Id or PsionL5Current.Id or PsionL5Buffer.Id or "time-hop-mass";
    internal static int DominateFixed(int menu) => 2*(menu%3) + ((menu/3) switch { 0=>0, 1=>1, 2=>2, _=>4 });
    internal static int DominateCount(int extra,int menu) => 1+(extra-DominateFixed(menu))/2;
    internal static int Size(int menu) => menu & 15;
    internal static int Second(int menu) => menu >> 4;

    internal static bool Accepts(string id, PsionicCastOptions c) {
        int e=c.Extra, m=c.MenuOption;
        if(e<0 || m<0) return false;
        return id switch {
            PsionL5Current.Id => m<=e/4,
            PsionL5Buffer.Id => PsionL5Buffer.Format(e,m),
            "time-hop-mass" => e==0 && m<60,
            PsionL5Feedback.Id => e==0 && PsionL5Feedback.Format(m),
            Door or Planar => m<=1 && e is 0 or 6,
            Morph => m<PsionL4Utility.FormCount && e==0,
            Mindwipe => m<=e/3 && (e-3*m)%2==0,
            Dominate => m<=11 && e>=DominateFixed(m) && (e-DominateFixed(m))%2==0,
            Bonds or Twist => Size(m)<=4 && e%2==0 && Size(m)+Second(m)<=e/2,
            Crystal => m%2==0 && m<=e,
            Vampire => m<=5 && e==0,
            Breath => m==0 && e<=8 && e%2==0,
            _ => true,
        };
    }
    internal static int Difficulty(string id,PsionicCastOptions c) => id switch {
        PsionL5Current.Id => (c.Extra-4*c.MenuOption)/2,
        Mindwipe => (c.Extra-3*c.MenuOption)/2,
        Bonds => Second(c.MenuOption),
        Dominate => c.Extra/2,
        _=>0,
    };

    // The UI and cast validator consume the same encoded budget. Each axis buys
    // only its own option; replacing a timing/type choice preserves other purchases.
    internal static PsionicCastOptions Nudge(string id,PsionicCastOptions c,int axis,int d) {
        int e=c.Extra,m=c.MenuOption;
        return (id,axis) switch {
            ("time-hop-mass",0) => new(e,m+d),
            (PsionL5Buffer.Id,_) => PsionL5Buffer.Nudge(c,axis,d),
            (PsionL5Current.Id,0) => new(e+d,m),
            (PsionL5Current.Id,1) => new(e+4*d,m+d),
            (PsionL5Feedback.Id,_) => PsionL5Feedback.Nudge(c,axis,d),
            (Door or Planar,0) => new(e,m+d),
            (Door or Planar,1) => new(e+6*d,m),
            (Morph or Vampire,0) => new(e,m+d),
            (Mindwipe,0) => new(e+3*d,m+d),
            (Mindwipe,1) => new(e+2*d,m),
            (Crystal,0) => new(e+d,m),
            (Crystal,1) when m+2*d>=0 => new(e+2*d,m+2*d),
            (Bonds or Twist,0) when Size(m)+d is >=0 and <=4 => new(e+2*d,m+d),
            (Bonds or Twist,1) when Second(m)+d>=0 => new(e+2*d,m+16*d),
            (Bonds or Twist,2) => new(e+2*d,m),
            (Dominate,0) when m%3+d is >=0 and <=2 => new(e+2*d,m+d),
            (Dominate,1) when m/3+d is >=0 and <=3 => new(e+DominateFixed(m+3*d)-DominateFixed(m),m+3*d),
            (Dominate,2) => new(e+2*d,m),
            (Breath,0) => new(e+2*d,m),
            _=>new(-1,-1),
        };
    }
}
