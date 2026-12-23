// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>コンボどうしの比較。1手ずつの比較は <see cref="JobComparisonTests"/>。</summary>
public partial class ComboTests
{
    private static readonly Dictionary<uint, (ActionFacts Facts, string NameJa)> Source = JsonDocument
        .Parse(DescriptionData.Read("comparison_samples_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!, NameJa: e.GetProperty("nameJa").GetString()!))
        .ToDictionary(x => x.Facts.Id);

    private static readonly ComboRuleSet Rules = ComboRuleSet.LoadEmbedded();

    private sealed class Catalog(Func<ActionFacts, ActionFacts>? change = null) : IActionCatalog
    {
        public ActionFacts? Find(uint actionId) => Source.TryGetValue(actionId, out var s) ? change?.Invoke(s.Facts) ?? s.Facts : null;
    }

    private static PerformanceAnalyzer Analyzer(Func<ActionFacts, ActionFacts>? change = null)
    {
        var potencies = new PotencyRepository(new Catalog(change));
        var areas = new AreaResolver(CorrectionSet.LoadEmbedded());
        var sustained = new SustainedResolver(SustainedEffectSet.LoadEmbedded());
        return new(
            potencies, new ComparisonEngine(ComparisonRuleSet.LoadEmbedded(), potencies, areas, null, new ComboEngine(ComboRuleSet.LoadEmbedded(), potencies, areas, sustained)), sustained, new HealEstimator(HealModelSet.LoadEmbedded()),
            new ComboEngine(Rules, potencies, areas, sustained));
    }

    private static ComboResult Evaluate(string ruleId, int level = 100, Func<ActionFacts, ActionFacts>? change = null, Func<ComparisonContext, ComparisonContext>? with = null)
    {
        var rule = Rules.Rules.Single(r => r.Id == ruleId);
        var context = ComparisonContext.ForLevel(rule.Job, level);
        return new ComboEngine(
                Rules, new PotencyRepository(new Catalog(change)), new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()))
            .Evaluate(rule, with?.Invoke(context) ?? context);
    }

    private static IReadOnlyList<string> ComboLines(
        uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Normal, int level = 100, ResxLocalizer? loc = null, Func<uint, int?>? recast = null) =>
        [
            .. new ComboTooltipFormatter(loc ?? ResxLocalizer.Japanese, x => loc == ResxLocalizer.English ? Source[x].Facts.EnglishName : Source[x].NameJa).Format(
                mode, Analyzer().Analyze(id, ComparisonContext.ForLevel(job, level) with { CurrentRecastMs = recast ?? (_ => null) })!.Combos)
                .Select(l => TooltipRow.ToPlain(l, (loc ?? ResxLocalizer.Japanese).Get(TooltipAligner.KeyBullet))),
        ];

    private static ActionFacts Replace(ActionFacts f, uint id, string from, string to)
    {
        if (f.Id != id)
        {
            return f;
        }

        Assert.Contains(from, f.EnglishDescription, StringComparison.Ordinal);
        return DescriptionData.Replace(f, from, to);
    }

    // ---- ルール ----
    [Fact]
    public void Rules_AreValid()
    {
        Assert.Empty(Rules.Issues);
        Assert.Equal(20, Rules.Rules.Count);
        Assert.Equal(14, Rules.Rules.Select(r => r.Job).Distinct().Count());
    }

    /// <summary>範囲の手順を使えるレベルから100まで、すべて計算でき、単体の手順は対象数で変わらない。</summary>
    [Fact]
    public void EveryRule_IsDetermined_AtEveryLevel()
    {
        Assert.All(Rules.Rules, rule =>
        {
            Assert.False(Evaluate(rule.Id, rule.MinLevel - 1).IsDetermined);
            foreach (var level in Enumerable.Range(rule.MinLevel, 100 - rule.MinLevel + 1))
            {
                var r = Evaluate(rule.Id, level);
                Assert.True(r.IsDetermined, $"{rule.Id} Lv{level}");
                Assert.False(r.TimingUnknown);
                Assert.All(r.Pairs, p => Assert.Equal(p.Single.Total(1), p.Single.Total(8)));
                Assert.All(r.Pairs, p => Assert.NotNull(p.PerGcd.FirstHigher));
            }
        });
    }

    [Theory]
    [InlineData("""{"schemaVersion":2,"resources":[],"effects":[],"rules":[]}""")]
    [InlineData("""{"schemaVersion":1,"resources":[],"effects":[],"rules":[],"unknown":1}""")]
    [InlineData("{")]
    public void Parse_RejectsUnknownFormats(string json)
    {
        var set = ComboRuleSet.Parse(json);
        Assert.Empty(set.Rules);
        Assert.Single(set.Issues);
    }

    [Fact]
    public void Parse_DropsOnlyTheInvalidRule()
    {
        const string route = """[{"segments":[{"steps":[{"series":[9]}]}]}]""";
        var set = ComboRuleSet.Parse($$"""
            {"schemaVersion":1,"resources":[],"effects":[],"rules":[
              {"id":"ok","job":19,"kind":"basic","minLevel":1,"single":{{route}},"area":{{route}},"evidence":"x"},
              {"id":"twoAreas","job":19,"kind":"basic","minLevel":1,"single":{{route}},"area":[{"segments":[{"steps":[{"series":[9]}]}]},{"segments":[{"steps":[{"series":[9]}]}]}],"evidence":"x"},
              {"id":"noEvidence","job":19,"kind":"basic","minLevel":1,"single":{{route}},"area":{{route}},"evidence":""}]}
            """);

        Assert.Equal("ok", Assert.Single(set.Rules).Id);
        Assert.Equal(2, set.Issues.Count);
    }

    // ---- 平均威力と対象数 ----
    [Theory]
    [InlineData("pld-basic", 1010, 3, 340, 2, 2)]
    [InlineData("war-basic", 1080, 3, 250, 2, 3)]
    [InlineData("mch-basic", 960, 3, 130, 1, 3)]
    [InlineData("rpr-basic", 1520, 3, 320, 2, 4)]
    [InlineData("nin-basic", 3540, 9, 220, 2, 4)]
    [InlineData("mnk-forms", 7780, 18, 410, 3, 4)]
    [InlineData("sam-basic", 2400, 8, 440, 4, 3)]
    [InlineData("sam-sen", 3760, 10, 1040, 6, 3)]
    [InlineData("pld-granted", 3010, 7, 590, 3, 3)]
    [InlineData("drk-delirium-chain", 2160, 3, 900, 3, 3)]
    public void Level100_ComparesAveragesOfDifferentLengths(string rule, int single, int singleGcds, int area, int areaGcds, int firstHigher)
    {
        var r = Evaluate(rule);
        var pair = r.Pairs[0];

        Assert.Equal((single, singleGcds), (pair.Single.Total(1), pair.Single.GcdCount));
        Assert.Equal((area, areaGcds), (r.Area!.Total(1), r.Area.GcdCount));
        Assert.Equal(firstHigher, pair.PerGcd.FirstHigher);
        Assert.Empty(pair.PerGcd.EqualTargets);
    }

    /// <summary>同威力の対象数と、厳密に上回る対象数を分ける。220×1 と 660/3 は等しい。</summary>
    [Theory]
    [InlineData("mch-basic", 59, 2, 3)]
    [InlineData("rdm-dualcast", 74, 2, 3)]
    public void EqualAverages_AreNotHigher(string rule, int level, int equal, int firstHigher)
    {
        var table = Evaluate(rule, level).Pairs[0].PerGcd;

        Assert.Equal([equal], table.EqualTargets);
        Assert.Equal(firstHigher, table.FirstHigher);
    }

    [Fact]
    public void EqualAverage_IsWrittenSeparately() => Assert.Contains(
        "範囲コンボ：2体で単体コンボと同威力、3体以上で高威力（範囲はすべての敵に命中時・平均威力/GCD）", ComboLines(2870, 31, level: 59));

    /// <summary>割り切れない平均を、丸めずに比べる。</summary>
    [Theory]
    [InlineData(1000, 3, 2000, 6, ComparisonOutcome.Equal)]
    [InlineData(1010, 3, 336.67, 1, ComparisonOutcome.Higher)]
    [InlineData(1010, 3, 336.66, 1, ComparisonOutcome.Lower)]
    [InlineData(1, 3, 2, 6, ComparisonOutcome.Equal)]
    public void Outcome_UsesUnroundedValues(int single, int singleGcds, double area, int areaGcds, ComparisonOutcome expected) =>
        Assert.Equal(expected, new ComboRow(1, single, singleGcds, (decimal)area, areaGcds).Outcome);

    // ---- レベルシンク ----
    /// <summary>レベルで、段数、威力、使うアクションが変わる。</summary>
    [Theory]
    [InlineData(25, 2, 1, 2)]
    [InlineData(26, 3, 1, 3)]
    [InlineData(40, 3, 2, 2)]
    public void LevelSync_ShortensTheCombo(int level, int singleGcds, int areaGcds, int firstHigher)
    {
        var r = Evaluate("pld-basic", level);

        Assert.Equal((singleGcds, areaGcds, firstHigher), (r.Pairs[0].Single.GcdCount, r.Area!.GcdCount, r.Pairs[0].PerGcd.FirstHigher));
    }

    [Theory]
    [InlineData(59, 21u, 330)]
    [InlineData(60, 3539u, 360)]
    [InlineData(93, 3539u, 400)]
    [InlineData(94, 3539u, 460)]
    public void LevelSync_UsesTheActionAndPotencyOfTheLevel(int level, uint finisher, int potency)
    {
        var last = Evaluate("pld-basic", level).Pairs[0].Single.Steps.Last();

        Assert.Equal((finisher, potency), (last.ActionId, last.Component.Value));
    }

    /// <summary>3段目のクエストが未完了なら、そこまでのコンボで比べる。</summary>
    [Fact]
    public void LockedStep_EndsTheCombo()
    {
        var r = Evaluate("pld-basic", change: f => f.Id is 21 or 3539 ? f with { UnlockLink = 1 } : f, with: c => c with { IsUnlocked = _ => false });

        Assert.Equal(2, r.Pairs[0].Single.GcdCount);
    }

    /// <summary>風纏を使えるようになるレベルから、3回のコンボで1周になる。</summary>
    [Theory]
    [InlineData(53, 3, 720)]
    [InlineData(54, 9, 2380)]
    public void Ninja_CycleStartsWithArmorCrush(int level, int gcds, int total)
    {
        var single = Evaluate("nin-basic", level).Pairs[0].Single;

        Assert.Equal((gcds, total), (single.GcdCount, single.Total(1)));
    }

    // ---- 条件付きの威力 ----
    [Fact]
    public void AdditiveBonus_IsReadFromTheDescription()
    {
        var steps = Evaluate("nin-basic").Pairs[0].Single.Steps.Where(s => s.ActionId == 2255).ToList();

        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.Equal((500, 560, 100, "Kazematoi"), (s.Component.Value, s.Positional!.Value, s.Bonus, s.State)));
    }

    /// <summary>満たしているか分からない条件で威力が変わるなら、計算しない。</summary>
    [Fact]
    public void UnknownBonusCondition_IsIndeterminate()
    {
        var r = Evaluate("nin-basic", change: f => Replace(f, 2255, "Kazematoi", "Something Else"));

        Assert.False(r.IsDetermined);
        Assert.Equal(ComparisonReason.UnsupportedEffect, Assert.Single(r.Reasons).Reason);
    }

    [Fact]
    public void Monk_UsesFuryPotencies_AndTheirPositionals()
    {
        var steps = Evaluate("mnk-forms").Pairs[0].Single.Steps.ToList();

        Assert.Equal(3, steps.Count(s => s is { ActionId: 36945, Component.Value: 460, Source: ComboValueSource.State }));
        Assert.Equal(4, steps.Count(s => s is { ActionId: 36947, Component.Value: 460, Positional.Value: 520 }));
        Assert.Equal(2, steps.Count(s => s is { ActionId: 66, Component.Value: 360, Positional.Value: 420 }));
    }

    /// <summary>方向指定は別の値として扱い、結論が変わるときだけ1行に添える。</summary>
    [Fact]
    public void Positional_IsAVariant()
    {
        var pair = Evaluate("vpr-basic").Pairs[0];
        Assert.Equal((2, 3), (pair.PerGcd.FirstHigher, pair.Positional!.FirstHigher));
        Assert.Equal(["範囲コンボ：2体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD、方向指定がすべて成功すると3体以上）"], ComboLines(34606, 41));

        Assert.NotNull(Evaluate("nin-basic").Pairs[0].Positional);
        Assert.DoesNotContain(ComboLines(2240, 30), l => l.Contains("方向指定", StringComparison.Ordinal));
        Assert.Null(Evaluate("war-basic").Pairs[0].Positional);
    }

    /// <summary>範囲攻撃に減衰があれば、2体目以降に反映する。</summary>
    [Fact]
    public void Falloff_IsApplied()
    {
        var r = Evaluate("mch-basic", change: f => f.Id == 25786
            ? f with { EnglishDescription = "Hits an area with a potency of 200 for the first foe, and 50% less for all remaining enemies." }
            : f);

        Assert.Equal((200m, 300m, 400m), (r.Area!.Total(1), r.Area.Total(2), r.Area.Total(3)));
        Assert.Equal(3, r.Pairs[0].PerGcd.FirstHigher);
    }

    // ---- GCD 間隔 ----
    [Fact]
    public void DifferentIntervals_CompareOverTimeToo()
    {
        var pair = Evaluate("rdm-sword").Pairs[0];

        Assert.Equal((5200, 4500), (pair.Single.TotalMs, Evaluate("rdm-sword").Area!.TotalMs));
        Assert.Equal((4, 3), (pair.PerGcd.FirstHigher, pair.PerTime!.FirstHigher));

        Assert.Equal(
            ["範囲連続技：3体以上で単体連続技より高威力（範囲はすべての敵に命中時・時間あたり）", "平均威力/GCDでは4体以上、後に続く共通の技は計算外"], ComboLines(7527, 35));
        Assert.Equal(
            [
                "", "連続技：3体以上で範囲優位（時間あたり）", " ・単体: 1280  ÷ 3GCD  = 426.67（平均1.73秒間隔）", " ・範囲: 420  ÷ 3GCD  = 140/体（平均1.5秒間隔）",
                " ・3体時: 範囲280 対 単体246.15（/秒）", "平均威力/GCDでは4体以上", "後に続く共通の技は計算外",
            ],
            ComboLines(7527, 35, TooltipDisplayMode.Detailed).Take(7));
    }

    /// <summary>長さの違うコンボでも、GCD の間隔が同じなら時間あたりの結論は同じ。</summary>
    [Fact]
    public void SameInterval_NeedsNoTimeTable()
    {
        Assert.Null(Evaluate("war-basic").Pairs[0].PerTime);
        Assert.Null(Evaluate("war-basic", with: c => c with { CurrentRecastMs = _ => 2190 }).Pairs[0].PerTime);
    }

    /// <summary>スペルスピードなどで一部の間隔だけ違えば、現在の値で時間あたりも求める。</summary>
    [Fact]
    public void CurrentRecast_IsUsed_OnlyWhenEveryStepIsKnown()
    {
        var mixed = Evaluate("pld-granted", with: c => c with { CurrentRecastMs = id => id is 7384 or 16458 ? 2500 : 2400 });
        Assert.Equal((16900, 7300), (mixed.Pairs[0].Single.TotalMs, mixed.Area!.TotalMs));
        Assert.True(mixed.Pairs[0].PerTime!.SameConclusion(mixed.Pairs[0].PerGcd));

        var partial = Evaluate("pld-granted", with: c => c with { CurrentRecastMs = id => id == 9 ? 2400 : null });
        Assert.Equal(17500, partial.Pairs[0].Single.TotalMs);
    }

    /// <summary>
    /// 固有のリキャスト(壱の蛇【強砕】の40秒、2チャージ)を持ち GCD も消費する技は、2つ目のリキャストグループで GCD の消費を判定し、
    /// 所要時間には固有のリキャストではなく GCD の基礎の間隔(2.5秒とみなす)を使う。
    /// </summary>
    [Fact]
    public void OwnRecast_IsNotAddedToTheComboTime()
    {
        var r = Evaluate("vpr-vicewinder-chain");
        Assert.Equal((8500, 8500), (r.Pairs[0].Single.TotalMs, r.Area!.TotalMs));
        Assert.False(r.TimingUnknown);
        var first = r.Pairs[0].Single.Segments[0].Steps[0];
        Assert.Equal((34620u, 25, 400), (first.ActionId, first.Recast100ms, first.OwnRecast100ms!.Value));

        // ゲームから読める値は固有のリキャスト(40秒)なので、所要時間に使わない。ほかの手順の値とも混ぜず、シートの値にそろえる。
        var current = Evaluate("vpr-vicewinder-chain", with: c => c with { CurrentRecastMs = id => id is 34620 or 34623 ? 40000 : 2400 });
        Assert.Equal(8500, current.Pairs[0].Single.TotalMs);
        Assert.Null(current.Pairs[0].Single.Segments[0].Steps[0].CurrentRecastMs);
    }

    /// <summary>GCD を消費しない技を含むと所要時間が決まらない。同じ並びの手順どうしだけを比べる。</summary>
    [Fact]
    public void UnknownInterval_IsComparableOnlyBetweenIdenticalSequences()
    {
        var unknown = Evaluate("vpr-vicewinder-chain", change: f => f.Id == 34620 ? f with { AdditionalCooldownGroup = 0 } : f);
        Assert.Null(unknown.Pairs[0].Single.TotalMs);
        Assert.True(unknown.TimingUnknown);

        var both = Evaluate("vpr-vicewinder-chain", change: f => f.Id is 34620 or 34623 ? f with { AdditionalCooldownGroup = 0 } : f);
        Assert.Null(both.Area!.TotalMs);
        Assert.False(both.TimingUnknown);
    }

    // ---- ゲージ、バフ、継続ダメージ ----
    [Fact]
    public void Gauge_IsSummedPerRoute()
    {
        var r = Evaluate("war-basic");

        Assert.Equal([new ResourceGain("beast", 30)], r.Pairs[0].Single.Resources);
        Assert.Equal([new ResourceGain("beast", 20)], r.Pairs[1].Single.Resources);
        Assert.Equal([new ResourceGain("beast", 20)], r.Area!.Resources);
        Assert.Empty(Evaluate("war-basic", 30).Pairs[0].Single.Resources);
        Assert.Equal(75, Assert.Single(Evaluate("nin-basic").Pairs[0].Single.Resources).Amount);
    }

    /// <summary>「both Black Mana and White Mana」は両方に数える。量の記載がないMPは、0 ではなく不明。</summary>
    [Fact]
    public void Resources_HandleSharedLines_AndUnknownAmounts()
    {
        Assert.Equal([new("blackMana", 10), new("whiteMana", 10)], Evaluate("rdm-dualcast").Pairs[0].Single.Resources);
        Assert.Contains(new ResourceGain("mp", null), Evaluate("pld-basic").Area!.Resources);
    }

    [Fact]
    public void Buff_KeepsItsConditions()
    {
        var r = Evaluate("war-basic");

        Assert.Empty(r.Pairs[0].Single.Effects);
        Assert.Equal(new EffectGrant("surgingTempest", ComboEffectKind.Buff, 45, 30, null, 60, true), Assert.Single(r.Pairs[1].Single.Effects));
        Assert.Equal(50, Evaluate("dnc-basic").Area!.Effects[0].ChancePercent);
        Assert.Equal(40, Evaluate("sam-basic").Pairs[0].Single.Effects.Single(e => e.Id == "fugetsu").DurationSeconds);
    }

    [Fact]
    public void DamageOverTime_IsNotInTheTotal()
    {
        var single = Evaluate("drg-basic").Pairs[1].Single;
        var dot = Assert.Single(single.DamageOverTime);

        Assert.Equal(1680, single.Total(1));
        Assert.Equal((25772u, 45, 24, 360m), (dot.ActionId, dot.Component.Value, dot.Component.DurationSeconds, dot.Total!.Maximum));
        Assert.Contains(ComboLines(25772, 22, TooltipDisplayMode.Detailed), l => l.Contains("継続ダメージ(計算外): 桜華繚乱 45/回(24秒、最後まで続けば合計360、コンボ成立時)", StringComparison.Ordinal));
    }

    // ---- 表示 ----
    [Theory]
    [InlineData(31u, 21)]
    [InlineData(16462u, 21)]
    [InlineData(25786u, 31)]
    public void Normal_IsOneShortLine(uint id, int job) =>
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD）"], ComboLines(id, job));

    /// <summary>分岐の片方にしかない技では、その分岐だけを出す。</summary>
    [Fact]
    public void Branches_AreNarrowed_ToTheDisplayedAction()
    {
        Assert.Equal(2, Combos(31, 21).Single().Pairs.Count);
        Assert.Equal(45u, Assert.Single(Combos(45, 21).Single().Pairs).Single.Steps.Last().ActionId);

        static IReadOnlyList<ComboResult> Combos(uint id, int job) => Analyzer().Analyze(id, ComparisonContext.ForLevel(job, 100))!.Combos;
    }

    [Fact]
    public void Branches_WithDifferentConclusions_AreMentioned()
    {
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD、分岐によっては2体以上）"], ComboLines(86, 22, level: 45));
        Assert.Equal(["範囲コンボ：2体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD）"], ComboLines(87, 22, level: 45));
    }

    /// <summary>アップグレード前の技には出さない。状態で変化する前の技(トゥルースラスト)には出す。</summary>
    [Fact]
    public void ReplacedActions_AreHidden()
    {
        Assert.Empty(ComboLines(21, 19));
        Assert.Single(ComboLines(21, 19, level: 59));
        Assert.Single(ComboLines(75, 22));
    }

    [Fact]
    public void NotYetLearned_IsHiddenInNormalMode()
    {
        Assert.Empty(ComboLines(9, 19, level: 5));
        Assert.Contains("計算できない", Assert.Single(ComboLines(9, 19, TooltipDisplayMode.Detailed, 5), l => l.StartsWith("範囲コンボとの比較", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void Developer_KeepsStepsTablesAndConditions()
    {
        var lines = ComboLines(31, 21, TooltipDisplayMode.Developer);

        Assert.Contains("単体コンボ[シュトルムヴィント]: ヘヴィスウィング 240→メイム 340→シュトルムヴィント 500 ＝ 合計1080、3GCD、平均360/GCD", lines);
        Assert.Contains("範囲コンボ: オーバーパワー 110→ミスリルテンペスト 140 ＝ 合計250、2GCD、平均125/GCD", lines);
        Assert.Single(lines, l => l.StartsWith("対象数ごとの平均威力/GCD(範囲対単体): 1体 125対360(下回る)、2体 250対360(下回る)、3体 375対360(上回る)", StringComparison.Ordinal));
        Assert.Contains("範囲コンボで得られるもの: インナービースト +20(10/GCD)、戦嵐[ミスリルテンペスト: コンボ成立時、30秒、効果中は延長・最大60秒]", lines);
        Assert.Contains(lines, l => l.StartsWith("仮定と、計算に含めないもの: 有効レベル100", StringComparison.Ordinal));
        Assert.Contains(ComboLines(2255, 30, TooltipDisplayMode.Developer), l => l.Contains("旋風刃 500(強化時))×2回", StringComparison.Ordinal));
    }

    /// <summary>詳細表示は結論、平均の式、境界だけ。追加効果と注記は、比較が2件あっても1度だけ書く。</summary>
    [Fact]
    public void Detailed_IsShort_AndSharesTheNotes()
    {
        var lines = ComboLines(9, 19, TooltipDisplayMode.Detailed);

        Assert.Equal(
            [
                "", "基本コンボ：2体以上で範囲優位", " ・単体: 1010  ÷ 3GCD  = 336.67", " ・範囲: 340  ÷ 2GCD  = 170/体", " ・2体時: 範囲340 対 単体336.67",
                "", "派生技込み：3体以上で範囲優位", " ・単体: 3010  ÷ 7GCD  = 430", " ・範囲: 590  ÷ 3GCD  = 196.67/体", " ・3体時: 範囲590 対 単体430",
                "",
            ],
            lines.Take(11));
        Assert.Equal(
            [
                "追加効果",
                " ・単体: ＭＰ回復、ロイエ実行可(30秒)、神聖魔法効果アップ(30秒)",
                " ・範囲: ＭＰ回復、神聖魔法効果アップ(30秒)",
                "回復: ホーリースピリット 回復力400、ホーリーサークル 回復力400",
                "Lv100の直接威力による比較(敵N体のうち、範囲コンボはN体すべて、単体コンボは1体に命中する場合)。バフなどの効果は計算外で、スキル回し全体の最適解ではない。",
            ],
            lines.Skip(11));
    }

    /// <summary>派生技込みの比較では、基本コンボと同じ追加効果を繰り返さない。</summary>
    [Fact]
    public void Detailed_AddsOnlyTheExtraGains_OfTheExtendedCombo()
    {
        var lines = ComboLines(36963, 34, TooltipDisplayMode.Detailed);

        // 追加効果は「追加効果」の見出しにまとめ、側ごとに1行。
        var gains = lines.SkipWhile(l => l != "追加効果").Skip(1).TakeWhile(l => l.StartsWith(" ・", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, gains.Count);
        Assert.Contains(gains, l => l.StartsWith(" ・単体: 剣気 +60(7.5/GCD)", StringComparison.Ordinal));
        Assert.Contains(" ・単体・派生技で増える分: 剣圧 +1(0.1/GCD)", gains);
        Assert.Contains(" ・範囲・派生技で増える分: 剣圧 +1(0.17/GCD)", gains);
    }

    /// <summary>方向指定は結論が変わるときだけ書く。同威力の対象数は、境界の行にも出す。</summary>
    [Fact]
    public void Detailed_ShowsPositionalsAndEqualRows_OnlyWhereTheyMatter()
    {
        Assert.Contains("方向指定がすべて成功: 単体366.67、3体以上で範囲優位", ComboLines(34606, 41, TooltipDisplayMode.Detailed));
        Assert.DoesNotContain(ComboLines(75, 22, TooltipDisplayMode.Detailed), l => l.Contains("方向指定", StringComparison.Ordinal));

        var equal = ComboLines(2870, 31, TooltipDisplayMode.Detailed, 54);
        Assert.Equal("基本コンボ：2体で同威力、3体以上で範囲優位", equal[1]);
        Assert.Equal(2, equal.Count(l => l.Contains("体時: ", StringComparison.Ordinal)));
    }

    /// <summary>結論の違う分岐は見出しで知らせ、境界も分岐ごとに書く。同じ分岐はまとめる。</summary>
    [Fact]
    public void Detailed_MergesOnlyEqualBranches()
    {
        var different = ComboLines(86, 22, TooltipDisplayMode.Detailed, 45);
        Assert.Contains("（分岐によっては2体以上）", different[1], StringComparison.Ordinal);
        Assert.Equal(2, different.Count(l => l.Contains("体時[", StringComparison.Ordinal)));

        var same = ComboLines(31, 21, TooltipDisplayMode.Detailed);
        Assert.Single(same, " ・単体: 1080  ÷ 3GCD  = 360");
        Assert.Contains(" ・単体[シュトルムヴィント]: インナービースト +30(10/GCD)", same);
    }

    /// <summary>1手ずつの比較とは別の行として、両方を出す。</summary>
    [Fact]
    public void Combos_AreSeparateFromPairs()
    {
        var info = Analyzer().Analyze(36928, ComparisonContext.ForLevel(32, 100))!;
        Assert.Single(info.Comparisons);
        Assert.Single(info.Combos);

        var lines = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, id => Source[id].NameJa).Format(TooltipDisplayMode.Normal, 36928, info);
        Assert.Equal(2, lines.Count);
        Assert.Equal("範囲連続技：3体以上で単体連続技より高威力（範囲はすべての敵に命中時・平均威力/GCD）", lines[1]);
    }

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(ComboTooltipFormatter.RequiredKeys, key => Assert.NotEmpty(loc.Get(key)));
    }

    /// <summary>全ルールを全モードで整形する。英語の表示には日本語を混ぜない。</summary>
    [Fact]
    public void EveryRule_FormatsInBothLanguages()
    {
        foreach (var rule in Rules.Rules)
        {
            var id = rule.Single[^1].Segments[0].Steps[0].Series[^1];
            foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
            {
                Assert.All(ComboLines(id, rule.Job, mode), l => Assert.DoesNotContain("{", l, StringComparison.Ordinal));
                Assert.All(ComboLines(id, rule.Job, mode, loc: ResxLocalizer.English), l => Assert.DoesNotMatch(@"[\u3000-\u30ff\u4e00-\u9fff\uff00-\uffef]", l));
            }
        }
    }

    [Fact]
    public void Diagnostic_HoldsUnroundedInputs()
    {
        var info = Analyzer().Analyze(7527, ComparisonContext.ForLevel(35, 100))!;
        var json = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions).GetProperty("combos")[0];

        Assert.Equal("rdm-sword", json.GetProperty("ruleId").GetString());
        var perTime = json.GetProperty("singles")[0].GetProperty("perTime");
        Assert.Equal(3, perTime.GetProperty("firstHigher").GetInt32());
        Assert.Equal(5200, perTime.GetProperty("rows")[0].GetProperty("singleDivisor").GetInt32());
    }
}
