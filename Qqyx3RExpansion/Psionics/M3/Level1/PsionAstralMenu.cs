namespace Qqyx3RExpansion.Psionics;

// The menu token is an order-independent combinatorial rank. No mutable reference
// escapes into ManifestPlan. Choice IDs and the first three legacy tokens are stable.
internal static class PsionAstralMenu {
    internal sealed record Entry(string Id, int Weight, string English, string Chinese, string Detail);
    internal static readonly Entry[] Entries = {
        new("hide", 1, "Toughness", "外皮", "+5 HP"),
        new("speed", 1, "Celerity", "快速", "+10 ft. land speed / 陆速 +10 尺"),
        new("deflection", 1, "Deflection", "偏斜", "+1 deflection AC / +1 偏斜 AC"),
        new("cleave", 1, "Cleave", "顺势斩", "Cleave feat / 获得顺势斩专长"),
        new("fly", 1, "Fly", "飞行", "Wings and difficult terrain immunity; no separate aerial movement / 有翼，免困难地形；没有独立空中移动"),
        new("slam", 1, "Improved Slam", "精通挥击", "Increases slam damage dice / 提高挥击伤害骰"),
        new("mobility", 1, "Mobility", "灵活移动", "Mobility feat / 获得灵活移动专长"),
        new("power-attack", 1, "Power Attack", "猛力攻击", "Power Attack feat / 获得猛力攻击专长"),
        new("resist-fire", 1, "Resistance: fire", "抗力 · 火焰", "+5"),
        new("resist-cold", 1, "Resistance: cold", "抗力 · 寒冷", "+5"),
        new("resist-acid", 1, "Resistance: acid", "抗力 · 强酸", "+5"),
        new("resist-electricity", 1, "Resistance: electricity", "抗力 · 电击", "+5"),
        new("resist-sonic", 1, "Resistance: sonic", "抗力 · 音波", "+5"),
        new("energy-fire", 2, "Energy Touch: fire", "能量之触 · 火焰", "+1d4"),
        new("energy-electricity", 2, "Energy Touch: electricity", "能量之触 · 电击", "+1d4"),
        new("energy-cold", 2, "Energy Touch: cold", "能量之触 · 寒冷", "+1d4"),
        new("energy-acid", 2, "Energy Touch: acid", "能量之触 · 强酸", "+1d4"),
        new("extra-attack", 2, "Extra Attack", "额外攻击", "2 slams if Medium or smaller; 3 if Large or larger / 中型及以下 2 次挥击，大型及以上 3 次"),
        new("heal", 2, "Fast Healing", "快速医疗", "2 HP per round; destroyed at 0 HP / 每轮恢复 2 HP；0 HP 时摧毁"),
        new("heavy-deflection", 2, "Heavy Deflection", "高等偏斜", "+4 deflection AC / +4 偏斜 AC"),
        new("improved-hide", 2, "Improved Toughness", "高等外皮", "+15 HP"),
        new("improved-critical", 2, "Improved Critical", "精通重击", "Doubles slam threat range / 挥击重击威胁范围翻倍"),
        new("improved-dr", 2, "Improved DR", "精通伤害减免", "+3 DR/magic / 伤害减免 +3／魔法"),
        new("muscle", 2, "Muscle", "臂力", "+4 STR / +4 力量"),
        new("pounce", 2, "Pounce", "突袭", "Full attack on charge / 冲锋后全力攻击"),
        new("smite", 2, "Smite", "重击", "Once per day: arm it, then your next landed strike adds HD damage / 每天一次，手动准备后下一次命中追加等于 HD 的伤害"),
        new("blindsight", 4, "Blindsight", "盲视", "60 ft. blindsight / 60 尺盲视"),
        new("extra-hide", 4, "Extra Toughness", "高等外皮", "+30 HP"),
        new("extreme-dr", 4, "Extreme DR", "终极伤害减免", "+6 DR/magic / 伤害减免 +6／魔法"),
        new("extreme-deflection", 4, "Extreme Deflection", "终极偏斜", "+8 deflection AC / +8 偏斜 AC"),
        new("invisibility", 4, "Natural Invisibility", "天然隐形", "Permanent even during attacks; cannot be dispelled / 攻击不解除，不可驱散"),
        new("sr", 4, "Power Resistance", "异能抗力", "SR 10 + HD / 法术抗力 10 + HD"),
        new("rend", 4, "Rend", "撕扯", "Claws; two hits on the same target per round cause 2d6 + 1.5 × STR modifier / 改为爪抓；同轮两次命中同一目标追加 2d6 + 1.5 倍力量调整值"),
        // Append only: existing indices and their encoded save tokens are stable.
        new("outflank", 2, "Outflank", "包抄", "Outflank teamwork feat / 获得团队专长包抄"),
    };
    private const int LegacyEntryCount = 33, OutflankIndex = LegacyEntryCount;
    private static readonly int[] Offsets = BuildOffsets();
    internal const int MaximumExtra = 16;

    internal static int Tier(int cost) => cost >= 1 && cost <= 17 && cost % 2 == 1 ? (cost + 1) / 2 : 0;
    internal static int Budget(int tier) => tier switch { >= 1 and <= 3 => 1, >= 4 and <= 6 => 2, 7 or 8 => 4, 9 => 8, _ => 0 };
    internal static int Top(int tier) => Math.Min(Budget(tier), 4);
    private const int SwiftBit = 1 << 30, ExtendedBit = 1 << 29, OutflankBit = 1 << 28;
    private static readonly Dictionary<string,int> ExtendedTokens = new(StringComparer.Ordinal);
    private static readonly List<int[]> ExtendedPicks = new();
    internal static bool Swift(int token) => token >= 0 && (token & SwiftBit) != 0;
    internal static int WithSwift(int token,bool swift) => token < 0 ? token : (token & ~SwiftBit) | (swift ? SwiftBit : 0);
    internal static bool Accepts(int tier, int token) => Accepts(tier,token,Entries.Length);
    internal static bool Accepts(int tier, int token,int ranks) => TryDecode(token,out var choices) && Valid(tier,choices,true,ranks);
    internal static bool Partial(int tier, int token,int ranks=0) => TryDecode(token,out var choices) && Valid(tier,choices,false,ranks);
    internal static bool Valid(int tier, IEnumerable<int> choices, bool full, int ranks=0) =>
        TryBudget(tier,choices,ranks,full,out _,out _);

    internal static bool TryBudget(int tier,IEnumerable<int> choices,int ranks,bool full,out int spent,out int boosted) {
        spent=0;
        boosted=0;
        int budget=Budget(tier), top=Top(tier);
        if(budget==0) return false;
        var families=new HashSet<string>(StringComparer.Ordinal);
        int[] count=new int[3];
        foreach(int i in choices) {
            if(i<0||i>=Entries.Length) return false;
            var e=Entries[i];
            string family=e.Id.StartsWith("resist-")?"resist":e.Id.StartsWith("energy-")?"energy":e.Id;
            if(e.Weight>top||!families.Add(family)) return false;
            count[e.Weight==4?2:e.Weight==2?1:0]++;
        }
        bool valid=false;
        // A base pick must identify each represented menu. Extras can repeat that
        // menu, but can never give access to another one. Check all legal splits
        // because the user may choose the buttons in any order.
        for(int a=count[0]==0?0:1;a<=count[0]&&a<=budget;a++)
        for(int b=count[1]==0?0:1;b<=count[1]&&a+2*b<=budget;b++)
        for(int c=count[2]==0?0:1;c<=count[2]&&a+2*b+4*c<=budget;c++) {
            int baseWeight=a+2*b+4*c;
            int added=count[0]+count[1]+count[2]-a-b-c;
            if(added>ranks || (full&&baseWeight!=budget) || (valid&&baseWeight<spent)) continue;
            if(!valid||baseWeight>spent||added<boosted) {spent=baseWeight;boosted=added;}
            valid=true;
        }
        return valid;
    }
    internal static int Default(int tier) => tier switch {
        <= 3 => 0, <= 6 => Encode(new[] { Index("improved-hide") }),
        <= 8 => Encode(new[] { Index("extra-hide") }),
        _ => Encode(new[] { Index("extra-hide"), Index("extreme-deflection") }),
    };

    internal static int Index(string id) => Array.FindIndex(Entries, entry => entry.Id == id);
    internal static int[] Choices(int token) => TryDecode(token, out var indices) ? indices : Array.Empty<int>();
    internal static bool Has(IEnumerable<int> picks, string id) => picks.Contains(Index(id));

    private static int Choose(int n, int k) {
        if (n < k || k < 0) return 0;
        long x = 1;
        for (int i = 1; i <= k; i++) x = x * (n + 1 - i) / i;
        return (int)x;
    }
    private static int[] BuildOffsets() {
        var result = new int[10];
        result[0] = 3;
        for (int i = 1; i < result.Length; i++) result[i] = result[i - 1] + Choose(LegacyEntryCount, i - 1);
        return result;
    }
    internal static int Encode(IEnumerable<int> picks) {
        int[] indices = picks.OrderBy(x => x).ToArray();
        if (indices.Length == 1 && indices[0] is >= 0 and <= 2) return indices[0];
        if (indices.Any(i => i < 0 || i >= Entries.Length)
            || indices.Distinct().Count() != indices.Length) return -1;
        if(indices.Length>8) {
            string key=string.Join(",",indices);
            if(ExtendedTokens.TryGetValue(key,out int token)) return token;
            token=ExtendedBit|ExtendedPicks.Count;
            ExtendedPicks.Add(indices);
            ExtendedTokens.Add(key,token);
            return token;
        }
        // The new option occupies its own bit; the remaining picks retain the
        // exact old combinatorial encoding, including the original singleton IDs.
        if (indices.Length > 0 && indices[indices.Length - 1] == OutflankIndex)
            return OutflankBit | Encode(indices.Take(indices.Length - 1));
        int rank = Offsets[indices.Length];
        for (int i = 0; i < indices.Length; i++) rank += Choose(indices[i], i + 1);
        return rank;
    }

    private static bool TryDecode(int token, out int[] indices) {
        indices = Array.Empty<int>();
        if(token<0) return false;
        token &= ~SwiftBit;
        if((token&ExtendedBit)!=0) {
            int i=token&~ExtendedBit;
            if(i>=ExtendedPicks.Count) return false;
            indices=(int[])ExtendedPicks[i].Clone();
            return true;
        }
        if ((token & OutflankBit) != 0) {
            if (!TryDecode(token & ~OutflankBit, out var rest) || rest.Length >= 8) return false;
            indices = rest.Append(OutflankIndex).ToArray();
            return Encode(indices) == token;
        }
        if (token is >= 0 and <= 2) { indices = new[] { token }; return true; }
        if (token < 3 || token >= Offsets[9]) return false;
        int count = 0;
        while (count < 8 && token >= Offsets[count + 1]) count++;
        int rank = token - Offsets[count], current = LegacyEntryCount - 1;
        indices = new int[count];
        for (int k = count; k > 0; k--) {
            while (Choose(current, k) > rank) current--;
            indices[k - 1] = current;
            rank -= Choose(current--, k);
        }
        // Reject noncanonical alternate encodings of the three legacy picks.
        return rank == 0 && Encode(indices) == token;
    }
}

