using System.Globalization;
using System.Text;

namespace ActLogReport;

/// <summary>ログに出ない条件。利用者が conditions.json に記入する。上の6項目はログから入り、記入欄の照合に使う。</summary>
sealed class Condition
{
    public string Job { get; set; } = "";
    public int Level { get; set; }
    public int Mnd { get; set; }
    public int Str { get; set; }
    public int Dex { get; set; }
    public int Determination { get; set; }
    public string? Tribe { get; set; }
    public string? WeaponName { get; set; }
    public int? WeaponMagicDamage { get; set; }
    public int? WeaponPhysicalDamage { get; set; }
    public double? WeaponDelay { get; set; }
    public int? WeaponItemLevel { get; set; }
    public int? RoleBonusPercent { get; set; }
    public string? Food { get; set; }
    public string? Notes { get; set; }

    public bool Matches(Situation s) => s.Stats is { } x && Definitions.JobName(x.Job) == Job && (s.Level ?? 0) == Level
        && x.Mnd == Mnd && x.Str == Str && x.Dex == Dex && x.Determination == Determination;

    public static Condition For(Situation s, string? tribe) => new()
    {
        Job = Definitions.JobName(s.Stats!.Job), Level = s.Level ?? 0, Mnd = s.Stats.Mnd, Str = s.Stats.Str, Dex = s.Stats.Dex,
        Determination = s.Stats.Determination, Tribe = tribe,
    };
}

static class Report
{
    /// <summary>乱数の幅の仮定。どれも実際の値として確かめたものではないので、判定には必ず両方を並べる。</summary>
    static readonly double[] AssumedWidths = [0.03, 0.05];

    /// <summary>上側の群とみなす、最小値に対する倍率。±5% の開き(約1.105倍)より大きく、最小のクリティカル倍率1.40より小さい。</summary>
    const double UpperGroupRatio = 1.25;

    /// <summary>上昇の付与・消失と、この秒数より近い tick は、補正の有無を決めない。</summary>
    const double BoundarySeconds = 0.5;

    /// <summary>印のない継続回復を、値の大きさだけで上側と下側に分ける。乱数の幅の仮定は使わず、値も変えない。</summary>
    public static void GuessCrits(LogData data)
    {
        foreach (var group in data.Uses.Where(u => u.Technique.Kind is TechniqueKind.PersonalHot or TechniqueKind.GroundHot)
            .GroupBy(u => (u.Technique.Key, Fingerprint(u.Situation))))
        {
            var hits = group.SelectMany(u => u.Hits).Where(h => !h.Aggregated).ToList();
            if (hits.Count < 2) continue;
            var limit = hits.Min(h => h.Amount) * UpperGroupRatio;
            foreach (var h in hits) h.UpperGroup = h.Amount > limit;
        }
    }

    static bool IsUpper(Hit h) => h.Crit ?? h.UpperGroup;

    static string Fingerprint(Situation s) => s.Stats is { } x
        ? $"{Definitions.JobName(x.Job)} Lv{s.Level?.ToString() ?? "?"} / MND {x.Mnd} 意志力 {x.Determination} スキルスピード {x.SkillSpeed} スペルスピード {x.SpellSpeed} クリティカル {x.Crit} 不屈 {x.Tenacity} / STR {x.Str} DEX {x.Dex} / ロールボーナス {s.RoleBonusPercent?.ToString() ?? "?"}% / {s.Food}"
        : "能力値の行(12)なし";

    static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);
    static double At(Use u, DateTimeOffset t) => (t - u.Time).TotalSeconds;
    static double? Potency(Use u)
    {
        var level = u.Situation.Level ?? 100;
        if (u.Technique.JobPotency is { } byJob) return u.Situation.Stats is { } x ? byJob(x.Job, level) : null;
        return u.Technique.Potency(level);
    }
    static bool Foreign(Use u, Hit h) => h.Modifiers.Except(u.Technique.OwnBoosts).Any();
    static bool Boosted(Use u, Hit h) => h.Modifiers.Intersect(u.Technique.OwnBoosts).Any();
    static bool NearChange(LogData data, Use u, Hit h) =>
        data.Statuses.Any(s => u.Technique.OwnBoosts.Contains(s.Id) && Math.Abs((s.Time - h.Time).TotalSeconds) < BoundarySeconds);

    static string StatusName(uint id) => id switch
    {
        Definitions.AsylumBoost => "被回復上昇(アサイラム)",
        Definitions.PhysisBoost => "被回復上昇(ピュシスII)",
        _ => $"ID {id}",
    };

    public static string Summary(LogData data, List<Condition> conditions)
    {
        var b = new StringBuilder();
        b.AppendLine("# 実機検証ログの集計").AppendLine();
        b.AppendLine($"- ログのゲームバージョン: {data.GameVersion} / FFXIV_ACT_Plugin: {data.PluginVersion}");
        b.AppendLine($"- ログからの自動抽出。継続回復の行にはクリティカルの印がない。「推定」は、最小値の{F(UpperGroupRatio, "0.00")}倍を超えた値に付けた目印で、確認済みではない。");
        b.AppendLine("- **乱数の幅(±3%、±5%)はどちらも仮定で、確認済みの値ではない。** 実測値は、仮定に合わなくても除かず、すべて下の表と observations.csv に残す。");
        b.AppendLine("- 秒は、発動の行からの時間。ログの受信時刻なので、サーバー内の判定の順序とは少しずれうる。");
        foreach (var w in data.Warnings) b.AppendLine($"- **注意:** {w}");
        if (data.Uses.Count == 0) return b.AppendLine().AppendLine("対象の技の使用が見つからなかった。").ToString();

        b.AppendLine().AppendLine("## 使用ごとの記録");
        var n = 0;
        foreach (var u in data.Uses.OrderBy(u => u.Time)) AppendUse(b, data, conditions, u, ++n);
        AppendSpreads(b, data);
        AppendComparisons(b, data);
        return b.ToString();
    }

    static void AppendUse(StringBuilder b, LogData data, List<Condition> conditions, Use u, int number)
    {
        b.AppendLine().AppendLine($"### {number}. {u.Technique.Name} {u.Time:HH:mm:ss.fff}{(u.ByPet ? "(妖精が実行)" : "")}").AppendLine();
        b.AppendLine($"- 条件: {Fingerprint(u.Situation)}({u.Situation.PartyNote})");
        var filled = conditions.FirstOrDefault(c => c.Matches(u.Situation)) is { Tribe: not null } c && (c.WeaponMagicDamage ?? c.WeaponPhysicalDamage) is not null;
        b.AppendLine($"- 種族・武器: {(filled ? "記入あり" : "**未記入**(conditions.json)")}");

        if (u.Technique.Kind == TechniqueKind.Damage)
        {
            if (u.Hits.Count == 0) b.AppendLine("- ダメージの行が見つからなかった。録画で数える。");
            foreach (var g in u.Hits.GroupBy(h => h.Target))
                b.AppendLine($"- {g.Key}: **{g.Count()}回**({string.Join(" / ", g.Select(h => F(At(u, h.Time), "0.00")))}秒){(g.Any(h => h.Aggregated) ? " 効果IDのない行を含む。他の継続ダメージが混ざった可能性がある" : "")}");
            return;
        }

        if (u.Technique.Kind != TechniqueKind.DirectHeal)
            b.AppendLine($"- 回数: **{u.Hits.Count}回**{(u.Hits.Any(h => h.Aggregated) ? "(合算された行を含む。参考値)" : "")}");

        if (u.Hits.Count > 0)
        {
            b.AppendLine().AppendLine("| # | 秒 | 間隔 | 回復量 | クリティカル | HP満タン | 回復量を変える効果 | 備考 |").AppendLine("|---|---|---|---|---|---|---|---|");
            for (var i = 0; i < u.Hits.Count; i++)
            {
                var h = u.Hits[i];
                var gap = i == 0 ? "" : F((h.Time - u.Hits[i - 1].Time).TotalSeconds, "0.00");
                b.AppendLine($"| {i + 1} | {F(At(u, h.Time), "0.00")} | {gap} | {h.Amount} | {(h.Crit switch { true => "あり", false => "なし", _ => h.UpperGroup ? "推定" : "" })} | {(h.Hp >= h.MaxHp ? "はい" : "")} | {string.Join("、", h.Modifiers.Select(StatusName))} | {Note(data, u, h)} |");
            }
        }

        // 補正の候補の一覧にないものも示す。一覧の漏れに気付けるようにするため。
        var others = u.Hits.SelectMany(h => h.Statuses).Distinct().Where(s => !Definitions.HealModifiers.Contains(s) && !u.Technique.StatusIds.Contains(s))
            .Select(s => $"{data.StatusNames.GetValueOrDefault(s, "?")}({s})").ToList();
        if (u.Hits.Count > 0) b.AppendLine().AppendLine($"- そのほかに自分に付いていたステータス: {(others.Count == 0 ? "ログ上はなし" : string.Join("、", others) + "。回復量に影響しないことは確かめていない")}");

        if (u.Technique.Kind == TechniqueKind.DirectHeal) return;
        var events = data.Statuses.Where(s => At(u, s.Time) is var t && t >= -0.5 && t <= u.Technique.WindowSeconds
            && (Definitions.HealModifiers.Contains(s.Id) || u.Technique.StatusIds.Contains(s.Id))).OrderBy(s => s.Time).ToList();
        if (events.Count > 0) b.AppendLine();
        foreach (var e in events)
        {
            var name = u.Technique.StatusIds.Contains(e.Id) ? $"継続回復({u.Technique.Name})" : StatusName(e.Id);
            b.AppendLine($"- {F(At(u, e.Time), "0.00")}秒: {name}が{(e.Gained ? $"付与({F(e.Duration, "0.0")}秒)" : "**消失**")} [ステータス {e.Id}]");
        }
    }

    static string Note(LogData data, Use u, Hit h)
    {
        var notes = new List<string>();
        if (h.Aggregated) notes.Add("合算。比較から除外");
        if (Foreign(u, h)) notes.Add("他の補正あり。比較から除外");
        if (NearChange(data, u, h)) notes.Add($"上昇の付与・消失と{F(BoundarySeconds, "0.0")}秒未満。補正の有無は不確か");
        if (h.Attribution is "効果の解除の直後" or "効果IDなし。設置型と推定") notes.Add(h.Attribution);
        return string.Join("、", notes);
    }

    /// <summary>1威力あたりの値の集まり。クリティカルの扱いは呼び出し側で決める。</summary>
    sealed record Sample(double Mean, int Count, double Min, double Max)
    {
        /// <summary>乱数が ±width に収まると仮定したとき、乱数をかける前の値としてありうる範囲。下限が上限を超えたら、仮定では説明できない。</summary>
        public (double Low, double High) Base(double width) => (Max / (1 + width), Min / (1 - width));
    }

    static Sample? Measure(IEnumerable<(Use U, Hit H)> hits)
    {
        var values = hits.Where(x => !x.H.Aggregated && Potency(x.U) is not null).Select(x => x.H.Amount / Potency(x.U)!.Value).ToList();
        return values.Count == 0 ? null : new(values.Average(), values.Count, values.Min(), values.Max());
    }

    /// <summary>同じ条件の値の開きが、乱数の幅の仮定で説明できるかを示す。</summary>
    static void AppendSpreads(StringBuilder b, LogData data)
    {
        b.AppendLine().AppendLine("## 値の開きと乱数の幅の仮定").AppendLine();
        b.AppendLine("同じ技・能力値・補正の値の、最大と最小の比。乱数以外の条件が同じなら、比は仮定した幅の上限を超えない。超えたら、乱数の幅、条件が同じという前提、ログの解釈のどれかが違う。**上限以内でも、その幅が正しいとは言えない**(回数が少ないほど、開きは小さく出る)。").AppendLine();
        b.AppendLine($"| 技 | 補正 | 値の範囲 | 数 | 最小 | 最大 | 比 | {string.Join(" | ", AssumedWidths.Select(w => $"仮定 ±{w * 100:0}%(上限 {F((1 + w) / (1 - w), "0.0000")})"))} |");
        b.AppendLine($"|---|---|---|---|---|---|---|{string.Concat(AssumedWidths.Select(_ => "---|"))}");
        foreach (var g in data.Uses.Where(u => u.Technique.Kind != TechniqueKind.Damage).SelectMany(u => u.Hits.Select(h => (U: u, H: h))).Where(x => !x.H.Aggregated)
            .GroupBy(x => (x.U.Technique.Name, Conditions: Fingerprint(x.U.Situation), Modifiers: string.Join("、", x.H.Modifiers.Select(StatusName)))))
        {
            var marked = g.Any(x => x.H.Crit is not null);
            void Row(string name, List<long> v, bool judge)
            {
                if (v.Count < 2) return;
                var ratio = (double)v.Max() / v.Min();
                // 値は整数に丸められているので、その分だけ緩める。
                var verdicts = AssumedWidths.Select(w => !judge ? "判定しない" : (v.Max() - 1) / (1 + w) > (v.Min() + 1) / (1 - w) ? "**超える**" : "以内");
                b.AppendLine($"| {g.Key.Name} | {g.Key.Modifiers} | {name} | {v.Count} | {v.Min()} | {v.Max()} | {F(ratio, "0.0000")} | {string.Join(" | ", verdicts)} |");
            }

            var upper = g.Where(x => IsUpper(x.H)).Select(x => x.H.Amount).ToList();
            var lower = g.Where(x => !IsUpper(x.H)).Select(x => x.H.Amount).ToList();
            Row("全部", [.. lower, .. upper], upper.Count == 0);
            if (upper.Count > 0)
            {
                Row(marked ? "クリティカルなし" : "下側(推定)", lower, true);
                Row(marked ? "クリティカル" : "上側(推定)", upper, true);
            }
        }
    }

    static void AppendComparisons(StringBuilder b, LogData data)
    {
        b.AppendLine().AppendLine("## 1威力あたりの比").AppendLine();
        b.AppendLine("同じ能力値・レベル・ロールボーナス・食事の記録だけを比べる。比は、対象と基準の1威力あたりの回復量の比で、補正がなければ1.00。");
        b.AppendLine();
        b.AppendLine("- 判定は**乱数の幅の仮定**ごとに出す。範囲は、すべての値がその幅に収まるような比の範囲で、仮説が範囲に入れば「矛盾しない」とする。");
        b.AppendLine("- 「全部」の行はクリティカルと推定した値も含む比で、判定には使わない。「下側」の行は推定で分けた下側だけの比で、**推定が違えば判定も変わる**。使わなかった数を併記する。");
        b.AppendLine("- 表から外すのは、合算された行、他の補正がある行、上昇の付与・消失の直前直後の行、威力が分からない行だけ。値の大きさを理由には外さない。");
        double[] boost = [1.00, 1.10], pet = [1.00, 0.96, 0.93, 0.89], same = [1.00];
        foreach (var group in data.Uses.GroupBy(u => Fingerprint(u.Situation)))
        {
            var rows = new List<string>();
            // 既定では、その技自身が付けたもの以外の補正がある記録を除く。
            List<(Use U, Hit H)> Of(string key) => group.Where(u => u.Technique.Key == key).SelectMany(u => u.Hits.Select(h => (U: u, H: h))).Where(x => !Foreign(x.U, x.H)).ToList();
            void Row(string name, IEnumerable<(Use, Hit)> target, string baseName, IEnumerable<(Use, Hit)> baseline, double[] hypotheses)
            {
                var (ts, rs) = (target.ToList(), baseline.ToList());
                if (Measure(ts) is not { } allT || Measure(rs) is not { } allR) return;
                if (Measure(ts.Where(x => !IsUpper(x.Item2))) is { } t && Measure(rs.Where(x => !IsUpper(x.Item2))) is { } r)
                {
                    string Count(Sample part, Sample all) => part.Count == all.Count ? $"{part.Count}" : $"{part.Count}(ほか上側 {all.Count - part.Count})";
                    var verdicts = AssumedWidths.Select(w =>
                    {
                        var (bt, br) = (t.Base(w), r.Base(w));
                        if (bt.Low > bt.High || br.Low > br.High) return "**この幅では説明できない**(値の開きが上限を超える)";
                        var (low, high) = (bt.Low / br.High, bt.High / br.Low);
                        var fit = hypotheses.Where(x => x >= low && x <= high).Select(x => F(x, "0.00")).ToList();
                        return $"{F(low)}〜{F(high)}: {(fit.Count == 0 ? "どの仮説とも合わない" : string.Join("・", fit) + " と矛盾しない")}";
                    });
                    rows.Add($"| {name} | {Count(t, allT)} | {baseName} | {Count(r, allR)} | 下側 | {F(t.Mean / r.Mean)} | {string.Join(" | ", verdicts)} |");
                    if (t.Count == allT.Count && r.Count == allR.Count) return;
                }

                rows.Add($"| {name} | {allT.Count} | {baseName} | {allR.Count} | 全部 | {F(allT.Mean / allR.Mean)} | {string.Join(" | ", AssumedWidths.Select(_ => "判定しない"))} |");
            }

            var asylum = Of("asylum");
            var first = asylum.Where(x => x.U.Hits[0] == x.H).ToList();
            var later = asylum.Where(x => x.U.Hits[0] != x.H).ToList();
            Row("アサイラム 1回目", first, "リジェネ", Of("regen"), boost);
            Row("アサイラム 2回目以降", later, "リジェネ", Of("regen"), boost);
            Row("アサイラム 2回目以降", later, "アサイラム 1回目", first, boost);

            var physis = Of("physis2").Where(x => !NearChange(data, x.U, x.H)).ToList();
            Row("ピュシスII 上昇中", physis.Where(x => Boosted(x.U, x.H)), "ケーラコレ", Of("kerachole"), boost);
            Row("ピュシスII 上昇の消失後", physis.Where(x => !Boosted(x.U, x.H)), "ケーラコレ", Of("kerachole"), boost);
            Row("ピュシスII 上昇中", physis.Where(x => Boosted(x.U, x.H)), "ピュシスII 消失後", physis.Where(x => !Boosted(x.U, x.H)), boost);

            // 陽性対照。ピュシスIIの上昇だけが付いた直接回復を、対象側で使う。
            var druochole = group.Where(u => u.Technique.Key == "druochole").SelectMany(u => u.Hits.Select(h => (U: u, H: h))).ToList();
            Row("ドルオコレ ピュシスIIの上昇中", druochole.Where(x => x.H.Modifiers is [Definitions.PhysisBoost]), "ドルオコレ 無補正", Of("druochole"), boost);

            Row("光の囁き", Of("whisper"), "野戦治療の陣", Of("soil"), pet);
            Row("フェイブレッシング", Of("blessing"), "不撓不屈の策", Of("indom"), pet);
            Row("セラフィズム", Of("seraphism"), "野戦治療の陣", Of("soil"), pet);
            foreach (var direct in Definitions.Techniques.Where(t => t.Kind == TechniqueKind.DirectHeal))
            {
                var hits = Of(direct.Key);
                Row($"{direct.Name} HP満タン", hits.Where(x => x.H.Hp >= x.H.MaxHp), $"{direct.Name} HP減少", hits.Where(x => x.H.Hp < x.H.MaxHp), same);
            }

            b.AppendLine().AppendLine($"### {group.Key}").AppendLine();
            if (rows.Count == 0) { b.AppendLine("比べられる組がない(基準の技がない、または条件が違う)。"); continue; }
            b.AppendLine($"| 対象 | 数 | 基準 | 数 | 使った値 | 平均の比 | {string.Join(" | ", AssumedWidths.Select(w => $"仮定 ±{w * 100:0}%"))} |").AppendLine($"|---|---|---|---|---|---|{string.Concat(AssumedWidths.Select(_ => "---|"))}");
            rows.ForEach(r => b.AppendLine(r));
        }
    }

    /// <summary>1行が1回の回復・ダメージ。回復量の計算式の検証にも使えるよう、条件をすべて同じ行に持つ。</summary>
    public static string Csv(LogData data, List<Condition> conditions)
    {
        var b = new StringBuilder();
        b.AppendLine("game_version,use_no,use_time,action_id,action_name,kind,executor,potency,hit_no,seconds_from_use,amount,amount_raw_hex,is_crit_in_log,upper_group_guess,aggregated,attribution,heal_modifier_status_ids,all_status_ids,hp_in_log,max_hp_in_log,target,"
            + "job,level,max_level,str,dex,vit,int,mnd,piety,attack_power,attack_magic,heal_magic,determination,crit,direct_hit,skill_speed,spell_speed,tenacity,party_count,role_bonus_percent_estimated,party_note,food_or_medicine,"
            + "tribe,weapon_name,weapon_magic_damage,weapon_physical_damage,weapon_delay,weapon_item_level,role_bonus_percent_observed,food_name,notes");
        var n = 0;
        foreach (var u in data.Uses.OrderBy(u => u.Time))
        {
            n++;
            var (s, x) = (u.Situation, u.Situation.Stats);
            var c = conditions.FirstOrDefault(v => v.Matches(s));
            for (var i = 0; i < u.Hits.Count; i++)
            {
                var h = u.Hits[i];
                object?[] cells =
                [
                    data.GameVersion, n, u.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture), u.Technique.ActionIds[0], u.Technique.Name, u.Technique.Kind, u.ByPet ? "pet" : "self", Potency(u),
                    i + 1, F(At(u, h.Time)), h.Amount, h.Raw, h.Crit, h.UpperGroup, h.Aggregated, h.Attribution, string.Join(" ", h.Modifiers), string.Join(" ", h.Statuses), h.Hp, h.MaxHp, h.Target,
                    x is null ? null : Definitions.JobName(x.Job), s.Level, s.MaxLevel, x?.Str, x?.Dex, x?.Vit, x?.Int, x?.Mnd, x?.Piety, x?.AttackPower, x?.AttackMagic, x?.HealMagic, x?.Determination, x?.Crit, x?.DirectHit, x?.SkillSpeed, x?.SpellSpeed, x?.Tenacity,
                    s.PartyCount, s.RoleBonusPercent, s.PartyNote, s.Food,
                    c?.Tribe, c?.WeaponName, c?.WeaponMagicDamage, c?.WeaponPhysicalDamage, c?.WeaponDelay, c?.WeaponItemLevel, c?.RoleBonusPercent, c?.Food, c?.Notes,
                ];
                b.AppendLine(string.Join(",", cells.Select(Cell)));
            }
        }

        return b.ToString();
    }

    static string Cell(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return text.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }
}
