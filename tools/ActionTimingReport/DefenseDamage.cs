using System.Text;

namespace ActionTimingReport;

/// <param name="Phase">軽減が付く前(beforeApplied)か後(afterApplied)か。</param>
/// <param name="Ratio">軽減がないと予想したダメージに対する比。</param>
/// <param name="ReducedRatio">その軽減が効いた場合の比(ログ全体から求めた値)。</param>
/// <param name="Spread">同じ攻撃のばらつき(対数)。</param>
/// <param name="AppliedBeforeLanding">攻撃の ActionEffect の後、着弾より前に軽減が付いたか。</param>
/// <param name="AppliedAfterCastEndMs">敵の詠唱の完了より後に軽減が付いた場合の、その差。</param>
sealed record DamageObservation(
    uint Action, string Phase, double FromUseMs, double FromAppliedMs, double Ratio, double ReducedRatio, double Spread, int Samples, bool AppliedBeforeLanding,
    double? AppliedAfterCastEndMs);

/// <summary>敵の攻撃のダメージから、軽減が効き始める時点を調べる。</summary>
sealed class DefenseDamage
{
    private const double Ridge = 0.7, MaximumSpread = 0.09;
    private const int MinimumGroup = 4, MinimumStatus = 6, MinimumCompared = 5;

    /// <summary>被ダメージを割合で減らす状態と、敵に付くか。バリアと、ブロックなどの回避は含めない。</summary>
    private static readonly Dictionary<uint, (uint[] Statuses, bool OnEnemy)> Reductions = new()
    {
        [7531] = ([0x4A7], false), [7535] = ([0x4A9], true), [7549] = ([0x4AB], true), [7560] = ([0x4B3], true),
        [25751] = ([0xA76, 0xA77], false), [25758] = ([0xA7B, 0xA7C], false), [25746] = ([0xA72, 0xA73], false),
        [36923] = ([0xEF8], false), [36920] = ([0xEF5], false), [36935] = ([0xEFE], false), [25861] = ([0xA94], false),
        [36962] = ([0xF0D], false), [24298] = ([0xA3A], false), [16889] = ([0x79F], false), [16160] = ([0x72F], false),
        [16012] = ([0x722], false), [16471] = ([0x766], false), [25857] = ([0xA93], false), [25868] = ([0xA97], false),
    };

    private sealed record Hit(
        (int Log, int Zone, string Source, uint Action, string Target, int MaxHp) Group, IReadOnlyList<(bool OnEnemy, uint Status)> Active, double Log, double T,
        IReadOnlyList<(uint Action, bool OnEnemy, double Used, double Added)> Windows, double? CastEnd, double? Landed);

    private readonly List<Hit> hits = [];
    private readonly List<double> castToEffect = [];
    private readonly List<(uint Action, double Seconds, double Ms)> castByAction = [];
    private readonly List<double> effectToLanding = [];
    private readonly List<(uint Action, double Ms, long Damage)> immune = [];
    private int sameAmount, otherAmount, sameDuring, otherDuring;
    private Model? model;

    /// <summary>1つのログの、敵の攻撃を集める。シールドの残る対象は、吸収された分だけダメージが減るので比べない。</summary>
    public void Add(List<LogEvent> events, int log)
    {
        var active = new Dictionary<string, HashSet<(uint Status, string By)>>();
        var names = new Dictionary<string, string>();
        var shield = new Dictionary<string, int>();
        var hp = new Dictionary<string, int>();
        var casts = new Dictionary<(string, uint), LogEvent>();
        var pending = new Dictionary<(string, string), (double T, long Damage)>();
        var invulnerable = new Dictionary<string, (uint Action, double T)>();
        var adds = events.Where(e => e.Kind == LogKind.Add).ToLookup(e => (Target: e.B, e.Id, Source: e.A), e => e.T);
        var onTarget = Reductions.Values.Where(r => !r.OnEnemy).SelectMany(r => r.Statuses).ToHashSet();
        var reductionAdds = events.Where(e => e.Kind == LogKind.Add && onTarget.Contains(e.Id)).ToLookup(e => e.B, e => e.T);
        var results = events.Where(e => e.Kind == LogKind.Result).ToLookup(e => (e.Sequence, e.A), e => e.T);
        var windows = events.Where(e => e.Kind == LogKind.Action && Reductions.ContainsKey(e.Id))
            .SelectMany(e => new[] { e.B, e.A }.Distinct().Select(holder => (e.Id, Holder: holder, Used: e.T,
                Added: adds[(holder, Reductions[e.Id].Statuses[0], e.A)].Where(t => t > e.T - 0.05 && t < e.T + 2.5).Select(t => (double?)t).FirstOrDefault())))
            .Where(w => w.Added != null).ToLookup(w => w.Holder);
        var zone = 0;
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case LogKind.Zone: active.Clear(); shield.Clear(); hp.Clear(); zone++; break;
                case LogKind.Name: names[e.A] = e.Text; break;
                case LogKind.Cast: casts[(e.A, e.Id)] = e; break;
                case LogKind.Add: Active(e.B).Add((e.Id, e.A)); break;
                case LogKind.Remove: Active(e.B).Remove((e.Id, e.A)); break;
                case LogKind.List: Update(e); break;
                case LogKind.Result: Land(e); Update(e); break;
                case LogKind.Action when e.Id is 30 or 16152: invulnerable[e.B] = (e.Id, e.T); break;
                case LogKind.Action when e.Id == 43: invulnerable[e.A] = (e.Id, e.T); break;
                case LogKind.Action when e.A.StartsWith('4') && e.B.StartsWith("10", StringComparison.Ordinal): Attack(e); break;
            }
        }

        HashSet<(uint Status, string By)> Active(string id) => active.TryGetValue(id, out var set) ? set : active[id] = [];

        void Update(LogEvent e)
        {
            if (e.Shield >= 0)
            {
                shield[e.A] = e.Shield;
            }

            if (e.Hp >= 0)
            {
                hp[e.A] = e.Hp;
            }
        }

        void Land(LogEvent e)
        {
            if (!pending.Remove((e.Sequence, e.A), out var hit) || e.T - hit.T >= DefenseReport.ResultTimeoutSeconds || hp.GetValueOrDefault(e.A) <= 0 || e.Hp <= 0)
            {
                return;
            }

            var same = hp[e.A] - e.Hp == hit.Damage;
            var during = reductionAdds[e.A].Any(t => t > hit.T + 0.0005 && t < e.T - 0.0005);
            sameAmount += same ? 1 : 0;
            otherAmount += same ? 0 : 1;
            sameDuring += same && during ? 1 : 0;
            otherDuring += !same && during ? 1 : 0;
        }

        void Attack(LogEvent e)
        {
            var effect = e.Effects!.FirstOrDefault(x => (x.Flags & 0xFF) is 1 or 3 or 5 or 6);
            if (effect.Flags == 0)
            {
                return;
            }

            // 0x4000 の印があれば、下位の1バイトが上の桁になる。
            var damage = (long)((effect.Value & 0x4000) != 0 ? ((effect.Value & 0xFF) << 16) | (effect.Value >> 16) : effect.Value >> 16);
            if (invulnerable.TryGetValue(e.B, out var u) && e.T - u.T < 0.6)
            {
                immune.Add((u.Action, (e.T - u.T) * 1000, damage));
            }

            double? castEnd = casts.TryGetValue((e.A, e.Id), out var cast) && cast.Seconds > 0 && e.T - cast.T < cast.Seconds + 3 ? cast.T + cast.Seconds : null;
            double? landed = results[(e.Sequence, e.B)].Where(t => t >= e.T && t < e.T + DefenseReport.ResultTimeoutSeconds).Select(t => (double?)t).FirstOrDefault();
            if (e.Index == 0)
            {
                if (castEnd is { } end)
                {
                    castToEffect.Add((e.T - end) * 1000);
                    castByAction.Add((e.Id, cast!.Seconds, (e.T - end) * 1000));
                }

                if (landed is { } l)
                {
                    effectToLanding.Add((l - e.T) * 1000);
                }
            }

            if ((effect.Flags & 0xFF) != 1)
            {
                pending[(e.Sequence, e.B)] = (e.T, damage);
            }

            // ブロックと受け流しは、減る割合が違うので比べない。
            if ((effect.Flags & 0xFF) != 3 || damage <= 0 || shield.GetValueOrDefault(e.B) > 0)
            {
                return;
            }

            var near = new[] { (Id: e.B, OnEnemy: false), (Id: e.A, OnEnemy: true) }
                .SelectMany(h => windows[h.Id].Where(w => Reductions[w.Id].OnEnemy == h.OnEnemy && e.T >= w.Used - 0.0005 && e.T < w.Used + 5)
                    .Select(w => (w.Id, h.OnEnemy, w.Used, w.Added!.Value))).Distinct().ToList();
            hits.Add(new(
                (log, zone, names.GetValueOrDefault(e.A, ""), e.Id, e.B, e.MaxHp),
                [.. Active(e.B).Select(s => (false, s.Status)).Distinct(), .. Active(e.A).Select(s => (true, s.Status)).Distinct()], Math.Log(damage), e.T, near, castEnd, landed));
        }
    }

    /// <summary>使用から5秒以内の攻撃を、その軽減がないときの予想と比べる。ばらつきの大きい攻撃と、倍率が求まらない軽減は除く。</summary>
    public List<DamageObservation> Compare()
    {
        model = new(hits);
        var result = new List<DamageObservation>();
        for (var i = 0; i < model.Hits.Count; i++)
        {
            var hit = model.Hits[i];
            var (spread, count) = model.GroupOf(i);
            if (count < MinimumCompared || spread > MaximumSpread)
            {
                continue;
            }

            foreach (var (action, onEnemy, used, added) in hit.Windows)
            {
                var on = Reductions[action].Statuses.Any(s => hit.Active.Contains((onEnemy, s)));
                var before = hit.T < added - 0.0005;
                if (model.Multiplier(action) is not { } multiplier || (before && on))
                {
                    continue;
                }

                // 効いているとして求めた残差に、倍率を戻すと、軽減がないときの予想との比になる。
                result.Add(new(
                    action, before ? "beforeApplied" : "afterApplied", Math.Round((hit.T - used) * 1000), Math.Round((hit.T - added) * 1000),
                    Math.Round(Math.Exp(model.Residual(i)) * (on ? multiplier : 1), 2), Math.Round(multiplier, 2), Math.Round(spread, 2), count,
                    before && hit.Landed > added, !before && hit.CastEnd is { } end && added > end ? Math.Round((added - end) * 1000) : null));
            }
        }

        return result.OrderByDescending(o => o.Phase, StringComparer.Ordinal).ThenBy(o => o.FromAppliedMs).ToList();
    }

    public string Markdown(List<DamageObservation> observed, IReadOnlyDictionary<uint, string> names)
    {
        var text = new StringBuilder();
        text.AppendLine().AppendLine("## 敵の攻撃のダメージに、軽減が反映されるか").AppendLine();
        text.AppendLine($"バリアのない人が受けた攻撃 {model!.Hits.Count}件から、「同じ敵の同じ攻撃を同じ人が受けた値」と、状態ごとの倍率を求めた。比は、その軽減がないと予想した値に対するもの。").AppendLine();
        text.AppendLine("方法の確認(データから求めた倍率): "
            + string.Join("、", Reductions.Keys.Where(a => model.Multiplier(a) != null).Select(a => $"{names[a]} {F(model.Multiplier(a)!.Value)}"))
            + "。件数の少ない技は、正しく求められていない。").AppendLine();
        text.AppendLine("### 使用した後、軽減が付く前の攻撃").AppendLine();
        text.AppendLine("| 軽減 | 使用から | 付くまで | 比 | 効いた場合の比 | ばらつき | 攻撃の着弾より前に付いたか |").AppendLine("|---|---:|---:|---:|---:|---:|---|");
        foreach (var o in observed.Where(o => o.Phase == "beforeApplied"))
        {
            text.AppendLine($"| {names[o.Action]} | {N(o.FromUseMs)} ms | あと {N(-o.FromAppliedMs)} ms | {F(o.Ratio)} | {F(o.ReducedRatio)} | {F(o.Spread)} | {(o.AppliedBeforeLanding ? "はい" : "いいえ")} |");
        }

        text.AppendLine().AppendLine("### 軽減が付いてから1秒以内の攻撃").AppendLine();
        text.AppendLine("「詠唱の完了」は、敵の詠唱の行に詠唱時間を足した時刻。それより後に付いた場合だけ示す。").AppendLine();
        text.AppendLine("| 軽減 | 使用から | 付いてから | 比 | 効いた場合の比 | ばらつき | 詠唱の完了より後に付いたか |").AppendLine("|---|---:|---:|---:|---:|---:|---|");
        foreach (var o in observed.Where(o => o.Phase == "afterApplied" && o.FromAppliedMs < 1000 && o.ReducedRatio < 0.95))
        {
            text.AppendLine($"| {names[o.Action]} | {N(o.FromUseMs)} ms | {N(o.FromAppliedMs)} ms | {F(o.Ratio)} | {F(o.ReducedRatio)} | {F(o.Spread)} | {(o.AppliedAfterCastEndMs is { } ms ? $"{N(ms)} ms 後" : "—")} |");
        }

        text.AppendLine().AppendLine("### ダメージの量が決まる時点").AppendLine();
        text.AppendLine($"- 着弾での HP の減りが、ActionEffect の値と同じ: {sameAmount}件 / {sameAmount + otherAmount}件。違うものは、間の回復や別のダメージを含む。");
        text.AppendLine($"- このうち、ActionEffect と着弾の間に軽減が付いたもの: 同じ {sameDuring}件 / {sameDuring + otherDuring}件。");
        text.AppendLine($"- 敵の詠唱の完了から ActionEffect まで: {Spread(castToEffect)}。");
        text.AppendLine($"- 敵の攻撃の ActionEffect から着弾まで(先頭の対象): {Spread(effectToLanding)}。");
        text.AppendLine().AppendLine("### 敵の技ごとの、詠唱の完了から ActionEffect まで").AppendLine();
        text.AppendLine("5回以上ある技。ID は敵のアクションの ID。詠唱の完了は、詠唱の行の時刻に詠唱時間を足した値で、サーバーの周期(約44ms)の分だけずれうる。").AppendLine();
        text.AppendLine("| 敵のアクション | 詠唱時間 | 回数 | 中央値 ms | 最小〜最大 ms |").AppendLine("|---:|---:|---:|---:|---:|");
        foreach (var g in castByAction.GroupBy(c => c.Action).Where(g => g.Count() >= 5).OrderBy(g => g.Key))
        {
            var v = g.Select(c => c.Ms).Order().ToList();
            text.AppendLine($"| {g.Key} | {string.Join("・", g.Select(c => c.Seconds.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)).Distinct())}秒 | {v.Count} | {N(DefenseReport.Median(v))} | {N(v[0])}〜{N(v[^1])} |");
        }

        var widths = castByAction.GroupBy(c => c.Action).Where(g => g.Count() >= 5).Select(g => g.Max(c => c.Ms) - g.Min(c => c.Ms)).Order().ToList();
        text.AppendLine().AppendLine($"技ごとの幅(最大−最小): 中央値 {N(DefenseReport.Median(widths))} ms、最大 {N(widths[^1])} ms({widths.Count}種類)。");
        text.AppendLine().AppendLine("### 無敵技を使ってから0.6秒以内に受けた攻撃").AppendLine();
        text.AppendLine("| 技 | 使用から | ダメージ |").AppendLine("|---|---:|---:|");
        foreach (var (action, ms, damage) in immune.OrderBy(i => i.Action).ThenBy(i => i.Ms))
        {
            text.AppendLine($"| {names[action]} | {N(ms)} ms | {damage} |");
        }

        return text.ToString();

        static string N(double v) => DefenseReport.N(v);
        static string F(double v) => DefenseReport.N(v, "0.00");
        static string Spread(List<double> values)
        {
            var v = values.Order().ToList();
            return $"中央値 {N(DefenseReport.Median(v))} ms、5〜95% {N(v[v.Count / 20])}〜{N(v[v.Count * 19 / 20])} ms({v.Count}件)";
        }
    }

    /// <summary>
    /// 攻撃のダメージの対数を、「同じ敵の同じ攻撃を同じ人が受けた平均」と「付いている状態ごとの倍率」の和で表す。
    /// 外れた値の重みを下げながら、交互に平均を取って求める。軽減ごとの倍率は与えず、データから求める。
    /// </summary>
    private sealed class Model
    {
        private readonly int[] groups;
        private readonly List<List<int>> byGroup;
        private readonly double[] residual;
        private readonly Dictionary<(bool, uint), double> coefficients;

        public Model(List<Hit> all)
        {
            var kept = all.GroupBy(h => h.Group).Where(g => g.Count() >= MinimumGroup).Select(g => g.ToList()).ToList();
            Hits = kept.SelectMany(g => g).ToList();
            groups = kept.SelectMany((g, i) => Enumerable.Repeat(i, g.Count)).ToArray();
            byGroup = kept.Select(_ => new List<int>()).ToList();
            for (var i = 0; i < Hits.Count; i++)
            {
                byGroup[groups[i]].Add(i);
            }

            var counts = all.SelectMany(h => h.Active).CountBy(s => s).ToDictionary();
            var byStatus = Hits.SelectMany((h, i) => h.Active.Select(s => (s, i))).GroupBy(x => x.s, x => x.i)
                .Where(g => counts[g.Key] >= MinimumStatus).ToDictionary(g => g.Key, g => g.ToList());
            coefficients = byStatus.Keys.ToDictionary(k => k, _ => 0.0);
            residual = Hits.Select(h => h.Log).ToArray();
            var weight = Enumerable.Repeat(1.0, Hits.Count).ToArray();
            for (var round = 0; round < 14; round++)
            {
                for (var step = 0; step < 12; step++)
                {
                    foreach (var group in byGroup)
                    {
                        Shift(group, group.Sum(i => weight[i] * residual[i]) / group.Sum(i => weight[i]));
                    }

                    foreach (var (key, items) in byStatus)
                    {
                        var by = (items.Sum(i => weight[i] * residual[i]) - (Ridge * coefficients[key])) / (items.Sum(i => weight[i]) + Ridge);
                        coefficients[key] += by;
                        Shift(items, by);
                    }
                }

                var spread = Math.Max(Spread(Enumerable.Range(0, Hits.Count)), 0.02);
                for (var i = 0; i < weight.Length; i++)
                {
                    weight[i] = 1 / (1 + Math.Pow(residual[i] / (2 * spread), 2));
                }
            }

            void Shift(List<int> items, double by)
            {
                foreach (var i in items)
                {
                    residual[i] -= by;
                }
            }
        }

        public List<Hit> Hits { get; }

        public double Residual(int i) => residual[i];

        public (double Spread, int Count) GroupOf(int i) => (Spread(byGroup[groups[i]]), byGroup[groups[i]].Count);

        /// <summary>データから求めた、軽減の倍率。既知の値と比べて、方法を確かめる。</summary>
        public double? Multiplier(uint action)
        {
            var (statuses, onEnemy) = Reductions[action];
            return statuses.All(s => coefficients.ContainsKey((onEnemy, s))) ? Math.Exp(statuses.Sum(s => coefficients[(onEnemy, s)])) : null;
        }

        private double Spread(IEnumerable<int> items) => DefenseReport.Median(items.Select(i => Math.Abs(residual[i])).Order().ToList()) * 1.4826;
    }
}
