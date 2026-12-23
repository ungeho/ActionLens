// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;

/// <summary>消費の列。種類の意味は公開されていないので、値が同じかどうかだけを見る。</summary>
internal sealed record ActionCost(int PrimaryType, int PrimaryValue, int SecondaryType, int SecondaryValue)
{
    /// <summary>これ以上の値は、ゲージの量ではなく状態の ID とみなす。</summary>
    private const int MinimumStatusId = 100;

    /// <summary>一緒に消費するとみなせる、共通の列。なければ null。</summary>
    public string? SharedWith(ActionCost other) =>
        PrimaryType != 0 && (PrimaryType, PrimaryValue) == (other.PrimaryType, other.PrimaryValue) ? $"消費の列が同じ({PrimaryType}:{PrimaryValue})"
        : Statuses.Intersect(other.Statuses).Any() ? $"必要な状態が同じ(ID {Statuses.Intersect(other.Statuses).First()})"
        : null;

    private IEnumerable<int> Statuses => new[] { PrimaryValue, SecondaryValue }.Where(v => v >= MinimumStatusId);
}

/// <summary>リキャストを決まった秒数に変える特性。</summary>
internal sealed record RecastTrait(uint Id, string Name, int Level, IReadOnlyList<string> ActionNames, int Seconds);

/// <summary>比較の対象にしなかった組と、その理由。</summary>
internal sealed record HeldPair(int Job, IReadOnlyList<uint> Actions, string Reason);

/// <summary>全ジョブの単体・範囲の比較を計算し、根拠をゲームデータと照合する。</summary>
internal sealed class ComparisonReport(
    ComparisonRuleSet rules, ComparisonEngine engine, PotencyRepository potencies, AreaResolver areas, Func<uint, string> name,
    Func<uint, ActionCost> cost, IReadOnlyDictionary<int, string> jobNames, string version,
    HitTotalSet hitTotals, IReadOnlyList<RecastTrait> recastTraits)
{
    private const int Level = 100;
    private const string SharesRecast = "Shares a recast timer with";

    private const string ComboReason = "基本コンボ、または続けて使う一連の技。1手だけでは比べられないので、コンボの比較(combo_summary)で扱う";

    /// <summary>MP(種類 3 と 4)は多くの技が消費するので、列が同じでも競合する証拠にしない。</summary>
    private static readonly int[] CommonCosts = [0, 3, 4];

    private static readonly HeldPair[] Held =
    [
        new(19, [29, 25747], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(19, [7383, 36921], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(21, [7386, 7387], "リキャスト時間が同じだけで、共有していない"),
        new(25, [144, 153, 36986, 7447, 7420, 36987], "威力の大半が継続ダメージ。発生回数の仮定と、対象ごとの付与状況で結果が変わる"),
        new(25, [3576, 159], "同じ場面で使うが、アンブラルハート以外の手順への影響が違い、1対1と言えない"),
        new(25, [16505, 162], "どちらも残りのMPを使うが、アンブラルハートの有無で消費が変わり、1対1と言えない"),
        new(27, [25802, 25805, 25838], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(27, [25803, 25806, 25839], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(27, [25804, 25807, 25840], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(30, [2248, 36957], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(30, [2258, 36958], "単体技が、特性で範囲技に変わる。同時には使えない"),
        new(30, [2265, 2268, 2266, 2269, 16491], "印の数か追加効果が違う。範囲の忍術の相手は、印の数と追加効果がそろうものにした"),
        new(30, [18873, 18874, 18875, 18876, 18877, 18878, 18879, 18881], "天地人の3手は順番で変わり、1手だけでは比べられない"),
        new(30, [16493, 7401, 36959], "分身の術は、直接攻撃する技ではない"),
        new(31, [2874, 36979, 2890, 36980], "リキャスト時間が同じだけで、共有していない"),
        new(32, [36929, 36930, 36931], ComboReason),
        new(34, [7487, 7488, 16486, 16485, 36966, 36965, 36968, 36967], "消費する閃の数が違う(2つと3つ)"),
        new(35, [7505, 7507, 25855, 25856, 16524, 16525, 16526, 7524, 37004], "名称の対応(ヴァルサンダーとヴァルサンダラ)と、詠唱時間の対応(ヴァルサンダガとインパクト)が食い違い、1対1と言えない"),
        new(35, [7527, 7528, 7529, 45960, 45961, 45962, 7530, 37002, 37003], ComboReason),
        new(37, [16146, 16163], "ビートファングは同じソイルを使うが、別のリキャストを持ち、後に2手続く"),
        new(37, [16156, 16157, 16158, 25759, 36936], "直前に使った技で決まり、単体と範囲を選べない"),
        new(39, [24389, 24390, 24391, 24393], "グラトニーは同じゲージを使うが、別の60秒のリキャストを持つ"),
        new(40, [24293, 24308, 24314, 37032], "威力がすべて継続ダメージ"),
        new(41, [34621, 34622, 34624, 34625], "直前に使った技で決まり、単体と範囲を選べない"),
        new(41, [34634, 34635, 34636, 34637, 34638, 34639, 34640, 34641, 34642, 34643, 34644, 34645], "直前に使った技で決まり、単体と範囲を選べない"),
    ];

    private const string ComboOrGauge = "そのジョブの均一威力の範囲GCDが、範囲コンボの一段か、ゲージを使う技。1回を代わりに使う関係ではない。コンボの比較は基本コンボの威力比較で扱う";

    private const string LaterFound = "選定の調査(プレイヤーのアクションだけを見た)の後に、この集計で見つかった候補。今回の組に含めず、比べるかは今後検討する";

    /// <summary>威力減衰のある GCD のうち、均一威力の範囲 GCD と比べないものと、その理由。</summary>
    private static readonly HeldPair[] HeldFalloff =
    [
        new(19, [16459, 25748, 25749, 25750], ComboOrGauge),
        new(20, [36949, 36950, 3543, 3545, 25768, 25769, 25882, 36948], ComboOrGauge),
        new(21, [25753, 36925], ComboOrGauge),
        new(23, [25784], LaterFound + "(「ブラストアロー実行可」の効果中に使う)"),
        new(27, [25835, 25837, 25885], LaterFound + "(召喚の状態の間だけ使う。その間の範囲GCDとの関係を確かめていない)"),
        new(31, [36981], LaterFound + "(「エクスカベーター実行可」の効果中に使う)"),
        new(34, [25782], ComboOrGauge),
        new(35, [7525, 7526, 16530, 25858], "マナを使う連続した手順の一段で、1回を代わりに使う関係ではない"),
        new(35, [37006], LaterFound + "(「グランドインパクト実行可」の効果中に使う。範囲GCDの使い方が連続魔の状態で変わる)"),
        new(37, [36938, 36939], ComboOrGauge),
        new(38, [16003, 16004, 16191, 16192, 16193, 16194, 16195, 16196, 25790, 36984, 36985], ComboOrGauge),
        new(39, [24388, 36973], ComboOrGauge),
        new(41, [34627, 34628, 34629, 34630, 34631], ComboOrGauge),
        new(25, [162, 7422, 36989], "基本の範囲GCD(ハイファイラ、ハイブリザラ)が属性とMPの状態に依存し、同じ枠の代わりと言えない。ファウルとゼノグロシーの比較は単体と範囲の比較で扱う"),
        new(27, [25805, 25806, 25807, 25838, 25839, 25840], "範囲の形が単体と判定され、効果は召喚の状態による"),
        new(32, [36932], ComboOrGauge),
        new(33, [25874], "説明文の解析が一部だけ(回復の行)。解析を直すまで比較に加えない"),
        new(34, [25781], ComboOrGauge),
        new(37, [36937], ComboOrGauge),
        new(37, [25760], "カートリッジの消費量が、均一威力の範囲GCD(フェイテッドサークル)と違う(2と1)"),
        new(38, [16005, 25792, 36983], ComboOrGauge),
        new(39, [24385, 24398], ComboOrGauge),
        new(41, [34626, 34633], ComboOrGauge),
        new(42, [34662, 34663, 34678, 34679, 34680, 34681, 34688], "基本の範囲GCD(レッドファイラ系)が色を進める連続した手順の一段で、代わりに使うと手順が変わる。ほかは専用の状態の連続技"),
        new(23, [36977], "威力が条件(スタック数)だけで決まる"),
    ];

    public List<string> Problems { get; } = [];

    public string Run(IReadOnlyList<Entry> entries)
    {
        var md = new StringBuilder();
        void Line(string s = "") => md.Append(s).Append('\n');
        var pairs = rules.Rules.Where(r => r.Basis != null && r.Pairing == ComparisonPairing.SingleVersusArea).ToList();
        var falloffPairs = rules.Rules.Where(r => r.Pairing == ComparisonPairing.FalloffVersusArea).ToList();
        var falloff = entries.Where(e => e.Profile.Components.Any(c => c is { Kind: PotencyKind.Damage, Falloff: not null })).ToList();

        Line($"# 単体・範囲の威力比較の集計({version})");
        Line();
        Line("`tools/ActionPotencyReport` が生成する。手で編集しない。");
        Line();
        Line("説明文の威力だけの理論値の比較。バフ、追加効果、リソースの獲得、クリティカルの確定などは含まず、最適な行動の判定ではない。ジョブクエスト等は、すべて達成済みとして計算した。");
        Line();
        Line($"比較する組は {pairs.Count} 組、{pairs.SelectMany(r => r.Jobs).Distinct().Count()} ジョブ。根拠の内訳: "
            + string.Join("、", Enum.GetValues<ComparisonBasis>().Select(b => $"{Label(b)} {pairs.Count(r => r.Basis == b)}")) + "。");
        Line();
        Line($"## 有効レベル{Level}の結果");
        Line();
        Line("「条件付き」は、状態や方向指定による威力を使った場合に、範囲が上回り始める対象数。");
        Line();
        Line("| ジョブ | 根拠 | 単体 | 範囲 | 2体 | 3体 | 同値 | 範囲が上回る | 条件付き |");
        Line("|---|---|---|---|---|---|---|---|---|");
        foreach (var rule in pairs.OrderBy(r => r.Jobs[0]))
        {
            var r = Evaluate(rule, Level);
            if (r is not { Status: ComparisonStatus.Comparable, Table: { } t })
            {
                Problems.Add($"{rule.Id}: Lv{Level} で比べられない({r.Status}: {string.Join("、", r.Reasons)})");
                continue;
            }

            var (b, c) = (r.Baseline[0], r.Candidate[0]);
            if (b.HitsMultipleTargets || !c.HitsMultipleTargets)
            {
                Problems.Add($"{rule.Id}: 単体と範囲の組ではない");
            }

            Line($"| {jobNames[rule.Jobs[0]]} | {Label(rule.Basis!.Value)} | {Step(b)} | {Step(c)} | {Row(t, 2)} | {Row(t, 3)} | {Targets(t)} | {Higher(t)} | "
                + $"{(r.Variants.Count == 0 ? "—" : string.Join("<br>", r.Variants.Select(v => $"{PotencyText.Of(v.Baseline)} 対 {PotencyText.Of(v.Candidate)}: {Higher(v.Table)}({v.Condition.Text})")))} |");
        }

        Line();
        Line("## 威力減衰のある技と均一威力の範囲GCDの比較");
        Line();
        Line("同じ数の敵 N 体に命中する場合の比較。合計は N の1次式 a + b×N になり、差の符号から、上回る・同じ・下回る対象数を探索の上限なしに決める。"
            + "複数 GCD の手順は1GCDあたりに換算した。「使用1回あたり」は固有のリキャストを持つ GCD の技で、継続的な DPS の比較ではない。");
        Line();
        Line("| ルール | 減衰のある技(手順) | 範囲GCD | 比べ方 | 条件 | 1GCDあたり(減衰の側) | 1GCDあたり(範囲GCD) | 差 D(N) | 逆転 | 同威力 |");
        Line("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var rule in falloffPairs)
        {
            var r = Evaluate(rule, Level);
            if (r is not { Status: ComparisonStatus.Comparable, Trend: { } trend })
            {
                Problems.Add($"{rule.Id}: Lv{Level} で比べられない({r.Status}: {string.Join("、", r.Reasons)})");
                continue;
            }

            if (!r.Baseline.Any(s => s.Component?.Falloff != null) || r.Candidate.Any(s => s.Component is not { Falloff: null } || !s.HitsMultipleTargets))
            {
                Problems.Add($"{rule.Id}: 威力減衰のある技と均一威力の範囲技の組ではない");
            }

            var (b, c) = (trend.Baseline.Divide(r.BaselineGcdCount), trend.Candidate.Divide(r.GcdCount));
            var d = b - c;
            var scope = rule.Scope == ComparisonScope.PerUse ? "使用1回あたり" : r.GcdCount > 1 ? $"{r.GcdCount}GCD換算" : "1回";
            Line($"| `{rule.Id}` | {Steps(r.Baseline)} | {Steps(r.Candidate)} | {scope} | {(rule.Conditions.Count == 0 ? "—" : string.Join("、", rule.Conditions))} | "
                + $"{Linear(b)} | {Linear(c)} | {Linear(d)} | {(trend.Reverses ? $"{trend.After!.From}体から" : "しない")} | {(trend.EqualAt is { } e ? $"{e}体" : "なし")} |");
        }

        var scanned = FindFalloff(entries);
        Line();
        Line($"威力減衰のある GCD(`CooldownGroup` か `AdditionalCooldownGroup` が 58。基本クラスとリミテッドジョブを除く)を自動で探すと、アップグレード前も含めて {scanned.Count} 件あった。比べるもの、比べないものの理由:");
        Line();
        Line("| ジョブ | アクション | 扱い |");
        Line("|---|---|---|");
        foreach (var (job, id) in scanned)
        {
            var rule = falloffPairs.FirstOrDefault(r => r.Jobs.Contains(job) && r.Baseline.Any(s => s.Series.Contains(id)));
            var held = HeldFalloff.FirstOrDefault(h => h.Job == job && h.Actions.Contains(id));
            if (rule == null && held == null)
            {
                Problems.Add($"威力減衰の比較の扱いが決まっていない: {jobNames[job]} {name(id)} ({id})");
            }

            Line($"| {jobNames[job]} | {name(id)} ({id}) | {(rule != null ? $"比較する(`{rule.Id}`)" : held != null ? $"比べない: {held.Reason}" : "未分類")} |");
        }

        WritePractical(Line);

        Line();
        Line("## 根拠");
        Line();
        Line("リキャスト時間が等しいことは、根拠にしていない。リキャストの共有は `CooldownGroup` が同じこと、リソースは消費の列か必要な状態が同じことを、系列のすべての組み合わせで確かめた。"
            + "GCD を消費するかは、`CooldownGroup` か `AdditionalCooldownGroup` が 58 であることで確かめた。");
        Line();
        Line("| ルール | 根拠 | データ |");
        Line("|---|---|---|");
        foreach (var rule in pairs.Concat(falloffPairs))
        {
            Line($"| `{rule.Id}` | {Label(rule.Basis!.Value)} | {Evidence(rule)} |");
        }

        Line();
        Line("## リキャストの基礎値と特性");
        Line();
        Line("上の表のリキャストの共有は、時間ではなくグループで確かめた。シートの `Recast100ms` は基礎値で、特性、スキルスピード、状態で変わる。比較する技のうち、特性で決まった秒数に変わるもの:");
        Line();
        Line("| ルール | アクション | 基礎値 | 特性 | レベル | 特性の後 |");
        Line("|---|---|---:|---|---:|---:|");
        foreach (var rule in rules.Rules)
        {
            foreach (var f in rule.Baseline.Concat(rule.Candidate).SelectMany(s => s.Series).Select(Facts))
            {
                foreach (var t in recastTraits.Where(t => t.ActionNames.Contains(f.EnglishName)))
                {
                    Line($"| `{rule.Id}` | {name(f.Id)} ({f.Id}) | {f.Recast100ms / 10m:0.##}秒 | {t.Name} ({t.Id}) | {t.Level} | {t.Seconds}秒 |");
                }
            }
        }

        Line();
        Line("## 合計の威力とみなした多段攻撃");
        Line();
        Line("説明文では1回分か合計か決まらないもののうち、根拠のある個別の例外だけ。ほかの多段攻撃には使わない。");
        Line();
        foreach (var h in hitTotals.Actions)
        {
            Line($"- {name(h.ActionId)} ({h.ActionId}): {h.Hits}回。{h.Evidence} 出典: {string.Join("、", h.Sources)}");
            var used = entries.Single(e => e.Id == h.ActionId);
            var first = Facts(h.ActionId).RequiredLevel;
            if (Enumerable.Range(first, Level - first + 1).Any(l => potencies.Get(h.ActionId, used.Jobs[^1], l)!.Components.All(c => c.HitsInTotal != h.Hits)))
            {
                Problems.Add($"{h.ActionId}: 説明文が変わり、多段攻撃の例外を使えないレベルがある");
            }
        }

        Line();
        Line("## レベルごとの変化");
        Line();
        Line("両方を習得した後で、アクションか威力が変わるレベルだけを載せる。");
        Line();
        Line("| ルール | 有効レベル | 単体(減衰の側) | 範囲 | 同値 | 範囲が上回る |");
        Line("|---|---|---|---|---|---|");
        foreach (var rule in pairs.Concat(falloffPairs))
        {
            string? last = null;
            var start = 0;
            for (var level = 1; level <= Level + 1; level++)
            {
                var text = level <= Level && Evaluate(rule, level) is { Table: { } t, Trend: { } trend } r
                    ? $"{Steps(r.Baseline)} | {Steps(r.Candidate)} | {Equal(trend)} | {Higher(trend)}" : null;
                if (text == last)
                {
                    continue;
                }

                if (last != null)
                {
                    Line($"| `{rule.Id}` | {start}〜{level - 1} | {last} |");
                }

                (last, start) = (text, level);
            }

            // 習得の前後以外で比べられないレベルがあれば、系列の抜けか、解析できない説明文がある。
            foreach (var level in Enumerable.Range(1, Level))
            {
                var r = Evaluate(rule, level);
                if (r.Status != ComparisonStatus.Comparable && r.Reasons.Any(x => x.Reason != ComparisonReason.NotLearnedAtLevel))
                {
                    Problems.Add($"{rule.Id}: Lv{level} で {r.Status}({string.Join("、", r.Reasons)})");
                    break;
                }
            }
        }

        Line();
        Line("## 比較しない組");
        Line();
        Line("| ジョブ | アクション | 理由 |");
        Line("|---|---|---|");
        foreach (var h in Held)
        {
            Line($"| {jobNames[h.Job]} | {string.Join("、", h.Actions.Select(a => $"{name(a)} ({a})").Distinct())} | {h.Reason} |");
        }

        var found = FindPairs(entries);
        Line();
        Line($"リキャストの共有(`CooldownGroup`)か、MP 以外の同じ消費を持つ単体と範囲の組み合わせを自動で探すと、アップグレード前も含めて {found.Count} 通りあった。比較の対象、上の表、それぞれに別の相手が決まっている組(使う条件の違う技どうしなど)のどれかに、すべて入っている。");
        foreach (var (job, single, area) in found.Where(f => !IsCovered(f.Job, f.Single, f.Area)))
        {
            Problems.Add($"比較の扱いが決まっていない: {jobNames[job]} {name(single)} ({single}) と {name(area)} ({area})");
        }

        Line();
        Line("## 威力減衰");
        Line();
        Line($"2体目以降の減衰を持つ攻撃は {falloff.Count} 件。有効レベル{Level}の値。複数の値を持つものは、条件ごとに分けた。");
        Line();
        Line("| ID | 名称 | 条件 | 主対象 | 2体目以降 | 残り | 2体の合計 | 3体の合計 |");
        Line("|---:|---|---|---:|---:|---:|---:|---:|");
        foreach (var e in falloff)
        {
            foreach (var c in e.Profile.Components.Where(c => c is { Kind: PotencyKind.Damage, Falloff: not null }))
            {
                Line($"| {e.Id} | {e.NameJa} | {c.Condition?.Text ?? "—"} | {PotencyCalculator.MainTarget(c):0.##} | {PotencyCalculator.AdditionalTarget(c):0.##} | "
                    + $"{c.Falloff!.RemainingRatio * 100:0.##}% | {PotencyCalculator.Total(c, 2, true):0.##} | {PotencyCalculator.Total(c, 3, true):0.##} |");
            }
        }

        return md.ToString();
    }

    /// <summary>実戦向けの比較(リキャスト短縮、継続ダメージ、効果中)。直接威力の結果は上の表のまま変えない。</summary>
    private void WritePractical(Action<string> line)
    {
        var practical = rules.Rules.Where(r => r.Practical != null).ToList();
        line(string.Empty);
        line("## 実戦向けの比較");
        line(string.Empty);
        line("直接威力の比較(上の表)に、ゲームデータから読める追加の威力を加えた比較。直接威力の結果は変えない。値はすべて、その有効レベルの説明文とシートから計算した。"
            + "リキャスト短縮は、短縮秒数 ÷ 短縮される技のリキャストを、増える使用回数とみなす(チャージのあふれ、戦闘の残り時間は考えない)。"
            + "継続ダメージの回数は、継続効果の計算(sustained_effects)の下限を使い、その根拠を併記する。"
            + "効果中の比較は、両側の説明文にある状態の威力(「Divine Might Potency: N」など)で比べる。状態はルールに書いた順(説明文で優先される順)。");
        foreach (var rule in practical)
        {
            var r = Evaluate(rule, Level);
            line(string.Empty);
            line($"### `{rule.Id}`({Steps(r.Baseline)} と {Steps(r.Candidate)}、有効レベル{Level})");
            line(string.Empty);
            if (r.Practical is not { Reasons.Count: 0 } p)
            {
                if (r.Practical is not { Failed: false })
                {
                    Problems.Add($"{rule.Id}: Lv{Level} で実戦向けの比較を計算できない({string.Join("、", r.Practical?.Reasons ?? [])})");
                }

                continue;
            }

            line("| 場合 | 単体の側 | 範囲の側 | 範囲が上回る | 同値 |");
            line("|---|---|---|---|---|");
            line($"| 直接威力(説明文の威力だけ) | {Linear(r.Trend!.Baseline)} | {Linear(r.Trend.Candidate)} | {Higher(r.Trend)} | {Equal(r.Trend)} |");
            foreach (var s in p.Scenarios)
            {
                line($"| {ScenarioLabel(s)} | {Linear(s.Trend.Baseline)} | {Linear(s.Trend.Candidate)} | {Higher(s.Trend)} | {Equal(s.Trend)} |");
            }

            if (p.Scenarios.Any(s => s.NearTieTargets != null))
            {
                line(string.Empty);
                line("- 僅差(差が大きいほうの2%以下。同値とは別で、優劣の判定は変えない): " + string.Join("、", p.Scenarios.Select(s =>
                    $"{ScenarioLabel(s)} {(s.NearTieTargets is { Count: > 0 } n ? string.Join("・", n) + "体" : "なし")}")));
            }

            if (p.Reduction is { } d)
            {
                line(string.Empty);
                line($"- 状態による単体ウェポンスキルの威力上昇: {(d.StateActionId is { } state ? $"{name(state)} の説明文で +{d.StateBonus}" : "なし")}。"
                    + $"説明文の威力({r.Baseline[0].Component!.Value})には含まれないので、ここで1回だけ加える(単体の側: {(d.BonusOnBaseline ? "加える" : "加えない")}、範囲の側: {(d.BonusOnCandidate ? "加える" : "加えない")})。");
                foreach (var a in d.Reduced)
                {
                    line($"- 短縮される技: {name(a.ActionId)} 威力 {a.Potency}{(a.RemainingRatio is { } ratio ? $"(2体目以降{ratio * 100:0}%)" : a.HitsMultipleTargets ? "(範囲)" : "(単体)")}、"
                        + $"リキャスト {a.Recast100ms / 10m:0.##}秒、1回あたり {a.ReductionSeconds}秒短縮 → 使用回数 +{a.UsesPerBaseline:0.####}回、1回の威力 {Linear(a.PerUse)}");
                }

                line("- 活用率ごとの、範囲が上回る対象数: " + string.Join("、", PracticalComparison.UtilizationSteps.Select(u => $"{u * 100:0}% {Higher(d.TrendAt(u))}")));
            }

            if (p.DamageOverTime is { } dot)
            {
                line(string.Empty);
                line($"- 継続ダメージ: 1回 {dot.PerTick}、回数 {TickText(dot.Ticks.Value)}(根拠: {dot.Ticks.Basis}、{dot.Ticks.Source})");
                line($"- 対象数ごとの必要回数: {Requirements(dot)}");
                line($"- 継続ダメージなしで上回る対象数: {(dot.DirectOnlyFrom is { } from ? $"{from}体以上" : "なし")}");
                if (dot.EstimatedTicks is { } e)
                {
                    line($"- 継続時間 {dot.DurationSeconds?.Value}秒 ÷ 間隔 {dot.IntervalSeconds?.Value:0.##}秒({dot.IntervalSeconds?.Basis})で見積もると {e}回(推定)。どちらの回数も実測ではないので、結論と必要回数の上限は少ないほうの {dot.GuaranteedTicks}回で出す。"
                        + $"{dot.UpperTicks}回の場合に範囲が上回る対象数: {(dot.UpperFirstHigher is { } f ? $"{f}体以上" : "なし")}");
                }
            }

            if (p.FollowUp is { } fu)
            {
                line(string.Empty);
                line($"- 派生技: {name(fu.FollowUpId)} 威力 {fu.FollowUpPotency}{(fu.FollowUpHitsMultipleTargets ? "(範囲)" : "(単体)")}。付与する側: {(fu.GrantedByBaseline ? "単体" : "範囲")}。同じ状態で使える派生技({string.Join("・", fu.Alternatives.Select(name))})のうち1つを1回だけ数える");
                line($"- 代わりの攻撃({fu.FillerRuleId}): 単体コンボ {fu.FillerSingle:0.##}/GCD、範囲コンボ {Linear(fu.FillerArea)}/GCD。1次式には単体コンボを使い、対象数ごとに範囲コンボも含めた結論と一致することを確かめた");
            }

            foreach (var x in p.Extras)
            {
                line($"- 条件付きの追加攻撃: {name(x.ActionId)} 威力 {x.Potency}{(x.HitsMultipleTargets ? "(範囲)" : "(単体)")}。{name(x.RequiresActionId)} の効果中だけ。発生する側: 単体 {(x.OnBaseline ? "あり" : "なし")}、範囲 {(x.OnCandidate ? "あり" : "なし")}、代わりの範囲コンボ {(x.OnFiller ? "あり" : "なし")}"
                    + (x.EnabledByCandidate ? $"。範囲の側({name(x.RequiresActionId)})の効果中に、ほかの技で発生する(1回あたり {Linear(x.PerUse)}、結論には加えない)" : string.Empty) + "。回数は固定しない");
            }
        }

        line(string.Empty);
        line("### レベルごとの変化");
        line(string.Empty);
        line("| ルール | 有効レベル | 単体 | 範囲 | 直接威力 | 実戦向け(通常表示に使う場合) | 内訳 |");
        line("|---|---|---|---|---|---|---|");
        foreach (var rule in practical)
        {
            string? last = null;
            var start = 0;
            for (var level = 1; level <= Level + 1; level++)
            {
                string? text = null;
                if (level <= Level && Evaluate(rule, level) is { Trend: { } trend } r)
                {
                    if (r.Practical is { Failed: false, Primary: null })
                    {
                        // 前提の効果がないレベル(派生技を付与しないなど)。直接威力の比較がそのまま結果。
                        text = $"{Steps(r.Baseline)} | {Steps(r.Candidate)} | {Higher(trend)} | このレベルでは前提の効果がない(直接威力のとおり) | —";
                    }
                    else if (r.Practical is not { Primary: { } primary } p)
                    {
                        Problems.Add($"{rule.Id}: Lv{level} で実戦向けの比較を計算できない({string.Join("、", r.Practical?.Reasons ?? [])})");
                        text = $"{Steps(r.Baseline)} | {Steps(r.Candidate)} | {Higher(trend)} | 計算できない | —";
                    }
                    else
                    {
                        var detail = p.Reduction is { } d
                            ? $"状態 +{d.StateBonus}、" + string.Join("、", d.Reduced.Select(a => $"{name(a.ActionId)} {a.Potency}")) + $"、1体だけ {Higher(p.Scenarios[1].Trend)}、活用しない {Higher(p.Scenarios[2].Trend)}"
                            : p.DamageOverTime is { } dot ? $"継続 {dot.PerTick}×{TickText(dot.Ticks.Value)}、必要回数 {Requirements(dot)}"
                                + (dot.UpperTicks is { } u ? $"(結論は少ないほうの {dot.GuaranteedTicks}回、推定 {dot.EstimatedTicks}回)、{u}回なら {(dot.UpperFirstHigher is { } f ? $"{f}体以上" : "上回らない")}" : string.Empty)
                                + string.Concat(p.Extras.Select(x => $"、{name(x.ActionId)} {x.Potency}は回数を固定しない"))
                            : p.FollowUp is { } fu ? $"{name(fu.FollowUpId)} {fu.FollowUpPotency}(代わり {fu.FillerSingle:0.##}/GCD)"
                                + string.Concat(p.Scenarios.Skip(1).Select(s => $"、{string.Join("・", p.Extras.Select(x => name(x.ActionId)))}を含む {Higher(s.Trend)}"))
                            : string.Join("、", p.Scenarios.Select(s => $"{s.State!.Condition} {s.Potencies!.Value.Baseline}対{s.Potencies.Value.Candidate}N: {Higher(s.Trend)}(同値 {Equal(s.Trend)})"));
                        text = $"{Steps(r.Baseline)} | {Steps(r.Candidate)} | {Higher(trend)}{(p.Kind == PracticalKind.StateVariants ? $"(同値 {Equal(trend)})" : string.Empty)} | {Higher(primary.Trend)}({ScenarioLabel(primary)}) | {detail}";
                    }
                }

                if (text == last)
                {
                    continue;
                }

                if (last != null)
                {
                    line($"| `{rule.Id}` | {start}〜{level - 1} | {last} |");
                }

                (last, start) = (text, level);
            }
        }
    }

    private static string ScenarioLabel(PracticalScenario s) => s.Kind switch
    {
        PracticalScenarioKind.StateActive => $"{s.State!.Condition} の効果中",
        PracticalScenarioKind.RecastFullUse => "リキャスト短縮をすべて活用、追加の技も全員に命中",
        PracticalScenarioKind.RecastSingleHit => "リキャスト短縮をすべて活用、追加の技は1体だけ",
        PracticalScenarioKind.RecastNoUse => "リキャスト短縮を活用しない(状態の威力上昇だけ)",
        PracticalScenarioKind.FollowUpUsed => "派生技を1回使い、もう一方はその GCD で代わりの攻撃",
        PracticalScenarioKind.FollowUpWithExtra => "派生技に加え、条件付きの追加攻撃が発生する場合",
        _ => "継続ダメージを下限の回数まで与える",
    };

    private static string TickText(ActionLens.Core.Sustained.TickCount t) => t.Minimum == t.Maximum ? $"{t.Minimum}回" : $"{t.Minimum}〜{t.Maximum}回";

    /// <summary>必要回数を、同じ回数の対象数でまとめる(例: 3体 4回、5〜6体 2回)。上回らない対象数は「上回らない」。</summary>
    private static string Requirements(DamageOverTimeDetail dot)
    {
        var parts = new List<string>();
        var groups = new List<(int Key, List<TickRequirement> Items)>();
        foreach (var r in dot.Requirements)
        {
            var key = r.WithinGuaranteed ? r.Ticks : -1;
            if (groups.Count > 0 && groups[^1].Key == key)
            {
                groups[^1].Items.Add(r);
            }
            else
            {
                groups.Add((key, [r]));
            }
        }

        foreach (var (key, g) in groups)
        {
            var (from, to) = (g[0].Targets, g[^1].Targets);
            var range = from == to ? $"{from}体" : to == ComparisonEngine.MaximumTargets && key == 0 ? $"{from}体以上" : $"{from}〜{to}体";
            parts.Add(key < 0 ? $"{range} 上回らない" : $"{range} {key}回" + (g.Any(x => x.EqualTicks == key - 1) ? "(1回少ないと同値)" : string.Empty));
        }

        return string.Join("、", parts);
    }

    private static string Label(ComparisonBasis basis) => basis switch
    {
        ComparisonBasis.SharedRecast => "リキャスト共有",
        ComparisonBasis.SharedResource => "リソース共通",
        _ => "同じ使用枠",
    };

    private static string Row(ComparisonTable t, int targets) => $"{t.Rows[targets - 1].Candidate:0.##} 対 {t.Rows[targets - 1].Baseline:0.##}";

    private static string Targets(ComparisonTable t) => t.EqualTargets.Count == 0 ? "なし" : string.Join("、", t.EqualTargets.Select(n => $"{n}体"));

    private static string Higher(ComparisonTable t) => t.FirstHigher is { } n ? $"{n}体以上" : "なし";

    private static string Equal(TargetCountTrend t) => t.EqualEverywhere ? "常に" : t.EqualAt is { } n ? $"{n}体" : "なし";

    /// <summary>範囲の側(比べる側)が上回る対象数。1次式から求めるので、16体を超えても書く。</summary>
    private static string Higher(TargetCountTrend t) => t.Higher is { } h ? (h.To is { } to ? $"{h.From}〜{to}体" : $"{h.From}体以上") : "なし";

    private static string Linear(LinearTotal t) =>
        $"{t.Intercept.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}{(t.Slope < 0 ? "-" : "+")}{Math.Abs(t.Slope).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}N";

    private string Steps(IReadOnlyList<ResolvedStep> steps) => string.Join(" + ", steps.Select(s => s.Component == null
        ? $"{name(s.ActionId)}×{s.Count}(威力なし)"
        : s.Count == 1 ? Step(s) : $"{Step(s)}×{s.Count}"));

    private ComparisonResult Evaluate(ComparisonRule rule, int level) => engine.Evaluate(rule, ComparisonContext.ForLevel(rule.Jobs[0], level));

    private string Step(ResolvedStep s) =>
        s.Component == null ? $"{name(s.ActionId)} 0(直接の威力なし)" :
        $"{name(s.ActionId)} {PotencyText.Of(s.Component)}{(s.Component.Falloff is { } f ? $"(2体目以降{f.RemainingRatio * 100:0}%)" : string.Empty)}";

    private string Evidence(ComparisonRule rule)
    {
        var pairs = rule.Baseline[0].Series.SelectMany(b => rule.Candidate[0].Series.Select(c => (Single: Facts(b), Area: Facts(c)))).ToList();
        if (rule.Practical?.Kind != PracticalKind.DamageOverTime && pairs.Any(p => HasDamageOverTime(p.Single.Id, rule) || HasDamageOverTime(p.Area.Id, rule)))
        {
            Problems.Add($"{rule.Id}: 継続ダメージを持つ技を、直接の威力だけで比べている");
        }

        switch (rule.Basis)
        {
            case ComparisonBasis.SharedRecast:
                var group = pairs[0].Single.CooldownGroup;
                if (group is 0 or ActionFacts.GlobalCooldownGroup || pairs.Any(p => p.Single.CooldownGroup != group || p.Area.CooldownGroup != group))
                {
                    Problems.Add($"{rule.Id}: リキャストを共有していない");
                }

                var text = pairs.SelectMany(p => new[] { p.Single, p.Area })
                    .Select(f => potencies.Get(f.Id, rule.Jobs[0], Level)!.EvaluatedDescription.Split('\n').FirstOrDefault(l => l.StartsWith(SharesRecast, StringComparison.Ordinal)))
                    .LastOrDefault(l => l != null);
                if (text == null)
                {
                    Problems.Add($"{rule.Id}: 説明文に、リキャストの共有の記載がない");
                }

                return $"CooldownGroup {group}。説明文「{text}」";

            case ComparisonBasis.SharedResource:
                var shared = pairs.Select(p => cost(p.Single.Id).SharedWith(cost(p.Area.Id))).ToList();
                if (shared.Contains(null))
                {
                    Problems.Add($"{rule.Id}: 同じ消費を確かめられない");
                }

                return string.Join("。", shared.OfType<string>().Distinct().Append(rule.Evidence).OfType<string>());

            default:
                if (pairs.Any(p => !p.Single.ConsumesGcd || !p.Area.ConsumesGcd))
                {
                    Problems.Add($"{rule.Id}: GCD ではない");
                }

                return rule.Evidence!;
        }
    }

    private ActionFacts Facts(uint id) => potencies.Catalog.Find(id)!;

    private bool HasDamageOverTime(uint id, ComparisonRule rule) =>
        rule.Metric == ComparisonMetric.Damage && potencies.Get(id, rule.Jobs[0], Level)!.Has(PotencyKind.DamageOverTime);

    /// <summary>威力減衰のある GCD を、データだけから探す。比較の書き忘れと、比べない理由の書き忘れを見つける。</summary>
    private List<(int Job, uint Id)> FindFalloff(IReadOnlyList<Entry> entries) =>
        entries.SelectMany(e => e.Jobs.Where(j => !IsLimitedOrClass(j)).Select(j => (Job: j, e)))
            .Where(x => Facts(x.e.Id).ConsumesGcd && x.e.Profile.Components.Any(c => c is { Kind: PotencyKind.Damage, Falloff: not null }))
            .Select(x => (x.Job, x.e.Id))
            .OrderBy(x => x.Job).ThenBy(x => x.Id)
            .ToList();

    /// <summary>ルールの書き忘れを見つけるため、データだけから競合しそうな組を探す。</summary>
    private List<(int Job, uint Single, uint Area)> FindPairs(IReadOnlyList<Entry> entries)
    {
        var result = new List<(int, uint, uint)>();
        foreach (var job in entries.SelectMany(e => e.Jobs).Distinct().Order().Where(j => !IsLimitedOrClass(j)))
        {
            var attacks = entries.Where(e => e.Jobs.Contains(job) && (e.Profile.Has(PotencyKind.Damage) || e.Profile.Unsupported.Any())).Select(e => Facts(e.Id)).ToList();
            var singles = attacks.Where(f => !IsArea(f, job)).ToList();
            foreach (var area in attacks.Where(f => IsArea(f, job)))
            {
                result.AddRange(singles.Where(s => Competes(s, area)).Select(s => (job, s.Id, area.Id)));
            }
        }

        return result;
    }

    private bool Competes(ActionFacts a, ActionFacts b)
    {
        var (x, y) = (cost(a.Id), cost(b.Id));
        return (a.CooldownGroup == b.CooldownGroup && a.CooldownGroup is not (0 or ActionFacts.GlobalCooldownGroup))
            || (!CommonCosts.Contains(x.PrimaryType) && (x.PrimaryType, x.PrimaryValue) == (y.PrimaryType, y.PrimaryValue));
    }

    private bool IsArea(ActionFacts f, int job) =>
        areas.Resolve(f.Area, Level).Primary.Shape != AreaShape.SingleTarget
        || potencies.Get(f.Id, job, Level)!.Components.Any(c => c is { Kind: PotencyKind.Damage, Falloff: not null });

    /// <summary>基本クラスの技は、ジョブの側で数える。リミテッドジョブは対象にしない。</summary>
    private static bool IsLimitedOrClass(int job) => job is < 19 or 26 or 29 or 36 or 43;

    private bool HasRule(int job, uint id) =>
        rules.Rules.Any(r => r.Basis != null && r.Pairing == ComparisonPairing.SingleVersusArea && r.Jobs.Contains(job) && r.Baseline.Concat(r.Candidate).Any(s => s.Series.Contains(id)));

    private bool IsCovered(int job, uint single, uint area) =>
        rules.Rules.Any(r => r.Jobs.Contains(job) && r.Baseline.Any(s => s.Series.Contains(single)) && r.Candidate.Any(s => s.Series.Contains(area)))
        || (HasRule(job, single) && HasRule(job, area))
        || Held.Any(h => h.Job == job && h.Actions.Contains(single) && h.Actions.Contains(area));
}
