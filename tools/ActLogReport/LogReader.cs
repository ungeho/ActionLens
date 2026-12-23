using System.Globalization;

namespace ActLogReport;

sealed record Stats(int Job, int Str, int Dex, int Vit, int Int, int Mnd, int Piety, int AttackPower, int DirectHit, int Crit,
    int AttackMagic, int HealMagic, int Determination, int SkillSpeed, int SpellSpeed, int Tenacity);

sealed record Situation(Stats? Stats, int? Level, int? MaxLevel, int PartyCount, int? RoleBonusPercent, string PartyNote, string Food);

sealed record StatusEvent(DateTimeOffset Time, uint Id, string Name, bool Gained, double Duration);

sealed class Hit
{
    public required DateTimeOffset Time;
    public required long Amount;
    public long Hp, MaxHp;
    /// <summary>ログの印によるクリティカル。継続回復・継続ダメージの行には印がないので null。</summary>
    public bool? Crit;

    /// <summary>値の大きさだけから推定した、上側の群。推定は値を除く理由にしない。</summary>
    public bool UpperGroup;
    public bool Aggregated;

    /// <summary>ログに書かれた量の欄。読み取りを後から見直せるように残す。</summary>
    public string Raw = "";

    /// <summary>そのとき自分に付いていた、すべてのステータス。補正の候補の一覧にないものを見つけるため。</summary>
    public List<uint> Statuses = [];
    public string Attribution = "", Target = "";
    public List<uint> Modifiers = [];
}

sealed class Use
{
    public required Technique Technique;
    public required DateTimeOffset Time;
    public required Situation Situation;
    public bool ByPet;
    public string Sequence = "";
    public readonly List<Hit> Hits = [];
}

sealed class LogData
{
    public readonly List<Use> Uses = [];
    public readonly List<StatusEvent> Statuses = [];
    public readonly List<string> Warnings = [];
    public readonly Dictionary<uint, string> StatusNames = [];
    public string GameVersion = "不明", PluginVersion = "不明";
    public int UnassignedHeals;
}

/// <summary>ACT のネットワークログを読む。キャラクターの名前とIDは結果に残さない。</summary>
sealed class LogReader
{
    readonly LogData data = new();
    readonly Dictionary<string, (int Job, int Level)> actors = [];
    readonly HashSet<string> pets = [];
    readonly Dictionary<(uint Id, string Source), DateTimeOffset?> active = [];
    readonly List<(uint Id, DateTimeOffset Time)> removed = [];
    readonly Dictionary<string, string> targetLabels = [];
    string self = "";
    Stats? stats;
    int? level, maxLevel;
    List<string> party = [];
    bool partySeen;
    int badLines;

    public static LogData Read(IEnumerable<string> paths, TimeOnly? from, TimeOnly? to)
    {
        var reader = new LogReader();
        foreach (var path in paths)
        {
            // ACT が書き込み中でも読めるようにする。
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var text = new StreamReader(stream);
            while (text.ReadLine() is { } line)
            {
                try { reader.Line(line.Split('|'), from, to); }
                catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException or ArgumentException) { reader.badLines++; }
            }
        }

        var data = reader.data;
        if (reader.self == "") data.Warnings.Add("自分のキャラクターを示す行(02)がない。ACT を起動してからエリアを移動すると記録される。");
        if (reader.badLines > 0) data.Warnings.Add($"読み取れなかった行: {reader.badLines}");
        if (data.UnassignedHeals > 0) data.Warnings.Add($"対象の技に結び付けられなかった、自分への継続回復: {data.UnassignedHeals}");
        return data;
    }

    static uint Hex(string s) => uint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    static long Long(string s) => long.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : 0;
    static DateTimeOffset Time(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture);

    void Line(string[] f, TimeOnly? from, TimeOnly? to)
    {
        if (f.Length < 3) return;
        switch (f[0])
        {
            case "01": active.Clear(); return;
            case "02":
                if (self != f[2]) { self = f[2]; active.Clear(); pets.Clear(); }
                if (actors.TryGetValue(self, out var me)) level = me.Level;
                return;
            case "03":
                actors[f[2]] = ((int)Hex(f[4]), (int)Hex(f[5]));
                if (self != "" && f[6] == self) pets.Add(f[2]); else pets.Remove(f[2]);
                if (f[2] == self) level = actors[f[2]].Level;
                return;
            case "11":
                partySeen = true;
                party = f.Skip(3).Take(Int(f[2])).Where(x => x.Length == 8).ToList();
                return;
            case "12":
                // 末尾は個人を識別できるIDとハッシュなので読まない。2026.11.25 の実ログ(プラグイン 3.0.3.7)は数値が16個で、
                // LogGuide の例にある用途不明の1項目がない。どちらの形式でも、最後の数値を不屈とみなす。
                var s = f.Skip(2).Take(f.Length - 4).Select(Int).ToArray();
                if (s.Length is not (16 or 17)) throw new FormatException("能力値の行の項目数が想定と違う。");
                stats = new(s[0], s[1], s[2], s[3], s[4], s[5], s[6], s[7], s[8], s[9], s[10], s[11], s[12], s[13], s[14], s[^1]);
                return;
            case "38" when self != "" && f[2] == self && f[4].Length >= 7:
                // 下位バイトから、ジョブ・現在レベル・最大レベルとみられる並び。
                var packed = Hex(f[4]);
                level = (int)((packed >> 8) & 0xFF);
                maxLevel = (int)((packed >> 16) & 0xFF);
                return;
            case "261": Combatant(f); return;
            case "250":
                var at = f[2].IndexOf("Game Version: ", StringComparison.Ordinal);
                if (at >= 0) data.GameVersion = f[2][(at + 14)..].Trim();
                return;
            case "253": data.PluginVersion = f[2].Split('(')[0].Replace("FFXIV_ACT_Plugin Version:", "").Trim(); return;
            case "26" when self != "" && f[7] == self: Gain(f); return;
            case "30" when self != "" && f[7] == self: Lose(f); return;
            case "21" or "22" or "24" when self != "": break;
            default: return;
        }

        var time = Time(f[1]);
        var clock = TimeOnly.FromTimeSpan(time.TimeOfDay);
        if ((from is { } a && clock < a) || (to is { } b && clock > b)) return;
        if (f[0] == "24") Tick(f, time); else Ability(f, time);
    }

    void Combatant(string[] f)
    {
        if (f[2] == "Remove") return;
        var kv = new Dictionary<string, string>();
        for (var i = 4; i + 1 < f.Length - 1; i += 2) kv[f[i]] = f[i + 1];
        if (kv.TryGetValue("OwnerID", out var owner)) { if (self != "" && owner == self) pets.Add(f[3]); else pets.Remove(f[3]); }
        actors.TryGetValue(f[3], out var actor);
        if (kv.TryGetValue("Job", out var job)) actor.Job = Int(job);
        if (kv.TryGetValue("Level", out var lv)) { actor.Level = Int(lv); if (f[3] == self) level = actor.Level; }
        actors[f[3]] = actor;
    }

    void Gain(string[] f)
    {
        var (id, time) = (Hex(f[2]), Time(f[1]));
        var duration = double.Parse(f[4], CultureInfo.InvariantCulture);
        active[(id, f[5])] = duration is > 0 and < 9000 ? time.AddSeconds(duration + 3) : null;
        data.Statuses.Add(new(time, id, f[3], true, duration));
        data.StatusNames[id] = f[3];
    }

    void Lose(string[] f)
    {
        var (id, time) = (Hex(f[2]), Time(f[1]));
        active.Remove((id, f[5]));
        removed.Add((id, time));
        data.Statuses.Add(new(time, id, f[3], false, 0));
    }

    List<uint> ActiveIds(DateTimeOffset time) =>
        active.Where(x => x.Value is null || x.Value > time).Select(x => x.Key.Id).Distinct().Order().ToList();

    Situation Now(DateTimeOffset time)
    {
        var ids = ActiveIds(time);
        var food = (ids.Contains(48), ids.Contains(49)) switch { (true, true) => "食事・薬", (true, false) => "食事", (false, true) => "薬", _ => "食事・薬なし" };
        int? bonus;
        string note;
        if (party.Count <= 1) { bonus = 0; note = partySeen ? "ソロ" : "PT情報の行なし。ソロとみなす"; }
        else
        {
            var jobs = party.Select(p => actors.TryGetValue(p, out var a) ? a.Job : 0).ToList();
            bonus = jobs.Contains(0) ? null : jobs.Select(Definitions.RoleOf).OfType<string>().Distinct().Count();
            note = bonus is null ? "ジョブ不明のPTメンバーあり" : "PT構成からの推定";
        }

        return new(stats, level, maxLevel, Math.Max(1, party.Count), bonus, note, food);
    }

    void Ability(string[] f, DateTimeOffset time)
    {
        var byPet = pets.Contains(f[2]);
        if (f[2] != self && !byPet) return;
        var id = Hex(f[4]);
        if (Definitions.Techniques.FirstOrDefault(t => t.ActionIds.Contains(id)) is not { } technique) return;

        var sequence = f.Length > 44 ? f[44] : "";
        var last = data.Uses.LastOrDefault(u => u.Technique == technique);
        var sameCast = last is not null && sequence != "" && last.Sequence == sequence;
        // 長押し型は、同じアクションの行が繰り返し出る可能性がある。新しい使用ではなく、ヒットとして数える。
        var repeated = last is not null && technique.Kind == TechniqueKind.Damage && (time - last.Time).TotalSeconds < technique.WindowSeconds;
        Use use;
        if (sameCast || repeated) use = last!;
        else data.Uses.Add(use = new() { Technique = technique, Time = time, Situation = Now(time), ByPet = byPet, Sequence = sequence });

        for (var i = 8; i + 1 < Math.Min(24, f.Length); i += 2)
        {
            if (!uint.TryParse(f[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var flags)) continue;
            var kind = flags & 0xFF;
            if (technique.Kind == TechniqueKind.DirectHeal && kind == 4 && (technique.HealsSelfByAttack || f[6] == self))
                use.Hits.Add(MakeHit(time, Decode(f[i + 1]), f[i + 1], f[24], f[25], (flags & 0x200000) != 0, "アクションの行"));
            else if (technique.Kind == TechniqueKind.Damage && kind is 3 or 5 or 6)
            {
                var hit = MakeHit(time, Decode(f[i + 1]), f[i + 1], f[24], f[25], (flags & 0x2000) != 0, "アクションの行");
                hit.Target = Label(f[6]);
                use.Hits.Add(hit);
            }
        }
    }

    Hit MakeHit(DateTimeOffset time, long amount, string raw, string hp, string maxHp, bool? crit, string attribution)
    {
        var statuses = ActiveIds(time);
        return new()
        {
            Time = time, Amount = amount, Raw = raw, Hp = Long(hp), MaxHp = Long(maxHp), Crit = crit, Attribution = attribution,
            Statuses = statuses, Modifiers = statuses.Where(Definitions.HealModifiers.Contains).ToList(),
        };
    }

    /// <summary>21/22 の行の量。上位2バイトが値で、0x4000 が立つときは最下位バイトを最上位に足す。</summary>
    static long Decode(string raw)
    {
        var v = Hex(raw);
        return (v & 0x4000) != 0 ? ((v & 0xFF) << 16) | (v >> 16) : v >> 16;
    }

    string Label(string id)
    {
        if (!targetLabels.TryGetValue(id, out var label)) targetLabels[id] = label = $"対象{targetLabels.Count + 1}";
        return label;
    }

    void Tick(string[] f, DateTimeOffset time)
    {
        var effect = Hex(f[5]);
        if (f[4] == "DoT")
        {
            if (f[17] != self) return;
            var use = data.Uses.LastOrDefault(u => u.Technique.Kind == TechniqueKind.Damage && InWindow(u, time)
                && (effect == 0 || u.Technique.StatusIds.Contains(effect)));
            if (use is null) return;
            var hit = MakeHit(time, Hex(f[6]), f[6], f[7], f[8], null, effect == 0 ? "効果IDなし" : $"効果ID {effect}");
            hit.Aggregated = effect == 0;
            hit.Target = Label(f[2]);
            use.Hits.Add(hit);
            return;
        }

        if (f[4] != "HoT" || f[2] != self) return;
        List<uint> candidates;
        string how;
        if (effect != 0) { candidates = [effect]; how = $"効果ID {effect}"; }
        else
        {
            candidates = ActiveIds(time).Where(Definitions.HotStatuses.Contains).ToList();
            how = "付与中の継続回復から";
            if (candidates.Count == 0)
            {
                candidates = removed.Where(r => Definitions.HotStatuses.Contains(r.Id) && (time - r.Time).TotalSeconds is >= 0 and <= 1).Select(r => r.Id).Distinct().ToList();
                how = "効果の解除の直後";
            }

            if (candidates.Count == 0 && data.Uses.LastOrDefault(u => u.Technique.Kind == TechniqueKind.GroundHot && InWindow(u, time)) is { } ground)
            {
                candidates = [ground.Technique.StatusIds[0]];
                how = "効果IDなし。設置型と推定";
            }
        }

        var uses = candidates
            .Select(c => data.Uses.LastOrDefault(u => u.Technique.StatusIds.Contains(c) && InWindow(u, time)))
            .OfType<Use>().Distinct().ToList();
        if (uses.Count == 0) { data.UnassignedHeals++; return; }
        foreach (var use in uses)
        {
            var hit = MakeHit(time, Hex(f[6]), f[6], f[7], f[8], null, how);
            hit.Aggregated = candidates.Count > 1;
            use.Hits.Add(hit);
        }
    }

    static bool InWindow(Use u, DateTimeOffset time) => (time - u.Time).TotalSeconds is var s && s >= -0.5 && s <= u.Technique.WindowSeconds;
}
