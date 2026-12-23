// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 対象数の1次式による判定と、威力減衰のある技と均一威力の範囲 GCD の比較。GCD の消費と、技固有のリキャストの区別。
/// </summary>
public class FalloffComparisonTests
{
    private static readonly Dictionary<uint, (ActionFacts Facts, string NameJa, int Job)> Source = JsonDocument
        .Parse(DescriptionData.Read("comparison_samples_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (
            Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!,
            NameJa: e.GetProperty("nameJa").GetString()!,
            Job: e.GetProperty("job").GetInt32()))
        .ToDictionary(x => x.Facts.Id);

    private static readonly ComparisonRuleSet Rules = ComparisonRuleSet.LoadEmbedded();

    private sealed class Catalog(Func<ActionFacts, ActionFacts>? change = null) : IActionCatalog
    {
        private readonly WhiteMageCatalog whiteMage = new();

        public ActionFacts? Find(uint actionId) =>
            (Source.TryGetValue(actionId, out var s) ? s.Facts : whiteMage.Find(actionId)) is { } facts ? change?.Invoke(facts) ?? facts : null;
    }

    private static ComparisonEngine Engine(PotencyRepository potencies) => new(Rules, potencies, new AreaResolver(CorrectionSet.LoadEmbedded()));

    private static ComparisonResult Evaluate(string ruleId, int level = 100, Func<ActionFacts, ActionFacts>? change = null)
    {
        var rule = Rules.Rules.Single(r => r.Id == ruleId);
        return Engine(new PotencyRepository(new Catalog(change))).Evaluate(rule, ComparisonContext.ForLevel(rule.Jobs[0], level));
    }

    private static string NameJa(uint id) => Source.TryGetValue(id, out var s) ? s.NameJa : WhiteMageCatalog.NameJa(id);

    private static IReadOnlyList<string> Japanese(
        uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Normal, int level = 100, Func<ActionFacts, ActionFacts>? change = null)
    {
        var potencies = new PotencyRepository(new Catalog(change));
        var analyzer = new PerformanceAnalyzer(
            potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        return TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.Japanese, NameJa).Format(mode, id, analyzer.Analyze(id, ComparisonContext.ForLevel(job, level))!));
    }

    /// <summary>ディスクラシアII の威力だけを変えた、人工的なデータ。逆転する組を作るために使う。</summary>
    private static Func<ActionFacts, ActionFacts> DyskrasiaPotency(int potency) => f => f.Id == 24315
        ? DescriptionData.Replace(f, "potency of 170", $"potency of {potency}")
        : f;

    // ---- 1次式の判定(人工的な値) ----
    public static TheoryData<decimal, decimal, decimal, decimal, int?, int?, int?, int?, int?, bool> Trends => new()
    {
        // 基準 a+bN、比べる側 a+bN、上回る範囲(開始、終了)、下回る範囲(開始、終了)、同じ対象数、逆転
        { 350, 0, 0, 150, 3, null, 1, 2, null, true },          // グレアガ 対 ホーリガ: 3体以上で上回る
        { 0, 400, 800, 0, 1, 1, 3, null, 2, true },             // ラプチャー 対 ソラス: 2人で同じ、3人以上で下回る
        { 0, 170, 190, 190, 1, null, null, null, null, false }, // トキシコンII 対 ディスクラシアII を裏返した向き: 常に上回る
        { 0, 200, 190, 190, 1, 18, 20, null, 19, true },        // 減衰の側が上回り続けず、19体で同じ、20体以上で下回る
        { 0, 205, 190, 190, 1, 12, 13, null, null, true },      // 交点が整数でない(12.67…): 同じ対象数はない
        { 1000, 0, 0, 1, 1001, null, 1, 999, 1000, true },      // 16体を大きく超える: 1000体で同じ、1001体以上で上回る
        { 0, 150, 0, 150, null, null, null, null, null, false },// 常に同じ
        { 350, 0, 0, 0, null, null, 1, null, null, false },     // 常に下回る
        { 175, 0, 0, 175, 2, null, null, null, 1, false },      // 1体で同じ、2体以上で上回る(逆転ではない)
    };

    [Theory]
    [MemberData(nameof(Trends))]
    public void Trend_ClassifiesEveryTargetCount(
        decimal ba, decimal bb, decimal ca, decimal cb, int? higherFrom, int? higherTo, int? lowerFrom, int? lowerTo, int? equalAt, bool reverses)
    {
        var trend = new TargetCountTrend(new(ba, bb), new(ca, cb));

        Assert.Equal(higherFrom, trend.Higher?.From);
        Assert.Equal(higherTo, trend.Higher?.To);
        Assert.Equal(lowerFrom, trend.Lower?.From);
        Assert.Equal(lowerTo, trend.Lower?.To);
        Assert.Equal(equalAt, trend.EqualAt);
        Assert.Equal(reverses, trend.Reverses);
        Assert.Equal(ba == ca && bb == cb, trend.EqualEverywhere);

        // 範囲の境目の前後を、差の符号で直接確かめる。探索の上限には頼らない。
        foreach (var n in new[] { 1, 2, 3, 12, 13, 16, 17, 18, 19, 20, 21, 999, 1000, 1001, 100000 })
        {
            var expected = trend.OutcomeAt(n);
            Assert.Equal(expected == ComparisonOutcome.Higher, trend.Higher?.Contains(n) ?? false);
            Assert.Equal(expected == ComparisonOutcome.Lower, trend.Lower?.Contains(n) ?? false);
            Assert.Equal(expected == ComparisonOutcome.Equal, trend.EqualEverywhere || trend.EqualAt == n);
        }

        // 裏返すと、上回ると下回るが入れ替わる。
        var reversed = trend.Reverse();
        Assert.Equal(trend.Higher, reversed.Lower);
        Assert.Equal(trend.Lower, reversed.Higher);
        Assert.Equal(trend.EqualAt, reversed.EqualAt);
    }

    /// <summary>端数のある減衰(残り45%など)も、丸めずに比べる。</summary>
    [Fact]
    public void Trend_KeepsFractions()
    {
        // 主対象 650、追加 292.5 → 357.5 + 292.5N。均一の 300N と比べると 357.5 - 7.5N。47.67… で交わる。
        var trend = new TargetCountTrend(new(0, 300), new(357.5m, 292.5m));
        Assert.Equal(new TargetRange(1, 47), trend.Higher);
        Assert.Equal(new TargetRange(48, null), trend.Lower);
        Assert.Null(trend.EqualAt);
        Assert.Equal(48, trend.After!.From);
    }

    // ---- 1次式と、1〜16体の表が一致する ----
    [Fact]
    public void Trend_MatchesTheTable_ForEveryRule_AtEveryLevel()
    {
        var engine = Engine(new PotencyRepository(new Catalog()));
        foreach (var rule in Rules.Rules)
        {
            foreach (var level in new[] { 30, 50, 60, 70, 80, 85, 90, 92, 94, 96, 100 })
            {
                var r = engine.Evaluate(rule, ComparisonContext.ForLevel(rule.Jobs[0], level));
                if (r.Table is not { } table)
                {
                    Assert.Null(r.Trend);
                    continue;
                }

                var trend = r.Trend!;
                Assert.All(table.Rows, row =>
                {
                    Assert.Equal(row.Baseline, trend.Baseline.At(row.Targets));
                    Assert.Equal(row.Candidate, trend.Candidate.At(row.Targets));
                    Assert.Equal(row.Outcome, trend.OutcomeAt(row.Targets));
                });

                // 16体以内で上回り始めるなら、表と同じ対象数。表で見つからなければ、1次式では17体以上か、上回らない。
                Assert.True(table.FirstHigher == trend.FirstHigher || (table.FirstHigher == null && trend.FirstHigher is null or > ComparisonEngine.MaximumTargets));
                Assert.All(r.Variants, v => Assert.Equal(v.Table.Rows.Select(x => x.Outcome), v.Table.Rows.Select(x => v.Trend!.OutcomeAt(x.Targets))));
            }
        }
    }

    // ---- 現行のゲームデータの9組(有効レベル100) ----
    [Theory]
    [InlineData("whm-misery-holy", 700, 550)]
    [InlineData("whm-lily-cycle-holy", 175, 25)]
    [InlineData("whm-glare4-holy", 256, 234)]
    [InlineData("sge-toxikon-dyskrasia", 190, 20)]
    [InlineData("sge-pneuma-dyskrasia", 152, 58)]
    [InlineData("sge-phlegma-dyskrasia", 345, 175)]
    [InlineData("smn-ruin4-tridisaster", 312, 88)]
    [InlineData("brd-resonance-ladonsbite", 320, 180)]
    [InlineData("mch-fullmetal-scattergun", 225, 545)]
    [InlineData("mch-chainsaw-scattergun", 165, 365)]
    public void FalloffPairs_NeverReverse_AtLevel100(string ruleId, int intercept, int slope)
    {
        var r = Evaluate(ruleId);
        Assert.Equal(ComparisonStatus.Comparable, r.Status);

        // 減衰の側(基準側)から見た、1GCDあたりの差。
        var trend = r.Trend!;
        var difference = trend.Baseline.Divide(r.BaselineGcdCount) - trend.Candidate.Divide(r.GcdCount);
        Assert.Equal(new LinearTotal(intercept, slope), difference);
        Assert.False(trend.Reverses);
        Assert.Equal(new TargetRange(1, null), trend.Lower);
    }

    /// <summary>プネウマの説明文は「40% less」なので、追加対象の威力は 380 の 60% で 228。</summary>
    [Fact]
    public void Pneuma_AdditionalTargets_Take60Percent()
    {
        var pneuma = Evaluate("sge-pneuma-dyskrasia").Baseline[0];
        Assert.Equal(228m, PotencyCalculator.AdditionalTarget(pneuma.Component!));
        Assert.Contains(" ・プネウマ: 380+228×(N-1)", Japanese(24318, 40, TooltipDisplayMode.Detailed));
    }

    /// <summary>
    /// 現行の9組は Lv100 で逆転しないが、トキシコンは低いレベルで逆転する。Lv82〜93 では34体以上で、16体の表では見つからない。
    /// </summary>
    [Theory]
    [InlineData(70, 3, 4)]
    [InlineData(80, 15, 16)]
    [InlineData(85, 33, 34)]
    public void Toxikon_Reverses_AtLowerLevels(int level, int equal, int lowerFrom)
    {
        // 減衰の側(基準側)から見る。
        var trend = Evaluate("sge-toxikon-dyskrasia", level).Trend!.Reverse();
        Assert.Equal(equal, trend.EqualAt);
        Assert.Equal(lowerFrom, trend.Lower!.From);
        Assert.Equal(new TargetRange(1, equal - 1), trend.Higher);

        var summary = Japanese(level >= 82 ? 24316u : 24304u, 40, level: level).First();
        Assert.Equal($"発動条件を満たす場合: {equal}体で{NameJa(level >= 82 ? 24315u : 24297u)}と同威力、{lowerFrom}体以上で{NameJa(level >= 82 ? 24315u : 24297u)}より低威力(同数の敵に命中時)", summary);
    }

    /// <summary>人工的なデータで、整数の対象数で同じになる逆転と、整数で同じにならない逆転を表示する。</summary>
    [Fact]
    public void Reversal_IsDisplayed_WithArtificialData()
    {
        var equal = Japanese(24316, 40, TooltipDisplayMode.Detailed, change: DyskrasiaPotency(200));
        Assert.Equal("発動条件を満たす場合: 19体でディスクラシアIIと同威力、20体以上でディスクラシアIIより低威力", equal[0]);
        Assert.DoesNotContain(equal, l => l.StartsWith(" ・逆転する対象数", StringComparison.Ordinal)); // 結論の行と同じ内容なので書かない

        var fraction = Japanese(24316, 40, TooltipDisplayMode.Detailed, change: DyskrasiaPotency(205));
        Assert.Equal("発動条件を満たす場合: 13体以上でディスクラシアIIより低威力", fraction[0]);

        // 範囲 GCD の側からは、裏返した結果になる。ディスクラシアII には、この比較を出さない(showOn)。
        Assert.DoesNotContain(Japanese(24315, 40, change: DyskrasiaPotency(200)), l => l.Contains("トキシコン", StringComparison.Ordinal));
    }

    [Fact]
    public void Normal_PerUse_And_ExecutionCondition()
    {
        Assert.Equal("使用1回あたり: 対象数によらずディスクラシアIIより高威力(同数の敵に命中時)", Japanese(24318, 40)[0]);
        Assert.Equal("使用1回あたり: 対象数によらずスキャッターガンより高威力(同数の敵に命中時)", Japanese(25788, 31)[0]);
        Assert.Equal("発動条件を満たす場合: 対象数によらずホーリガより高威力(同数の敵に命中時)", Japanese(37009, 24)[0]);
        Assert.Equal("発動条件を満たす場合: 対象数によらずラドンバイトより高威力(同数の敵に命中時)", Japanese(36976, 23)[0]);
    }

    /// <summary>使用1回あたりの比較では、固有のリキャストを比較条件に書き、継続的な DPS の比較ではないと断る。</summary>
    [Fact]
    public void Detailed_PerUse_StatesTheOwnRecast()
    {
        var phlegma = Japanese(24313, 40, TooltipDisplayMode.Detailed);
        Assert.Contains(phlegma, l => l.StartsWith("比較条件: ", StringComparison.Ordinal)
            && l.EndsWith("フレグマIIIはチャージ式(1回の回復に40秒)の技で、使用1回あたりの比較(継続的なDPSの比較ではない)", StringComparison.Ordinal));
        Assert.Contains(
            Japanese(24318, 40, TooltipDisplayMode.Detailed),
            l => l.EndsWith("プネウマはリキャスト120秒の技で、使用1回あたりの比較(継続的なDPSの比較ではない)", StringComparison.Ordinal));
    }

    /// <summary>マクロコスモスは説明文の解析が一部だけなので、比較に加えない。</summary>
    [Fact]
    public void Macrocosmos_IsNotCompared() =>
        Assert.DoesNotContain(Rules.Rules, r => r.Baseline.Concat(r.Candidate).Any(s => s.Series.Contains(25874u)));

    // ---- GCD の消費、GCD の間隔、固有のリキャスト ----
    [Theory]
    [InlineData(24315u, true, 25, null, 0)]   // ディスクラシアII: GCD グループ
    [InlineData(24318u, true, 25, 1200, 0)]   // プネウマ: 固有のリキャスト120秒 + GCD(2つ目のリキャストグループが 58)
    [InlineData(24313u, true, 25, 400, 2)]    // フレグマIII: チャージ式 40秒 + GCD
    [InlineData(25788u, true, 25, 600, 0)]    // 回転のこぎり
    [InlineData(34620u, true, 25, 400, 2)]    // 壱の蛇【強砕】
    [InlineData(7496u, false, null, 1200, 0)] // 必殺剣・紅蓮: アビリティ
    public void GcdAndOwnRecast_AreSeparate(uint id, bool consumesGcd, int? gcd, int? own, int charges)
    {
        var facts = new Catalog().Find(id)!;
        Assert.Equal(consumesGcd, facts.ConsumesGcd);
        Assert.Equal(gcd, facts.GcdRecast100ms);
        Assert.Equal(own, facts.OwnRecast100ms);
        Assert.Equal(charges, facts.MaxCharges);

        // 現在のリキャスト(ゲームから読む値)が GCD の間隔を表すのは、GCD グループの技だけ。
        Assert.Equal(facts.CooldownGroup == ActionFacts.GlobalCooldownGroup, facts.RecastIsGcd);
    }

    /// <summary>
    /// 2つ目のリキャストグループで GCD を消費する技は、以前は「GCD でない」と判定され、同じ使用枠の比較が条件付きになっていた。
    /// </summary>
    [Fact]
    public void AdditionalCooldownGroup_CountsAsGcd()
    {
        Assert.Equal(ComparisonStatus.Comparable, Evaluate("sge-pneuma-dyskrasia").Status);
        var old = Evaluate("sge-pneuma-dyskrasia", change: f => f.Id == 24318 ? f with { AdditionalCooldownGroup = 0 } : f);
        Assert.Contains(old.Reasons, r => r.Reason == ComparisonReason.NotGlobalCooldown && r.Detail == 24318);
    }

    /// <summary>使用1回あたりでない比較では、固有のリキャストが違えば、従来どおり条件付きにする。</summary>
    [Fact]
    public void DifferentOwnRecast_IsConditional_UnlessPerUse()
    {
        var rule = Rules.Rules.Single(r => r.Id == "sge-pneuma-dyskrasia") with { Scope = ComparisonScope.PerGcd };
        var r = Engine(new PotencyRepository(new Catalog())).Evaluate(rule, ComparisonContext.ForLevel(40, 100));
        Assert.Equal(ComparisonStatus.Conditional, r.Status);
        Assert.Contains(r.Reasons, x => x.Reason == ComparisonReason.DifferentRecast);
    }

    [Fact]
    public void Json_ContainsTheLinearModel()
    {
        var potencies = new PotencyRepository(new Catalog());
        var analyzer = new PerformanceAnalyzer(
            potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        var info = analyzer.Analyze(24318, ComparisonContext.ForLevel(40, 100))!;
        var json = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions);
        var comparison = json.GetProperty("comparisons")[0];

        Assert.Equal("perUse", comparison.GetProperty("scope").GetString());
        Assert.Equal("falloffVersusArea", comparison.GetProperty("pairing").GetString());
        var linear = comparison.GetProperty("linear");
        Assert.Equal(152m, linear.GetProperty("baseline").GetProperty("intercept").GetDecimal());
        Assert.Equal(228m, linear.GetProperty("baseline").GetProperty("slope").GetDecimal());
        Assert.Equal(-152m, linear.GetProperty("difference").GetProperty("intercept").GetDecimal());
        Assert.Equal(-58m, linear.GetProperty("difference").GetProperty("slope").GetDecimal());
        Assert.False(linear.GetProperty("reverses").GetBoolean());
        Assert.Equal(16, comparison.GetProperty("result").GetProperty("rows").GetArrayLength());

        var step = comparison.GetProperty("baseline")[0];
        Assert.True(step.GetProperty("consumesGcd").GetBoolean());
        Assert.Equal(25, step.GetProperty("gcdRecast100ms").GetInt32());
        Assert.Equal(1200, step.GetProperty("ownRecast100ms").GetInt32());
        Assert.Equal(228m, step.GetProperty("additional").GetDecimal());
    }
}
