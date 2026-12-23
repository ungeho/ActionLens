// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>機工士の実戦向けの比較(リキャスト短縮、継続ダメージ)。</summary>
public partial class JobComparisonTests
{
    private const int Machinist = 31;
    private const uint HeatBlast = 7410, BlazingShot = 36978, AutoCrossbow = 16497, Drill = 16498, Bioblaster = 16499;
    private const uint GaussRound = 2874, Ricochet = 2890, DoubleCheck = 36979, Checkmate = 36980, Hypercharge = 17209;

    private static PracticalComparison Practical(string ruleId, int level = 100, Func<ActionFacts, ActionFacts>? change = null) =>
        Evaluate(ruleId, level, change).Practical!;

    private static Func<ActionFacts, ActionFacts> Replace(uint id, string from, string to) =>
        f => f.Id == id ? DescriptionData.Replace(f, from, to) : f;

    private static IReadOnlyList<int?> FirstHigher(PracticalComparison p) => p.Scenarios.Select(s => s.Trend.FirstHigher).ToList();

    // ---- ブレイズショットとオートボウガン ----

    /// <summary>
    /// Lv100: (240+20) + 0.5×(54+126N)×2 = 314+126N 対 180N。追加のアビリティが全員に命中すれば6体、1体だけなら3体、活用しなければ2体から。
    /// 直接威力の比較(240 対 180N で2体から)は変えない。
    /// </summary>
    [Fact]
    public void Overheat_Lv100_AddsRecastReductionAndOverheated()
    {
        var result = Evaluate("mch-overheat");
        var p = result.Practical!;

        Assert.Empty(p.Reasons);
        Assert.Equal(2, result.Trend!.FirstHigher);
        Assert.Equal((240m, 0m), (result.Trend.Baseline.Intercept, result.Trend.Baseline.Slope));
        Assert.Equal(
            [PracticalScenarioKind.RecastFullUse, PracticalScenarioKind.RecastSingleHit, PracticalScenarioKind.RecastNoUse],
            p.Scenarios.Select(s => s.Kind));
        Assert.Equal([6, 3, 2], FirstHigher(p));

        var full = p.Primary!.Trend;
        Assert.Equal((314m, 126m, 0m, 180m), (full.Baseline.Intercept, full.Baseline.Slope, full.Candidate.Intercept, full.Candidate.Slope));
        Assert.Equal((944m, 900m), (full.Baseline.At(5), full.Candidate.At(5)));
        Assert.Equal((1070m, 1080m), (full.Baseline.At(6), full.Candidate.At(6)));
        Assert.Null(full.EqualAt);
        Assert.Equal((440m, 0m), (p.Scenarios[1].Trend.Baseline.Intercept, p.Scenarios[1].Trend.Baseline.Slope));
        Assert.Equal(260m, p.Scenarios[2].Trend.Baseline.Intercept);

        var d = p.Reduction!;
        Assert.Equal((Hypercharge, 20, true, false), (d.StateActionId!.Value, d.StateBonus, d.BonusOnBaseline, d.BonusOnCandidate));
        Assert.Equal([DoubleCheck, Checkmate], d.Reduced.Select(r => r.ActionId));
        Assert.All(d.Reduced, r => Assert.Equal((180, 300, 15, 0.5m, 0.7m), (r.Potency, r.Recast100ms, r.ReductionSeconds, r.UsesPerBaseline, r.RemainingRatio!.Value)));
    }

    /// <summary>活用率ごとの判定。100% 6体、75% 4体、50% 3体、25%・0% 2体。</summary>
    [Theory]
    [InlineData(1.0, 6)]
    [InlineData(0.75, 4)]
    [InlineData(0.5, 3)]
    [InlineData(0.25, 2)]
    [InlineData(0.0, 2)]
    public void Overheat_Utilization(double rate, int first) =>
        Assert.Equal(first, Practical("mch-overheat").Reduction!.TrendAt((decimal)rate).FirstHigher);

    /// <summary>説明文の威力を 250 にすると、6体でちょうど同じ(324+... = 1080)になり、7体から上回る。境界の同値を確かめる。</summary>
    [Fact]
    public void Overheat_Boundary_EqualAtSix()
    {
        var full = Practical("mch-overheat", change: Replace(BlazingShot, ",240,", ",250,")).Primary!.Trend;
        Assert.Equal(6, full.EqualAt);
        Assert.Equal(7, full.FirstHigher);
        Assert.Equal((1080m, 1080m), (full.Baseline.At(6), full.Candidate.At(6)));
    }

    /// <summary>
    /// 有効レベルで、短縮されるアビリティと威力が変わる。Lv90 はガウスラウンド・リコシェット(130)で4体、
    /// Lv92 はダブルチェック・チェックメイト(180)とオートボウガン140で22体、Lv60 はヒートブラストで4体。
    /// </summary>
    [Theory]
    [InlineData(60, HeatBlast, GaussRound, Ricochet, 4, 3, 2)]
    [InlineData(90, BlazingShot, GaussRound, Ricochet, 4, 3, 2)]
    [InlineData(92, BlazingShot, DoubleCheck, Checkmate, 22, 4, 2)]
    [InlineData(100, BlazingShot, DoubleCheck, Checkmate, 6, 3, 2)]
    public void Overheat_LevelSync(int level, uint single, uint first, uint second, int full, int singleHit, int noUse)
    {
        var result = Evaluate("mch-overheat", level);
        Assert.Equal(single, result.Baseline[0].ActionId);
        Assert.Equal([first, second], result.Practical!.Reduction!.Reduced.Select(r => r.ActionId));
        Assert.Equal([full, singleHit, noUse], FirstHigher(result.Practical));
    }

    /// <summary>Lv90: 240 + 0.5×130(ガウスラウンド、単体) + 0.5×(130+91(N-1))(リコシェット) = 324.5+45.5N 対 140N。</summary>
    [Fact]
    public void Overheat_Lv90_Formula()
    {
        var full = Practical("mch-overheat", 90).Primary!.Trend;
        Assert.Equal((324.5m, 45.5m, 140m), (full.Baseline.Intercept, full.Baseline.Slope, full.Candidate.Slope));
    }

    /// <summary>説明文の短縮の対象がルールのアクションと合わなければ、計算しない。通常表示は直接威力の結論に戻る。</summary>
    [Fact]
    public void Overheat_DescriptionMismatch_IsNotGuessed()
    {
        var change = Replace(BlazingShot, "Checkmate", "Gauss Round");
        var p = Practical("mch-overheat", change: change);
        Assert.Equal([PracticalReason.DescriptionMismatch], p.Reasons);
        Assert.Null(p.Primary);
    }

    // ---- ドリルとバイオブラスト ----

    /// <summary>
    /// Lv100: ドリル 660 対 バイオブラスト 50N + 継続 50×t×N。上回るのに必要な回数は 3体 4回、4体 3回、5体 2回、7体 1回、14体 0回。
    /// 2体以下は5回でも上回らない。直接威力だけの比較(14体から)は変えない。
    /// </summary>
    [Fact]
    public void DrillBioblaster_Lv100_RequiredTicks()
    {
        var result = Evaluate("mch-drill-bioblaster");
        var p = result.Practical!;
        var dot = p.DamageOverTime!;

        Assert.Empty(p.Reasons);
        Assert.Equal(14, result.Trend!.FirstHigher);
        Assert.Equal(14, dot.DirectOnlyFrom);
        Assert.Equal((Bioblaster, 50, 5, 5), (dot.ActionId, dot.PerTick, dot.Ticks.Value.Minimum, dot.Ticks.Value.Maximum));
        Assert.Equal(ValueBasis.Assumed, dot.Ticks.Basis);
        Assert.Equal(3, p.Primary!.Trend.FirstHigher);
        Assert.Equal((660m, 0m, 300m), (p.Primary.Trend.Baseline.Intercept, p.Primary.Trend.Candidate.Intercept, p.Primary.Trend.Candidate.Slope));

        Assert.False(dot.At(1)!.WithinGuaranteed);
        Assert.False(dot.At(2)!.WithinGuaranteed);
        Assert.Equal(
            [(3, 4), (4, 3), (5, 2), (6, 2), (7, 1), (13, 1), (14, 0), (16, 0)],
            new[] { 3, 4, 5, 6, 7, 13, 14, 16 }.Select(n => (n, dot.At(n)!.Ticks)));
        Assert.All(dot.Requirements.Where(r => r.Targets >= 3), r => Assert.True(r.WithinGuaranteed));
    }

    /// <summary>ドリルの威力を 600 にすると、3体3回・4体2回・6体1回・12体0回で同じになり、必要な回数はそれより1回多い。</summary>
    [Fact]
    public void DrillBioblaster_EqualTicks()
    {
        var dot = Practical("mch-drill-bioblaster", change: Replace(Drill, ",660,", ",600,")).DamageOverTime!;
        Assert.Equal(
            [(3, 4, 3), (4, 3, 2), (6, 2, 1), (12, 1, 0)],
            new[] { 3, 4, 6, 12 }.Select(n => (n, dot.At(n)!.Ticks, dot.At(n)!.EqualTicks!.Value)));
        Assert.Null(dot.At(5)!.EqualTicks);
    }

    /// <summary>Lv72〜93 はドリル 620。継続ダメージなしで上回るのは13体から。必要回数は 3体 4回のまま。</summary>
    [Fact]
    public void DrillBioblaster_LevelSync()
    {
        Assert.NotEqual(ComparisonStatus.Comparable, Evaluate("mch-drill-bioblaster", 71).Status);
        var dot = Practical("mch-drill-bioblaster", 72).DamageOverTime!;
        Assert.Equal(13, dot.DirectOnlyFrom);
        Assert.Equal((4, 0), (dot.At(3)!.Ticks, dot.At(13)!.Ticks));
    }

    /// <summary>継続効果の計算がなければ、継続ダメージの比較だけを計算しない(直接威力の比較は残る)。</summary>
    [Fact]
    public void DrillBioblaster_WithoutSustained_IsNotGuessed()
    {
        var rule = Rules.Rules.Single(r => r.Id == "mch-drill-bioblaster");
        var engine = new ComparisonEngine(Rules, new PotencyRepository(new Catalog()), new Areas.AreaResolver(Areas.CorrectionSet.LoadEmbedded()));
        var result = engine.Evaluate(rule, ComparisonContext.ForLevel(Machinist, 100));
        Assert.Equal(14, result.Trend!.FirstHigher);
        Assert.Equal([PracticalReason.SustainedUnavailable], result.Practical!.Reasons);
    }

    // ---- Tooltip ----

    /// <summary>通常表示は、実戦向けの結論と条件だけ。両方の Tooltip で向きが正しい。</summary>
    [Theory]
    [InlineData(AutoCrossbow, "6体以上でブレイズショットより高威力(範囲はすべての敵に命中、リキャスト短縮分を活用時)")]
    [InlineData(BlazingShot, "6体以上でオートボウガンより低威力(範囲はすべての敵に命中、リキャスト短縮分を活用時)")]
    [InlineData(Bioblaster, "3体以上でドリルより高威力(範囲はすべての敵に命中、継続ダメージ5回がすべて入る場合〔回数は仮定〕)")]
    [InlineData(Drill, "3体以上でバイオブラストより低威力(範囲はすべての敵に命中、継続ダメージ5回がすべて入る場合〔回数は仮定〕)")]
    public void Normal_ShowsPracticalConclusion(uint id, string expected)
    {
        var lines = Japanese(id, Machinist);
        Assert.Contains(expected, lines);
        Assert.DoesNotContain(lines, l => l.Contains("2体以上でブレイズショット", StringComparison.Ordinal) || l.Contains("14体以上", StringComparison.Ordinal));
    }

    /// <summary>
    /// 継続ダメージは、すべて入る場合の対象数(3体以上)を結論にし、3体で必要な回数(4回)は補足の行に書く。
    /// 4体以上でも4回必要に読めないよう、対象が多いほど少ない回数で済むことを添える。リキャスト短縮の組には補足を出さない。
    /// </summary>
    [Fact]
    public void Normal_DamageOverTime_NotesTheTicksAtTheFirstTargetCount()
    {
        const string Note = "3体では、継続ダメージが4回以上入れば逆転(対象が多いほど少ない回数で逆転)";
        Assert.Equal(1, Japanese(Drill, Machinist).Count(l => l == Note));
        Assert.Contains(Note, Japanese(Bioblaster, Machinist));
        Assert.DoesNotContain(Japanese(Drill, Machinist), l => l.Contains("4回以上入る場合", StringComparison.Ordinal));
        Assert.DoesNotContain(Japanese(AutoCrossbow, Machinist), l => l.Contains("継続ダメージ", StringComparison.Ordinal));
        Assert.DoesNotContain(Note, Japanese(Drill, Machinist, TooltipDisplayMode.Detailed));
    }

    [Theory]
    [InlineData(AutoCrossbow, "6+ targets", "recast reduction fully used")]
    [InlineData(Drill, "3+ targets", "all 5 damage-over-time ticks land [tick count: assumed]")]
    public void Normal_English(uint id, string targets, string condition)
    {
        var lines = Format(ResxLocalizer.English, id, Machinist);
        Assert.Contains(lines, l => l.Contains(targets, StringComparison.Ordinal) && l.Contains(condition, StringComparison.Ordinal));
    }

    /// <summary>Lv90 に同期すると、その有効レベルの値で4体になる。</summary>
    [Fact]
    public void Normal_LevelSync() =>
        Assert.Contains("4体以上でブレイズショットより高威力(範囲はすべての敵に命中、リキャスト短縮分を活用時)", Japanese(AutoCrossbow, Machinist, level: 90));

    /// <summary>
    /// 詳細表示は、実戦向けの比較を先にまとめ、直接威力だけの比較を後に見出しで区別して書く。
    /// どの行の対象数も「範囲の側が上回る対象数」で、項目名で意味を示す。式は書かない(開発者表示に書く)。
    /// </summary>
    [Fact]
    public void Detailed_PracticalFirst_ThenDirect()
    {
        var lines = Japanese(BlazingShot, Machinist, TooltipDisplayMode.Detailed).ToList();
        Assert.Equal("6体以上でオートボウガンより低威力(範囲はすべての敵に命中、リキャスト短縮分を活用時)", lines[0]);
        Assert.Equal(
            [
                "実戦向けの比較(範囲はすべての敵に命中)",
                " ・オートボウガンが上回る: 6体以上",
                " ・前提: 追加の技(ダブルチェック・チェックメイト)も全対象に命中し、リキャスト短縮分をすべて活用",
                " ・追加の技が1体だけに命中なら: 3体以上で上回る",
                " ・短縮分を活用しないなら: 2体以上で上回る",
                " ・含めた効果: ハイパーチャージの単体ウェポンスキル威力+20、ダブルチェック・チェックメイトのリキャスト各15秒短縮",
                "直接威力だけの比較(追加の効果を含まない。範囲技はN体すべて、単体技は1体に命中する場合)",
            ],
            lines.Skip(1).Take(7));
        Assert.Contains(lines, l => l.Contains("直接威力で逆転する対象数: 2体以上", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("×(N-1)", StringComparison.Ordinal) && l.Contains("6体以上", StringComparison.Ordinal));

        var drill = Japanese(Drill, Machinist, TooltipDisplayMode.Detailed).ToList();
        var practical = drill.IndexOf("実戦向けの比較(範囲はすべての敵に命中)");
        var direct = drill.FindIndex(l => l.StartsWith("直接威力だけの比較", StringComparison.Ordinal));
        Assert.InRange(practical, 1, direct - 1);
        Assert.Equal("3体以上でバイオブラストより低威力(範囲はすべての敵に命中、継続ダメージ5回がすべて入る場合〔回数は仮定〕)", drill[0]);
        Assert.DoesNotContain(drill, l => l.Contains("バイオブラストが上回る", StringComparison.Ordinal)); // 結論の行と同じ内容なので繰り返さない
        Assert.Contains(drill, l => l.Contains("前提: バイオブラストの継続ダメージ(1回50)が5回すべて入る〔回数は仮定〕", StringComparison.Ordinal));
        foreach (var (targets, ticks) in new[] { ("1〜2体", "5回でも上回らない"), ("3体", "4回以上"), ("4体", "3回以上"), ("5〜6体", "2回以上"), ("7〜13体", "1回以上"), ("14体以上", "不要(直接威力だけで上回る)") })
        {
            Assert.Contains(drill, l => l.StartsWith(" ・" + targets, StringComparison.Ordinal) && l.EndsWith(ticks, StringComparison.Ordinal));
        }

        Assert.Contains(drill, l => l.Contains("直接威力で逆転する対象数: 14体以上", StringComparison.Ordinal));
        Assert.Contains(drill, l => l.Contains("整備は直接攻撃だけに効き", StringComparison.Ordinal));
    }

    /// <summary>実戦向けの比較のない組の詳細表示は、今までどおり(見出しと「逆転する対象数」)。</summary>
    [Fact]
    public void Detailed_OtherPairs_AreUnchanged()
    {
        var lines = Japanese(16458, 19, TooltipDisplayMode.Detailed);
        Assert.DoesNotContain(lines, l => l.StartsWith("実戦向け", StringComparison.Ordinal) || l.StartsWith("直接威力", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("逆転する対象数: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Developer_ShowsFormulasAndUtilization()
    {
        var lines = Japanese(AutoCrossbow, Machinist, TooltipDisplayMode.Developer);
        Assert.Contains(lines, l => l.Contains("実戦向け(mch-overheat、短縮分をすべて活用し、追加の技も全対象に命中): 基準側 314+126N、比べる側 0+180N", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("100% 6体以上、75% 4体以上、50% 3体以上、25% 2体以上、0% 2体以上", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("1次式(mch-overheat): 基準側 240+0N", StringComparison.Ordinal));
        Assert.Contains(Japanese(Bioblaster, Machinist, TooltipDisplayMode.Developer), l => l.Contains("3:4、4:3、5:2", StringComparison.Ordinal));
    }

    [Fact]
    public void Json_HasPractical_OnlyWhenTheRuleHasIt()
    {
        JsonElement Comparison(uint id, string rule) => JsonSerializer
            .SerializeToElement(PerformanceDiagnostic.From(Analyzer().Analyze(id, ComparisonContext.ForLevel(Machinist, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("comparisons").EnumerateArray().Single(c => c.GetProperty("ruleId").GetString() == rule);

        var overheat = Comparison(AutoCrossbow, "mch-overheat");
        var practical = overheat.GetProperty("practical");
        Assert.Equal("recastReduction", practical.GetProperty("kind").GetString());
        Assert.Equal(6, practical.GetProperty("scenarios")[0].GetProperty("linear").GetProperty("higher").GetProperty("from").GetInt32());
        Assert.Equal(20, practical.GetProperty("reduction").GetProperty("stateBonus").GetInt32());
        Assert.Equal(2, overheat.GetProperty("linear").GetProperty("higher").GetProperty("from").GetInt32());

        var dot = Comparison(Drill, "mch-drill-bioblaster").GetProperty("practical").GetProperty("damageOverTime");
        Assert.Equal("assumed", dot.GetProperty("tickBasis").GetString());
        Assert.Equal(4, dot.GetProperty("requirements")[2].GetProperty("ticks").GetInt32());

        var other = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(Analyzer().Analyze(7391, ComparisonContext.ForLevel(32, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("comparisons")[0];
        Assert.False(other.TryGetProperty("practical", out _));
    }
}
