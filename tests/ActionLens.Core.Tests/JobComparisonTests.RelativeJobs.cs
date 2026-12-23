// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 基本の範囲攻撃、または基本の範囲コンボの1GCDの平均を 1.00 とした相対威力(全ジョブ)。
/// 期待値は現在の収録データ(2026.11.25)による。機工士の値は JobComparisonTests.Relative.cs で確かめる。
/// </summary>
public partial class JobComparisonTests
{
    private static RelativePotencyResult RelativeOf(
        uint id, int job, int level = 100, Func<ActionFacts, ActionFacts>? change = null, Func<uint, int?>? recast = null) =>
        Assert.Single(RelativeEngine(change).Compare(id, ComparisonContext.ForLevel(job, level) with { CurrentRecastMs = recast ?? (_ => null) }));

    private static RelativeRule RuleOf(int job) => Assert.Single(RelativeRules.Rules, r => r.Jobs.Contains(job));

    // ---- ルールと網羅 ----
    /// <summary>通常ジョブには、すべてルールがある。黒魔道士だけは、属性状態ごとに1つずつ、2つある。</summary>
    [Fact]
    public void RelativeRules_CoverEveryJob()
    {
        int[] jobs = [.. Enumerable.Range(19, 7), 27, 28, .. Enumerable.Range(30, 13).Where(j => j != 36)];
        Assert.Equal(21, jobs.Length);
        Assert.All(jobs.Where(j => j != 25), j => RuleOf(j));
        Assert.Equal(["astralFire", "umbralIce"], RelativeRules.Rules.Where(r => r.Jobs.Contains(BlackMage)).Select(r => r.State));
        Assert.All(RelativeRules.Rules.Where(r => !r.Jobs.Contains(BlackMage)), r => Assert.Null(r.State));
        Assert.All(RelativeRules.Exclusions, e => Assert.NotEmpty(e.Actions));
        Assert.All(RelativeRules.Exclusions, e => Assert.NotEmpty(e.Reason));
    }

    /// <summary>基準自身と、基準のコンボを構成する技には、どのレベルでも表示しない。属性状態の基準は JobComparisonTests.BlackMage.cs で確かめる。</summary>
    [Fact]
    public void Baselines_ShowNothingOnThemselves()
    {
        var (engine, combos) = (RelativeEngine(), ComboRuleSet.LoadEmbedded());
        Assert.All(RelativeRules.Rules.Where(r => r.State == null), rule =>
        {
            var ids = RelativeRuleSet.BaselineActions(rule.Baseline, combos);
            Assert.NotEmpty(ids);
            foreach (var level in new[] { 20, 50, 82, 100 })
            {
                Assert.All(ids, id => Assert.Empty(engine.Compare(id, ComparisonContext.ForLevel(rule.Jobs[0], level))));
            }
        });
    }

    /// <summary>単体攻撃には表示しない(フェルクリーヴ、ホーリースピリット、ジビトゥ)。</summary>
    [Theory]
    [InlineData(21, 3549)]
    [InlineData(19, 7384)]
    [InlineData(39, 24383)]
    public void SingleTarget_HasNoRelative(int job, uint id) => Assert.Empty(RelativeEngine().Compare(id, ComparisonContext.ForLevel(job, 100)));

    // ---- コンボの基準 ----
    /// <summary>基準は、1周の合計をGCD数で割った平均。レベルで技とコンボの長さが変わる。</summary>
    [Theory]
    [InlineData(19, 100, 340, 2)]
    [InlineData(21, 100, 250, 2)]
    [InlineData(32, 93, 260, 2)]
    [InlineData(32, 94, 280, 2)]
    [InlineData(37, 40, 260, 2)]
    [InlineData(20, 100, 410, 3)]
    [InlineData(22, 71, 230, 2)]
    [InlineData(22, 72, 380, 3)]
    [InlineData(22, 82, 400, 3)]
    [InlineData(30, 100, 220, 2)]
    [InlineData(34, 44, 210, 2)]
    [InlineData(34, 45, 420, 4)]
    [InlineData(39, 100, 320, 2)]
    [InlineData(41, 49, 640, 4)]
    [InlineData(41, 50, 1080, 6)]
    [InlineData(38, 100, 280, 2)]
    [InlineData(35, 83, 640, 4)]
    [InlineData(35, 84, 700, 4)]
    [InlineData(42, 44, 260, 2)]
    [InlineData(42, 100, 600, 3)]
    public void ComboBaseline_IsTheExactCycleAverage(int job, int level, int total, int gcds)
    {
        var baseline = RelativeEngine().Baseline(RuleOf(job), ComparisonContext.ForLevel(job, level))!;
        var combo = baseline.Combo!;
        Assert.Equal((gcds, gcds), (combo.GcdCount, combo.Steps.Count));
        Assert.Equal(new LinearTotal(0, total), combo.Cycle);
        Assert.All(new[] { 1, 3, 5, 16 }, n => Assert.Equal((decimal)total * n / gcds, baseline.PerGcd.At(n), 10));
    }

    /// <summary>1手しか習得していないレベルでは、その技が基準になる。1手目を習得する前は、基準も表示もない。</summary>
    [Theory]
    [InlineData(32, 39, 3621u, 120)]
    [InlineData(22, 61, 86u, 110)]
    [InlineData(41, 34, 34614u, 120)]
    [InlineData(42, 34, 34656u, 120)]
    [InlineData(24, 81, 139u, 140)]
    [InlineData(24, 82, 25860u, 150)]
    [InlineData(28, 54, 16539u, 165)]
    [InlineData(27, 74, 25826u, 120)]
    [InlineData(23, 82, 25783u, 140)]
    public void Baseline_SingleAction(int job, int level, uint action, int potency)
    {
        var baseline = RelativeEngine().Baseline(RuleOf(job), ComparisonContext.ForLevel(job, level))!;
        Assert.Null(baseline.Combo);
        Assert.Equal((action, new LinearTotal(0, potency)), (baseline.ActionId, baseline.PerGcd));
    }

    [Theory]
    [InlineData(24, 44)]
    [InlineData(20, 44)]
    [InlineData(21, 9)]
    [InlineData(35, 17)]
    public void Baseline_NotLearned_ShowsNothing(int job, int level)
    {
        var context = ComparisonContext.ForLevel(job, level);
        Assert.Null(RelativeEngine().Baseline(RuleOf(job), context));
        Assert.All(RuleOf(job).Actions, a => Assert.Null(RelativeEngine().Evaluate(RuleOf(job), a, context)));
    }

    /// <summary>基準のコンボに減衰や複数回攻撃があれば、対象数ごとの合計に含める(説明文を書き換えて確かめる)。</summary>
    [Fact]
    public void ComboBaseline_CountsFalloffAndHitsPerTarget()
    {
        // ミスリルテンペスト(コンボ140)を、2体目以降は半減とする。1周は 110×N + 140 + 70×(N-1)。
        var baseline = RelativeEngine(Replace(16462, "with a potency of ", "to the first enemy, 50% less for all remaining enemies, with a potency of "))
            .Baseline(RuleOf(21), ComparisonContext.ForLevel(21, 100));
        Assert.Equal(new LinearTotal(70, 180), baseline!.Combo!.Cycle);
        Assert.Equal((125m, 305m), (baseline.PerGcd.At(1), baseline.PerGcd.At(3)));
    }

    /// <summary>コンボの1手でも解析できなければ、理由を付けて倍率を出さない。表示は「算出できない」。</summary>
    [Fact]
    public void ComboBaseline_Unparsed_HasNoRatio()
    {
        var change = Replace(16462, "potency of ", "potency between 100 and ");
        var r = RelativeOf(3550, 21, change: change);
        Assert.Equal([RelativeReason.BaselineUnavailable], r.Reasons);
        Assert.Empty(r.Scenarios);
        Assert.Contains("基本範囲コンボ比：算出できない", TooltipRow.ToPlain(
            [.. new RelativePotencyTooltipFormatter(ResxLocalizer.Japanese, NameJa).Lines(TooltipDisplayMode.Normal, [r]).Select(l => l.Text)]));
    }

    // ---- 倍率 ----
    [Theory]
    [InlineData(21, 3550, 0, "1.44", "1.44")] // デシメート 180 ÷ 125
    [InlineData(21, 25753, 0, "3.84", "3.46")] // プライマルレンド
    [InlineData(37, 25760, 0, "6.92", "6.77")] // ダブルダウン
    [InlineData(24, 16535, 0, "6.22", "5.60")] // ハート・オブ・ミゼリ
    [InlineData(20, 36950, 0, "7.85", "7.38")] // 乾坤闘気弾。平均が割り切れない基準
    [InlineData(34, 36965, 0, "3.73", "3.73")] // 天道五剣
    [InlineData(39, 24398, 0, "5.96", "5.78")] // コムニオ
    [InlineData(35, 25858, 0, "3.08", "2.72")] // レゾリューション
    [InlineData(42, 34678, 0, "1.49", "1.23")] // ハンマースタンプ
    public void Relative_Jobs_Lv100(int job, uint id, int scenario, string three, string five)
    {
        var r = RelativeOf(id, job);
        Assert.Equal(RelativeTimeBasis.SameGcd, r.Basis);
        Assert.Equal((three, five), (Ratio(r, 3, scenario), Ratio(r, 5, scenario)));
    }

    /// <summary>GCD 外のアビリティは1GCD分に換算し、時間あたりにはしない。</summary>
    [Theory]
    [InlineData(19, 36922)]
    [InlineData(24, 3571)]
    [InlineData(30, 7401)]
    [InlineData(27, 36996)]
    [InlineData(22, 25773)]
    public void Relative_Abilities_AreConverted(int job, uint id)
    {
        var r = RelativeOf(id, job);
        Assert.Equal((RelativeTimeBasis.OffGcd, RelativeTimeSource.None, 1m), (r.Basis, r.TimeSource, r.BaselineUses));
        Assert.Null(r.ActionSeconds);
    }

    // ---- 特殊な GCD と詠唱 ----
    /// <summary>GCD の間隔がシートに書かれていれば補正する。固有のリキャストではなく、その技が使う GCD の間隔を使う。</summary>
    [Theory]
    [InlineData(27, 25832, 3.0, "1.46")] // ルビー・カタストロフィ
    [InlineData(27, 25834, 1.5, "1.39")] // エメラルド・カタストロフィ
    [InlineData(42, 34659, 3.3, "1.36")] // シアンブリザラ
    [InlineData(42, 34688, 6.0, "0.90")] // レインボードリップ
    [InlineData(41, 34633, 3.5, "1.35")] // 飛蛇の尾
    [InlineData(35, 7530, 1.5, "1.24")] // エンムーリネ・アン
    public void SpecialGcd_IsCorrected(int job, uint id, double seconds, string three)
    {
        var r = RelativeOf(id, job);
        Assert.Equal((RelativeTimeBasis.GcdIntervalCorrected, RelativeTimeSource.Sheet), (r.Basis, r.TimeSource));
        Assert.Equal(((decimal?)seconds, 2.5m), (r.ActionSeconds, r.BaselineGcdSeconds!.Value));
        Assert.Equal((decimal)seconds / 2.5m, r.BaselineUses);
        Assert.Equal(three, Ratio(r, 3));
    }

    /// <summary>コンボの基準の現在の間隔は、全部の手のリキャストが読めたときだけ使う(1手でも読めなければシートの値)。</summary>
    [Fact]
    public void ComboBaseline_UsesGameRecastOnlyWhenEveryStepIsKnown()
    {
        var all = RelativeOf(34633, 41, recast: id => id == 34633 ? 3000 : 2130);
        Assert.Equal(RelativeTimeSource.Game, all.TimeSource);
        Assert.Equal((3.0m, 2.13m), (all.ActionSeconds!.Value, all.BaselineGcdSeconds!.Value));

        var one = RelativeOf(34633, 41, recast: id => id == 34616 ? null : id == 34633 ? 3000 : 2130);
        Assert.Equal((RelativeTimeSource.Sheet, 3.5m, 2.5m), (one.TimeSource, one.ActionSeconds!.Value, one.BaselineGcdSeconds!.Value));
    }

    /// <summary>
    /// 詠唱が GCD より長ければ、詠唱時間を行動時間とする。現在の詠唱時間は読まないので、ゲームのリキャストは使わず、両方ともシートの値にそろえる。
    /// </summary>
    [Fact]
    public void Cast_LongerThanGcd_IsTheActionTime()
    {
        Func<uint, int?> recast = _ => 2400;
        var action = RelativeOf(37009, 24, change: f => f.Id == 37009 ? f with { Cast100ms = 40 } : f, recast: recast);
        Assert.Equal((RelativeTimeBasis.GcdIntervalCorrected, RelativeTimeSource.Sheet), (action.Basis, action.TimeSource));
        Assert.Equal((4.0m, 1.6m), (action.ActionSeconds!.Value, action.BaselineUses));
        Assert.Contains(RelativeConstraint.CastLongerThanGcd, action.Constraints);

        var baseline = RelativeOf(37009, 24, change: f => f.Id == 25860 ? f with { Cast100ms = 30 } : f, recast: recast);
        Assert.Equal((3.0m, RelativeTimeSource.Sheet), (baseline.BaselineGcdSeconds!.Value, baseline.TimeSource));
        Assert.Contains(RelativeConstraint.CastLongerThanGcd, baseline.Constraints);

        Assert.DoesNotContain(RelativeConstraint.CastLongerThanGcd, RelativeOf(37009, 24).Constraints);
    }

    /// <summary>連続魔で詠唱しない技の長い詠唱時間(5秒)は、赤魔道士の基準の時間に含めない。</summary>
    [Fact]
    public void Dualcast_IgnoresTheSkippedCast()
    {
        Assert.True(Source[16526].Facts.Cast100ms > Source[16526].Facts.Recast100ms);
        var baseline = RelativeEngine().Baseline(RuleOf(35), ComparisonContext.ForLevel(35, 100))!;
        Assert.Equal((2.5m, false), (baseline.SheetSeconds, baseline.CastBound));
        Assert.Equal([ComboAssumption.Dualcast], baseline.Combo!.Assumptions);
    }

    /// <summary>時間の根拠が足りない技は、1回あたりだけを示す。</summary>
    [Theory]
    [InlineData(30, 2266, RelativeConstraint.PreparationNotIncluded, "3.18")]
    [InlineData(38, 16004, RelativeConstraint.PreparationNotIncluded, null)]
    [InlineData(40, 37032, RelativeConstraint.PreparationNotIncluded, "2.35")]
    [InlineData(41, 34623, RelativeConstraint.GcdIntervalUnverified, "1.39")]
    [InlineData(39, 24397, RelativeConstraint.GcdIntervalUnknown, "1.38")]
    [InlineData(38, 36984, RelativeConstraint.GcdIntervalUnknown, "3.64")]
    public void UnknownTime_IsPerUseOnly(int job, uint id, RelativeConstraint constraint, string? three)
    {
        if (!Source.ContainsKey(id) || RelativeEngine().Compare(id, ComparisonContext.ForLevel(job, 100)).Count == 0)
        {
            Assert.Fail($"{id} がルールにない");
        }

        var r = RelativeOf(id, job);
        Assert.Equal((RelativeTimeBasis.PerUseOnly, 1m), (r.Basis, r.BaselineUses));
        Assert.Null(r.ActionSeconds);
        Assert.Contains(constraint, r.Constraints);
        if (three != null)
        {
            Assert.Equal(three, Ratio(r, 3));
        }
    }

    // ---- 条件付きの威力 ----
    /// <summary>状態・スタック数・消費量で変わる威力は、条件のない値と分けて、条件ごとに求める。</summary>
    [Theory]
    [InlineData(19, 16458, "神聖魔法効果アップ・レクイエスカットの効果なし=0.59|神聖魔法効果アップの効果中=1.47|レクイエスカットの効果中=2.06")]
    [InlineData(23, 16494, "乱れ撃ちの効果なし=1.43|乱れ撃ちの効果中=2.14")]
    [InlineData(41, 34638, "双鋭牙【連閃】の効果なし=0.28|双鋭牙【連閃】の効果中=0.44")]
    [InlineData(23, 7404, "詩心1つ=0.48|詩心2つ=1.05|詩心3つ=1.71")]
    [InlineData(23, 16496, "消費が最小=1.00|ソウルボイスの消費が最大=5.00")]
    [InlineData(39, 24385, "消費が最小=3.90|死の供物の消費が最大=5.42")]
    [InlineData(41, 34627, "祖霊降ろしの後以外=1.67|祖霊降ろしの後=2.36")]
    [InlineData(32, 25755, "ソルトアースの効果中=2.98")]
    public void Conditional_IsSplitByCondition(int job, uint id, string expected)
    {
        var lines = Lines(ResxLocalizer.Japanese, id, job, mode: TooltipDisplayMode.Detailed);
        var result = RelativeOf(id, job);
        Assert.Equal(expected.Split('|').Length, result.Scenarios.Count);
        foreach (var (item, i) in expected.Split('|').Select((x, i) => (x, i)))
        {
            var (name, value) = (item.Split('=')[0], item.Split('=')[1]);
            Assert.Equal(value, Ratio(result, 3, i));
            Assert.Contains(lines, l => l.StartsWith($" ・{name}: ", StringComparison.Ordinal) && l.Contains(value, StringComparison.Ordinal));
        }
    }

    /// <summary>名前を付けられない条件が増えたら、推測で表示せず、条件のない値だけにして制約に書く。</summary>
    [Fact]
    public void Conditional_UnknownName_IsNotGuessed()
    {
        var r = RelativeOf(16458, 19, change: Replace(16458, "Divine Might", "Another Might"));
        Assert.DoesNotContain(r.Scenarios, s => s.Condition?.Text.Contains("Another", StringComparison.Ordinal) == true);
        Assert.Contains(RelativeConstraint.ConditionalIgnored, r.Constraints);
    }

    /// <summary>現在のデータでは、名前を付けられない条件も、計算できない技もない(単体に戻る技を除く)。</summary>
    [Fact]
    public void AllRules_AreComputedAtEveryLevel()
    {
        var engine = RelativeEngine();
        var computed = 0;
        foreach (var rule in RelativeRules.Rules)
        {
            foreach (var level in Enumerable.Range(1, 100))
            {
                foreach (var target in rule.Actions)
                {
                    if (engine.Evaluate(rule, target, ComparisonContext.ForLevel(rule.Jobs[0], level)) is not { } r)
                    {
                        continue;
                    }

                    var at = $"{NameJa(r.ActionId)} Lv{level}";
                    Assert.True(r.Computed || r.Reasons is [RelativeReason.NotArea], $"{at}: {string.Join(",", r.Reasons)}");
                    Assert.False(r.Constraints.Contains(RelativeConstraint.ConditionalIgnored), at);
                    Assert.All(r.Scenarios, s => Assert.All(s.Rows, row => Assert.True(row.Ratio > 0, at)));
                    computed++;
                }
            }
        }

        Assert.NotEqual(0, computed);
    }

    // ---- コンボや派生の続き ----
    /// <summary>直前の技が必要な技には、必ずその技を書く。無条件に使えるようには見せない。</summary>
    [Fact]
    public void After_IsStated()
    {
        foreach (var rule in RelativeRules.Rules)
        {
            foreach (var target in rule.Actions.Where(a => a.After.Count > 0))
            {
                var (id, job) = (target.Series[^1], rule.Jobs[0]);
                Assert.NotEmpty(RelativeOf(id, job).After);
                var normal = Lines(ResxLocalizer.Japanese, id, job);
                Assert.Contains(normal, l => l.Contains("比（", StringComparison.Ordinal) && l.Contains("の後", StringComparison.Ordinal));
                Assert.Contains(Lines(ResxLocalizer.Japanese, id, job, mode: TooltipDisplayMode.Detailed), l => l.StartsWith(" ・使える場面: ", StringComparison.Ordinal));
            }
        }

        Assert.Contains("連続魔の範囲魔法の1GCD平均比（ヴァルフレア・ヴァルホーリーの後）：3体 2.71倍、5体 2.40倍", Lines(ResxLocalizer.Japanese, 16530, 35));
        Assert.Contains("vs Dualcast AoE per-GCD average (after Verflare or Verholy): 2.71× (3 targets), 2.40× (5 targets)", Lines(ResxLocalizer.English, 16530, 35));
    }

    /// <summary>説明文に「Combo Action:」がある技(コンボの続き)は、必ず直前の技を指定する。</summary>
    [Fact]
    public void ComboContinuations_DeclareTheirPredecessor() => Assert.All(
        RelativeRules.Rules.SelectMany(r => r.Actions).Where(a => a.Series.Any(id => Source.TryGetValue(id, out var s) && s.Facts.EnglishDescription.Contains("Combo Action", StringComparison.Ordinal))),
        a => Assert.NotEmpty(a.After));

    // ---- 表示 ----
    [Theory]
    [InlineData(21, 3550, "基本範囲コンボ比：1.44倍", "vs basic AoE combo: 1.44×")]
    [InlineData(20, 36950, "基本範囲コンボ比：3体 7.85倍、5体 7.38倍", "vs basic AoE combo: 7.85× (3 targets), 7.38× (5 targets)")]
    [InlineData(19, 36922, "基本範囲コンボ1GCD分との比：3体 3.53倍、5体 3.06倍", "vs one GCD of basic AoE combo: 3.53× (3 targets), 3.06× (5 targets)")]
    [InlineData(30, 2266, "基本範囲コンボ比（1回あたり、準備の時間は含まない）：3.18倍", "vs basic AoE combo (per use; preparation time not included): 3.18×")]
    [InlineData(40, 37032, "ディスクラシアII比（1回あたり、準備の時間は含まない、継続ダメージ完走時）：2.35倍", "vs Dyskrasia II (per use; preparation time not included; With full DoT): 2.35×")]
    [InlineData(41, 34633, "基本範囲コンボ比（同じ時間あたり）：3体 1.35倍、5体 1.08倍", "vs basic AoE combo (per same time): 1.35× (3 targets), 1.08× (5 targets)")]
    [InlineData(38, 16004, "基本範囲コンボ比（1回あたり、準備の時間は含まない、ステップ成功4回）：3体 5.57倍、5体 4.83倍",
        "vs basic AoE combo (per use; preparation time not included; 4 successful steps): 5.57× (3 targets), 4.83× (5 targets)")]
    [InlineData(32, 25755, "基本範囲コンボ1GCD分との比（ソルトアースの効果中）：3体 2.98倍、5体 2.86倍",
        "vs one GCD of basic AoE combo (Salted Earth active): 2.98× (3 targets), 2.86× (5 targets)")]
    public void Relative_Jobs_Normal(int job, uint id, string japanese, string english)
    {
        Assert.Contains(japanese, Lines(ResxLocalizer.Japanese, id, job));
        Assert.Contains(english, Lines(ResxLocalizer.English, id, job));
    }

    /// <summary>1手だけのレベルでは、コンボではなく技の名前を基準として書く。</summary>
    [Fact]
    public void Relative_Normal_NamesTheActionBeforeTheComboExists()
    {
        Assert.Contains("アンリーシュ1回分との比：0.83倍", Lines(ResxLocalizer.Japanese, 16466, 32, 39));
        Assert.Contains("基本範囲コンボ1GCD分との比：0.77倍", Lines(ResxLocalizer.Japanese, 16466, 32, 40));
    }

    /// <summary>詳細表示は、基準のコンボの構成、1周の合計と平均、式、前提を書く。割り切れない平均は、丸めた値で割るように書かない。</summary>
    [Fact]
    public void Relative_Jobs_Detailed()
    {
        var detailed = Lines(ResxLocalizer.Japanese, 3550, 21, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("基本範囲コンボを1.00とした相対威力（同じ対象数、範囲はすべての敵に命中）", detailed);
        Assert.Contains(" ・式: (180×N) ÷ (125×N)", detailed);
        Assert.Contains(" ・基準: オーバーパワー → ミスリルテンペスト（2GCD）", detailed);
        Assert.Contains(" ・基準の平均威力: (250×N) ÷ 2GCD = 125×N", detailed);
        Assert.Contains(" ・比べ方: 1GCDと、基本範囲コンボの1GCDの平均（同じ行動時間）", detailed);

        var monk = Lines(ResxLocalizer.Japanese, 36950, 20, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・式: (1400 + 910×(N-1)) ÷ (410÷3×N)", monk);
        Assert.Contains(monk, l => l.StartsWith(" ・計算範囲: 基準のコンボに、必ずクリティカルヒットする技がある", StringComparison.Ordinal));
        Assert.DoesNotContain(monk, l => l.StartsWith(" ・基準の前提", StringComparison.Ordinal)); // 単体の手順だけの仮定は書かない

        Assert.Contains(" ・基準の前提: 威力を上げる状態を途切れさせずに続ける", Lines(ResxLocalizer.Japanese, 34633, 41, mode: TooltipDisplayMode.Detailed));
        Assert.Contains(" ・基準の前提: 2手目は連続魔で詠唱なし", Lines(ResxLocalizer.Japanese, 7530, 35, mode: TooltipDisplayMode.Detailed));
        Assert.Contains(Lines(ResxLocalizer.Japanese, 36996, 27, mode: TooltipDisplayMode.Detailed), l => l.StartsWith(" ・基準の前提: トランスや召喚獣の効果がない状態", StringComparison.Ordinal));
        Assert.Contains(Lines(ResxLocalizer.Japanese, 3550, 21, mode: TooltipDisplayMode.Developer), l => l.Contains("war-basic", StringComparison.Ordinal) && l.Contains("0+250N", StringComparison.Ordinal));

        // 場合が多い技では、多数の対象の行を場合の数だけ並べない。開発者表示には残す。
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 16004, 38, mode: TooltipDisplayMode.Detailed), l => l.Contains("多数の対象", StringComparison.Ordinal));
        Assert.Contains(Lines(ResxLocalizer.Japanese, 16004, 38, mode: TooltipDisplayMode.Developer), l => l.Contains("多数の対象", StringComparison.Ordinal));
    }

    /// <summary>
    /// 「条件なし」は、条件に関係なくその威力になるように読めるので、どの技・レベルの表示にも出さない。満たしていない条件を書く。
    /// </summary>
    [Fact]
    public void Unconditional_IsNeverShown()
    {
        var (engine, checkedResults) = (RelativeEngine(), 0);
        var english = new RelativePotencyTooltipFormatter(ResxLocalizer.English, id => Source.TryGetValue(id, out var s) ? s.Facts.EnglishName : id.ToString());
        var japanese = new RelativePotencyTooltipFormatter(ResxLocalizer.Japanese, NameJa);
        foreach (var rule in RelativeRules.Rules)
        {
            foreach (var level in new[] { 38, 50, 70, 90, 100 })
            {
                var results = rule.Actions.Select(a => engine.Evaluate(rule, a, ComparisonContext.ForLevel(rule.Jobs[0], level))).OfType<RelativePotencyResult>()
                    .Where(r => r.Scenarios.Any(s => s.Condition != null)).ToList();
                checkedResults += results.Count;
                foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed })
                {
                    Assert.DoesNotContain(japanese.Lines(mode, results), l => l.Text.Contains("条件なし", StringComparison.Ordinal));
                    Assert.DoesNotContain(english.Lines(mode, results), l => l.Text.Contains("Unconditional", StringComparison.Ordinal));
                }
            }
        }

        Assert.NotEqual(0, checkedResults);
    }

    /// <summary>シャドウバイトは、逆転する対象数の比較と相対威力で、同じ条件名を使う(日英)。</summary>
    [Fact]
    public void Shadowbite_ConditionNames_MatchTheComparison()
    {
        var japanese = Lines(ResxLocalizer.Japanese, Shadowbite, Bard);
        Assert.Contains(" ・乱れ撃ちの効果なし: 1.43倍", japanese);
        Assert.Contains(" ・乱れ撃ちの効果中: 2.14倍", japanese);
        var english = Lines(ResxLocalizer.English, Shadowbite, Bard);
        Assert.Contains(" ・Without Barrage: 1.43×", english);
        Assert.Contains(" ・While under Barrage: 2.14×", english);
        foreach (var (lines, labels) in new[] { (japanese, new[] { " ・乱れ撃ちの効果中: ", " ・乱れ撃ちの効果なし: " }), (english, [" ・While under Barrage: ", " ・Without Barrage: "]) })
        {
            Assert.All(labels, label => Assert.Equal(2, lines.Count(l => l.StartsWith(label, StringComparison.Ordinal))));
        }

        Assert.Contains("vs basic AoE combo:", Lines(ResxLocalizer.English, 16458, 19));
        Assert.Contains(" ・Without Divine Might or Requiescat: 0.59×", Lines(ResxLocalizer.English, 16458, 19));
        Assert.Contains(" ・Not after Reawaken: 1.67× (3 targets), 1.33× (5 targets)", Lines(ResxLocalizer.English, 34627, 41));
    }

    /// <summary>赤魔道士の基準は、2手の合計ではなく1GCDの平均だと、通常・詳細・英語のどれでも分かる。</summary>
    [Fact]
    public void RedMage_StatesThePerGcdAverage()
    {
        Assert.Contains("連続魔の範囲魔法の1GCD平均比（GCD外の換算）：2.40倍", Lines(ResxLocalizer.Japanese, 7519, 35));
        Assert.Contains("vs Dualcast AoE per-GCD average (off-GCD, converted): 2.40×", Lines(ResxLocalizer.English, 7519, 35));
        Assert.Contains("連続魔の範囲魔法の1GCD平均比（同じ時間あたり）：1.24倍", Lines(ResxLocalizer.Japanese, 7530, 35));

        var detailed = Lines(ResxLocalizer.Japanese, 16530, 35, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("連続魔の範囲魔法の1GCD平均を1.00とした相対威力（同じ対象数、範囲はすべての敵に命中）", detailed);
        Assert.Contains(" ・基準の平均威力: (700×N) ÷ 4GCD = 175×N", detailed);
        Assert.Contains(" ・比べ方: 1GCDと、連続魔の範囲魔法の1GCDの平均（同じ行動時間）", detailed);
        Assert.Contains("Relative potency with Dualcast AoE per-GCD average as 1.00 (same number of targets; AoE hits every enemy)",
            Lines(ResxLocalizer.English, 16530, 35, mode: TooltipDisplayMode.Detailed));
        foreach (var id in RuleOf(35).Actions.SelectMany(a => a.Series))
        {
            Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, id, 35, mode: TooltipDisplayMode.Detailed), l => l.Contains("2手を", StringComparison.Ordinal) || l.Contains("2手比", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// 火遁の術の倍率は幻影野槌を含まない。詳細表示にそれを書き、幻影野槌を含む上の比較がある技では、計算範囲の違いも書く。
    /// 通常表示と倍率は変わらない。幻影野槌を習得する前(Lv85以下)には書かない。
    /// </summary>
    [Fact]
    public void Katon_StatesThatHollowNozuchiIsNotIncluded()
    {
        const string Omitted = " ・含めない効果: 土遁の術の効果中に発生する幻影野槌（この技と基準のコンボのどちらで発生する分も）";
        Assert.Contains(Omitted + "。幻影野槌を含む上の「土遁の術の効果中」の比較とは、計算範囲が違う", Lines(ResxLocalizer.Japanese, 2266, 30, mode: TooltipDisplayMode.Detailed));
        Assert.Contains(Omitted, Lines(ResxLocalizer.Japanese, 16491, 30, mode: TooltipDisplayMode.Detailed)); // 幻影野槌を含む比較がない
        Assert.Contains(Lines(ResxLocalizer.English, 2266, 30, mode: TooltipDisplayMode.Detailed), l =>
            l.StartsWith(" ・Not included: Hollow Nozuchi triggered while Doton is active", StringComparison.Ordinal) && l.Contains("so the scope differs", StringComparison.Ordinal));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 2266, 30), l => l.StartsWith(" ・含めない効果", StringComparison.Ordinal));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 2266, 30, 85, TooltipDisplayMode.Detailed), l => l.StartsWith(" ・含めない効果", StringComparison.Ordinal));

        Assert.Equal([new RelativeOmission(25776, 2270)], RelativeOf(2266, 30).Omitted);
        Assert.Equal("3.18", Ratio(RelativeOf(2266, 30), 3));
        Assert.Contains(RelativeRuleSet.Parse("""{"schemaVersion":1,"rules":[{"id":"x","jobs":[31],"baseline":{"series":[2870]},"actions":[{"series":[16497],"omitted":[{"series":[],"requires":1}]}],"evidence":"e"}]}""").Issues,
            i => i.Contains("含めない追加攻撃", StringComparison.Ordinal));
    }

    /// <summary>テクニカルフィニッシュは、通常表示では4回成功だけ、詳細表示では0〜4回のすべてを書く。</summary>
    [Fact]
    public void TechnicalFinish_NormalShowsTheMaximum_DetailedShowsAll()
    {
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 16004, 38), l => l.StartsWith(" ・ステップ成功", StringComparison.Ordinal));
        var detailed = Lines(ResxLocalizer.Japanese, 16004, 38, mode: TooltipDisplayMode.Detailed);
        Assert.All(Enumerable.Range(0, 5), n => Assert.Contains(detailed, l => l.StartsWith($" ・ステップ成功{n}回: ", StringComparison.Ordinal)));
    }

    /// <summary>ブラックコメット: ゲーム内で確認した時間補正(実際のリキャスト 3.22秒、基準の平均GCD 2.44秒)。</summary>
    [Fact]
    public void BlackComet_UsesTheConfirmedInterval()
    {
        var r = RelativeOf(34663, 42, recast: id => id == 34663 ? 3220 : 2440);
        Assert.Equal((RelativeTimeBasis.GcdIntervalCorrected, RelativeTimeSource.Game), (r.Basis, r.TimeSource));
        Assert.Equal((3.22m, 2.44m), (r.ActionSeconds!.Value, r.BaselineGcdSeconds!.Value));
        Assert.Equal(3.22m / 2.44m, r.BaselineUses);
    }

    // ---- 診断 JSON ----
    [Fact]
    public void Relative_Diagnostic_KeepsComboAfterAndCondition()
    {
        JsonElement Relative(uint id, int job) => Assert.Single(JsonSerializer
            .SerializeToElement(PerformanceDiagnostic.From(Analyzer().Analyze(id, ComparisonContext.ForLevel(job, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("relative").EnumerateArray().ToList());

        var blade = Relative(25748, 19);
        var combo = blade.GetProperty("baselineCombo");
        Assert.Equal("pld-basic", combo.GetProperty("comboId").GetString());
        Assert.Equal([7381u, 16457u], combo.GetProperty("steps").EnumerateArray().Select(x => x.GetUInt32()));
        Assert.Equal(2, combo.GetProperty("gcdCount").GetInt32());
        Assert.Equal([16459u], blade.GetProperty("after").EnumerateArray().Select(x => x.GetUInt32()));
        var condition = blade.GetProperty("scenarios")[1];
        Assert.Equal("conditional", condition.GetProperty("kind").GetString());
        Assert.Equal("requiescat", condition.GetProperty("condition").GetProperty("id").GetString());

        var omitted = Assert.Single(Relative(2266, 30).GetProperty("omitted").EnumerateArray().ToList());
        Assert.Equal((25776u, 2270u), (omitted.GetProperty("actionId").GetUInt32(), omitted.GetProperty("requiresActionId").GetUInt32()));

        Assert.Equal(JsonValueKind.Null, Relative(16535, 24).TryGetProperty("baselineCombo", out var none) ? none.ValueKind : JsonValueKind.Null);
    }
}
