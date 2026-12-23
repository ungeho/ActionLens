// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 通常の範囲攻撃を 1.00 とした相対威力(機工士)。期待値は現在の収録データ(2026.11.25)による。
/// 実装はゲームデータから計算するので、テストでも説明文の値から求めた合計と照合する。
/// </summary>
public partial class JobComparisonTests
{
    // 機工士(Machinist)、オートボウガン・バイオブラスト・ガウスラウンド・リコシェット・ダブルチェック・チェックメイトの定数は JobComparisonTests.Practical.cs にある。
    private const uint SpreadShot = 2870, Scattergun = 25786, Flamethrower = 7418, ChainSaw = 25788, Excavator = 36981, FullMetalField = 36982;

    private static readonly RelativeRuleSet RelativeRules = RelativeRuleSet.LoadEmbedded();

    private static RelativePotencyEngine RelativeEngine(Func<ActionFacts, ActionFacts>? change = null, RelativeRuleSet? rules = null)
    {
        var potencies = new PotencyRepository(new Catalog { Change = change ?? (f => f) });
        var (areas, sustained) = (new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()));
        return new(rules ?? RelativeRules, potencies, areas, sustained, new ComboEngine(ComboRuleSet.LoadEmbedded(), potencies, areas, sustained));
    }

    private static RelativePotencyResult Relative(uint id, int level = 100, Func<ActionFacts, ActionFacts>? change = null, Func<uint, int?>? recast = null) =>
        Assert.Single(RelativeEngine(change).Compare(id, ComparisonContext.ForLevel(Machinist, level) with { CurrentRecastMs = recast ?? (_ => null) }));

    private static string Ratio(RelativePotencyResult r, int targets, int scenario = 0) => RelativePotencyTooltipFormatter.Ratio(r.Scenarios[scenario].RatioAt(targets));

    private static decimal Total(uint id, int targets, int level = 100) =>
        PotencyCalculator.Total(new PotencyRepository(new Catalog()).Get(id, Machinist, level)!.FindPrimary(PotencyKind.Damage)!, targets, true);

    // ---- ルール ----
    [Fact]
    public void RelativeRules_AreValid()
    {
        Assert.Empty(RelativeRules.Issues);
        var rule = Assert.Single(RelativeRules.Rules, r => r.Jobs.Contains(Machinist));
        Assert.Equal("mch-area", rule.Id);
        Assert.Equal([SpreadShot, Scattergun], rule.Baseline.Series);
        Assert.Equal(RelativeBaselineKind.Action, rule.Baseline.Kind);
    }

    [Theory]
    [InlineData("""{"kind":"combo","combo":"x"}""", "基準のコンボのルールがない")]
    [InlineData("""{"kind":"combo","combo":"war-basic"}""", "基準のコンボのジョブが違う")]
    [InlineData("""{"kind":"combo","combo":"mch-basic","series":[2870]}""", "基準がコンボのときは、技の系列を指定しない")]
    [InlineData("""{"series":[2870],"combo":"mch-basic"}""", "基準が技のときは、コンボを指定しない")]
    [InlineData("""{"series":[2870]}""", null)]
    [InlineData("""{"series":[]}""", "基準の技の系列がない")]
    [InlineData("""{"series":[16497]}""", "基準の技を比べる技に含めている")]
    public void RelativeRules_Validation(string baseline, string? issue)
    {
        var set = RelativeRuleSet.Parse($$"""{"schemaVersion":1,"rules":[{"id":"x","jobs":[31],"baseline":{{baseline}},"actions":[{"series":[16497]}],"evidence":"e"}]}""");
        if (issue == null)
        {
            Assert.Empty(set.Issues);
        }
        else
        {
            Assert.Contains(set.Issues, i => i.Contains(issue, StringComparison.Ordinal));
        }

        Assert.Contains(RelativeRuleSet.Parse("""{"schemaVersion":1,"rules":[{"id":"x","jobs":[31],"baseline":{"series":[2870]},"actions":[{"series":[16497]}],"evidence":""}]}""").Issues,
            i => i.Contains("根拠", StringComparison.Ordinal));
    }

    // ---- Lv100 の期待値 ----
    /// <summary>回転のこぎり: (660 + 495×(N-1)) ÷ (130×N)。3体 4.23倍、5体 4.06倍。値は説明文から求めた合計の比と一致する。</summary>
    [Fact]
    public void ChainSaw_Lv100()
    {
        var r = Relative(ChainSaw);
        Assert.Equal(Scattergun, r.BaselineActionId);
        Assert.Equal((RelativeTimeBasis.SameGcd, RelativeTimeSource.SameGroupAssumed), (r.Basis, r.TimeSource));
        Assert.Equal(("4.23", "4.06"), (Ratio(r, 3), Ratio(r, 5)));
        Assert.Equal(Total(ChainSaw, 3) / Total(Scattergun, 3), r.Scenarios[0].RatioAt(3));
        Assert.Equal(1650m / 390m, r.Scenarios[0].RatioAt(3));
        Assert.False(r.Scenarios[0].IsConstant);
        Assert.Equal([RelativeConstraint.GcdAssumedSame], r.Constraints);
        Assert.Equal(600, r.OwnRecast100ms);
    }

    /// <summary>バイオブラスト: 着弾のみ 50÷130 = 0.38倍、継続ダメージ5回の完走時 300÷130 = 2.31倍。継続時間は行動時間に含めない(1GCD)。</summary>
    [Fact]
    public void Bioblaster_Lv100()
    {
        var r = Relative(Bioblaster);
        Assert.Equal([RelativeScenarioKind.ImpactOnly, RelativeScenarioKind.FullDuration], r.Scenarios.Select(s => s.Kind));
        Assert.Equal(("0.38", "2.31"), (Ratio(r, 3, 0), Ratio(r, 3, 1)));
        Assert.All(r.Scenarios, s => Assert.True(s.IsConstant));
        Assert.Equal((50m, 5), (r.Scenarios[1].PerTick!.Value, r.Scenarios[1].Ticks!.Value));
        Assert.Equal(1m, r.BaselineUses);
        Assert.Contains(RelativeConstraint.DamageOverTimeNotActionTime, r.Constraints);
        Assert.Contains(RelativeConstraint.TicksAssumed, r.Constraints);
    }

    /// <summary>
    /// フレイムスロアー: 構え続ける10秒(説明文)に、スキャッターガン(2.5秒)を4回使える。
    /// 回数は未実測なので両方を求める。10回(時間から推定)は 120×10÷(130×4) = 2.31倍、11回(公開資料)は 2.54倍。
    /// </summary>
    [Fact]
    public void Flamethrower_Lv100()
    {
        var r = Relative(Flamethrower);
        Assert.Equal(RelativeTimeBasis.Channel, r.Basis);
        Assert.Equal((10m, 2.5m, 4m), (r.ActionSeconds!.Value, r.BaselineGcdSeconds!.Value, r.BaselineUses));
        Assert.Equal(
            [(RelativeScenarioKind.ChannelFull, 10, ValueBasis.Assumed), (RelativeScenarioKind.ChannelFull, 11, ValueBasis.PublicSource)],
            r.Scenarios.Select(s => (s.Kind, s.Ticks!.Value, s.TickBasis!.Value)));
        Assert.Equal(("2.31", "2.54"), (Ratio(r, 3, 0), Ratio(r, 3, 1)));
        Assert.All(r.Scenarios, s => Assert.True(s.IsConstant));
        Assert.Equal(ValueBasis.PublicSource, r.Ticks!.Basis);
        Assert.Equal([RelativeConstraint.ChannelInterruptible, RelativeConstraint.ChannelBlocksAbilities, RelativeConstraint.TicksUnmeasured], r.Constraints);
    }

    /// <summary>そのほかの範囲攻撃。エクスカベーターは回転のこぎりと同じ値、フルメタルバーストは減衰あり、ダブルチェックとチェックメイトはアビリティの換算。</summary>
    [Theory]
    [InlineData(Excavator, RelativeTimeBasis.SameGcd, "4.23", "4.06")]
    [InlineData(FullMetalField, RelativeTimeBasis.SameGcd, "5.77", "5.54")]
    [InlineData(DoubleCheck, RelativeTimeBasis.OffGcd, "1.11", "1.05")]
    [InlineData(Checkmate, RelativeTimeBasis.OffGcd, "1.11", "1.05")]
    public void OtherAreaAttacks_Lv100(uint id, RelativeTimeBasis basis, string three, string five)
    {
        var r = Relative(id);
        Assert.Equal(basis, r.Basis);
        Assert.Equal((three, five), (Ratio(r, 3), Ratio(r, 5)));
        Assert.Equal(Total(id, 5) / Total(Scattergun, 5), r.Scenarios[0].RatioAt(5));
        Assert.Equal(basis == RelativeTimeBasis.OffGcd ? RelativeTimeSource.None : RelativeTimeSource.Sheet, r.TimeSource);
    }

    /// <summary>
    /// オートボウガン: 説明文は固有のリキャストタイマーを他のウェポンスキルにも適用すると書くが、時間は書かない(シートは2.5秒)。
    /// 時間あたりは推測せず、1回あたり 180÷130 = 1.38倍だけを示す。
    /// </summary>
    [Fact]
    public void AutoCrossbow_IntervalUnknown_PerUseOnly()
    {
        var r = Relative(AutoCrossbow);
        Assert.Equal(RelativeTimeBasis.PerUseOnly, r.Basis);
        Assert.Equal("1.38", Ratio(r, 3));
        Assert.Equal([RelativeConstraint.GcdIntervalUnknown], r.Constraints);
        Assert.Null(r.ActionSeconds);
    }

    // ---- GCD の間隔 ----
    /// <summary>ゲームから両方の現在のリキャストが読めれば、間隔の違いを補正する(1.5秒 対 2.5秒なら 180 ÷ (130×0.6) = 2.31倍)。片方だけなら補正しない。</summary>
    [Fact]
    public void AutoCrossbow_CorrectedWhenBothIntervalsAreKnown()
    {
        var r = Relative(AutoCrossbow, recast: id => id switch { AutoCrossbow => 1500, Scattergun => 2500, _ => null });
        Assert.Equal((RelativeTimeBasis.GcdIntervalCorrected, RelativeTimeSource.Game), (r.Basis, r.TimeSource));
        Assert.Equal(0.6m, r.BaselineUses);
        Assert.Equal("2.31", Ratio(r, 3));
        Assert.Contains(RelativeConstraint.CurrentRecast, r.Constraints);

        var one = Relative(AutoCrossbow, recast: id => id == AutoCrossbow ? 1500 : null);
        Assert.Equal(RelativeTimeBasis.PerUseOnly, one.Basis);
    }

    /// <summary>同じ間隔ならゲームの値でも1GCDずつ。構え続ける技は、基準の現在の間隔で回数を数える(10秒 ÷ 2.4秒)。</summary>
    [Fact]
    public void CurrentRecast_SameIntervalAndChannel()
    {
        var excavator = Relative(Excavator, recast: id => id is Excavator or Scattergun ? 2400 : null);
        Assert.Equal((RelativeTimeBasis.SameGcd, RelativeTimeSource.Game), (excavator.Basis, excavator.TimeSource));
        Assert.Equal("4.23", Ratio(excavator, 3));

        var flame = Relative(Flamethrower, recast: id => id == Scattergun ? 2400 : null);
        Assert.Equal(10m / 2.4m, flame.BaselineUses);
        Assert.Equal(("2.22", "2.44"), (Ratio(flame, 3, 0), Ratio(flame, 3, 1)));
        Assert.Contains(RelativeConstraint.CurrentRecast, flame.Constraints);
    }

    /// <summary>基準の回数が割り切れなくても(10秒÷2.43秒など)、端数の誤差で「対象数によって変わる」と判定しない。</summary>
    [Fact]
    public void Constant_IsNotBrokenByRepeatingDecimals()
    {
        foreach (var ms in Enumerable.Range(150, 101).Select(x => x * 10))
        {
            int? Recast(uint id) => id == Scattergun ? ms : null;
            Assert.All(Relative(Flamethrower, recast: Recast).Scenarios, s => Assert.True(s.IsConstant, $"{ms}ms"));
        }

        foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed })
        {
            var lines = Japanese(Flamethrower, Machinist, mode, recast: id => id == Scattergun ? 2430 : null);
            Assert.Contains(lines, l => l.StartsWith(" ・10回（時間から推定）: 2.24", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith(" ・11回（公開資料）: 2.47", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.Contains("5体", StringComparison.Ordinal) || l.Contains("近づく", StringComparison.Ordinal));
        }

        Assert.False(Relative(ChainSaw).Scenarios[0].IsConstant);
    }

    // ---- 読めない減衰 ----
    /// <summary>減衰の書き方を読めないときは、均一威力とみなした倍率も、逆転対象数の比較結果も出さない。</summary>
    [Theory]
    [InlineData("25% more for all remaining enemies")]
    [InlineData("an unknown amount less for all remaining enemies")]
    [InlineData("10% less for the second enemy, and 25% less for all remaining enemies")]
    public void UnparsedFalloff_IsNotTreatedAsUniform(string falloff)
    {
        var change = Replace(ChainSaw, "25% less for all remaining enemies", falloff);
        var r = Relative(ChainSaw, change: change);
        Assert.Equal([RelativeReason.UnparsedFalloff], r.Reasons);
        Assert.Empty(r.Scenarios);

        var potencies = new PotencyRepository(new Catalog { Change = change });
        var engine = new ComparisonEngine(ComparisonRuleSet.LoadEmbedded(), potencies, new AreaResolver(CorrectionSet.LoadEmbedded()));
        var rule = ComparisonRuleSet.LoadEmbedded().Rules.Single(x => x.Id == "mch-chainsaw-scattergun");
        var compared = engine.Evaluate(rule, ComparisonContext.ForLevel(Machinist, 100));
        Assert.Null(compared.Trend);
        Assert.Contains(compared.Reasons, x => x.Reason == ComparisonReason.UnsupportedEffect && x.Detail == ChainSaw);

        var lines = TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.Japanese, NameJa).Format(TooltipDisplayMode.Detailed, ChainSaw, new PerformanceInfo(
            potencies.Get(ChainSaw, Machinist, 100)!, false, null, [compared], new PotencyTimeline([], [], [], []), null)
        { Relative = [r] }));
        Assert.Contains(" ・理由: 威力減衰の記述を解析できない（均一威力とはみなさない）", lines);
        Assert.DoesNotContain(lines, l => l.Contains("より高威力", StringComparison.Ordinal) || l.Contains("威力減衰:", StringComparison.Ordinal));
    }

    /// <summary>現在の収録データ(全ジョブの比較に使う技、全レベル)では、読めない減衰が1件もない。</summary>
    [Fact]
    public void UnparsedFalloff_DoesNotOccurInCurrentData()
    {
        var potencies = new PotencyRepository(new Catalog());
        var falloffs = 0;
        foreach (var (facts, name, job) in Source.Values)
        {
            foreach (var level in Enumerable.Range(1, 100))
            {
                var profile = potencies.Get(facts.Id, job, level)!;
                Assert.False(profile.Unsupported.Any(l => l.Reason == UnsupportedReason.UnparsedFalloff), $"{name} Lv{level}");
                falloffs += profile.Components.Count(c => c.Falloff != null);
            }
        }

        Assert.NotEqual(0, falloffs);
    }

    // ---- レベル同期と境界 ----
    /// <summary>基準は Lv82 でスプレッドショット(110)からスキャッターガン(130)に変わる。習得前の技、範囲攻撃でない技(ガウスラウンド)には何も返さないか表示しない。</summary>
    [Theory]
    [InlineData(Flamethrower, 70, SpreadShot, "2.73")]
    [InlineData(Flamethrower, 81, SpreadShot, "2.73")]
    [InlineData(Flamethrower, 82, Scattergun, "2.31")]
    [InlineData(AutoCrossbow, 52, SpreadShot, "1.27")]
    [InlineData(AutoCrossbow, 93, Scattergun, "1.08")]
    [InlineData(AutoCrossbow, 94, Scattergun, "1.38")]
    [InlineData(Bioblaster, 72, SpreadShot, "0.45")]
    [InlineData(ChainSaw, 93, Scattergun, "3.97")]
    [InlineData(ChainSaw, 94, Scattergun, "4.23")]
    [InlineData(Ricochet, 50, SpreadShot, "0.95")]
    [InlineData(Ricochet, 91, Scattergun, "0.80")]
    [InlineData(Checkmate, 92, Scattergun, "1.11")]
    public void Relative_LevelSync(uint id, int level, uint baseline, string atThree)
    {
        var r = Relative(id, level);
        Assert.Equal(baseline, r.BaselineActionId);
        Assert.Equal(atThree, Ratio(r, 3));
    }

    [Theory]
    [InlineData(ChainSaw, 89)]
    [InlineData(Excavator, 95)]
    [InlineData(FullMetalField, 99)]
    [InlineData(Flamethrower, 69)]
    [InlineData(Checkmate, 91)]
    [InlineData(Ricochet, 92)]
    [InlineData(Scattergun, 100)]
    [InlineData(SpreadShot, 50)]
    public void NotShown_BeforeLearnedOrOnTheBaseline(uint id, int level) =>
        Assert.Empty(RelativeEngine().Compare(id, ComparisonContext.ForLevel(Machinist, level)));

    [Fact]
    public void GaussRound_IsNotArea_AndHasNoLine()
    {
        Assert.Equal([RelativeReason.NotArea], Relative(GaussRound, 80).Reasons);
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, GaussRound, Machinist, 80, TooltipDisplayMode.Detailed), l => l.Contains("相対威力", StringComparison.Ordinal) || l.Contains("比：", StringComparison.Ordinal));
    }

    // ---- 複数回攻撃と、解析できないとき ----
    /// <summary>複数回攻撃は1回分×回数で数える(説明文を3回攻撃に変えると 180×3 ÷ 130 = 4.15倍)。</summary>
    [Fact]
    public void Relative_MultiHit_CountsEveryHit()
    {
        var change = Replace(AutoCrossbow, "with a potency of ", "with a threefold attack, each hit with a potency of ");
        var r = Relative(AutoCrossbow, change: change);
        Assert.Equal("4.15", Ratio(r, 3));
    }

    /// <summary>説明文を解析できなければ、倍率を出さず「算出できない」と書く。基準を解析できないときも同じ。</summary>
    [Theory]
    [InlineData(ChainSaw, ChainSaw, "with a potency of ", "with a potency between 100 and ")]
    [InlineData(ChainSaw, Scattergun, "with a potency of 130", "")]
    [InlineData(Flamethrower, Flamethrower, "10s", "12s")]
    public void Relative_Fallback_WhenNotAnalysed(uint id, uint changed, string from, string to)
    {
        var r = Relative(id, change: Replace(changed, from, to));
        Assert.False(r.Computed);
        Assert.NotEmpty(r.Reasons);
        Assert.DoesNotContain(RelativeReason.NotArea, r.Reasons);
    }

    // ---- 表示 ----
    [Fact]
    public void Relative_Normal_Japanese()
    {
        Assert.Contains("スキャッターガン比：3体 4.23倍、5体 4.06倍", Lines(ResxLocalizer.Japanese, ChainSaw, Machinist));
        var flame = Lines(ResxLocalizer.Japanese, Flamethrower, Machinist).ToList();
        Assert.Equal([" ・10回（時間から推定）: 2.31倍", " ・11回（公開資料）: 2.54倍"], flame.Skip(flame.IndexOf("スキャッターガン比（10秒あたり、回数は未実測）：") + 1).Take(2));
        Assert.Contains("スキャッターガン1回分との比：3体 1.11倍、5体 1.05倍", Lines(ResxLocalizer.Japanese, DoubleCheck, Machinist));
        Assert.Contains("スキャッターガン比（1回あたり、GCD間隔は未確定）：1.38倍", Lines(ResxLocalizer.Japanese, AutoCrossbow, Machinist));
        Assert.Contains("スキャッターガン比：3体 5.77倍、5体 5.54倍", Lines(ResxLocalizer.Japanese, FullMetalField, Machinist));
        var bio = Lines(ResxLocalizer.Japanese, Bioblaster, Machinist).ToList();
        var at = bio.IndexOf("スキャッターガン比：");
        Assert.Equal([" ・着弾のみ: 0.38倍", " ・継続ダメージ完走時: 2.31倍"], bio.Skip(at + 1).Take(2));
        Assert.Contains("スプレッドショット比（10秒あたり、回数は未実測）：", Lines(ResxLocalizer.Japanese, Flamethrower, Machinist, 70));
        Assert.Contains(" ・11回（公開資料）: 3.00倍", Lines(ResxLocalizer.Japanese, Flamethrower, Machinist, 70));
    }

    [Fact]
    public void Relative_Normal_English()
    {
        Assert.Contains("vs Scattergun: 4.23× (3 targets), 4.06× (5 targets)", Lines(ResxLocalizer.English, ChainSaw, Machinist));
        var flame = Lines(ResxLocalizer.English, Flamethrower, Machinist).ToList();
        Assert.Equal([" ・10 ticks (estimated from time): 2.31×", " ・11 ticks (public source): 2.54×"], flame.Skip(flame.IndexOf("vs Scattergun (per 10s; tick count not measured):") + 1).Take(2));
        Assert.Contains("vs one Scattergun: 1.11× (3 targets), 1.05× (5 targets)", Lines(ResxLocalizer.English, DoubleCheck, Machinist));
        Assert.Contains("vs Scattergun (per use; GCD interval unknown): 1.38×", Lines(ResxLocalizer.English, AutoCrossbow, Machinist));
        var bio = Lines(ResxLocalizer.English, Bioblaster, Machinist).ToList();
        var at = bio.IndexOf("vs Scattergun:");
        Assert.Equal([" ・Impact only: 0.38×", " ・With full DoT: 2.31×"], bio.Skip(at + 1).Take(2));
    }

    /// <summary>既存の単体・範囲の比較は残す。基準の技自身には 1.00 を書かない。</summary>
    [Fact]
    public void Relative_KeepsExistingComparisons_AndNothingOnTheBaseline()
    {
        var chain = Lines(ResxLocalizer.Japanese, ChainSaw, Machinist);
        Assert.Equal("使用1回あたり: 対象数によらずスキャッターガンより高威力(同数の敵に命中時)", chain[0]);
        Assert.Contains("3体以上でドリルより高威力", Lines(ResxLocalizer.Japanese, Bioblaster, Machinist)[0], StringComparison.Ordinal);
        Assert.Contains("6体以上でブレイズショットより高威力", Lines(ResxLocalizer.Japanese, AutoCrossbow, Machinist)[0], StringComparison.Ordinal);
        foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed })
        {
            Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, Scattergun, Machinist, mode: mode), l => l.Contains("相対威力", StringComparison.Ordinal) || l.Contains("比：", StringComparison.Ordinal) || l.Contains("1.00", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Relative_Fallback_SaysItCannotBeCalculated()
    {
        var lines = TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.Japanese, NameJa).Format(TooltipDisplayMode.Normal, ChainSaw, new PerformanceInfo(
            new PotencyRepository(new Catalog()).Get(ChainSaw, Machinist, 100)!, false, null, [], new PotencyTimeline([], [], [], []), null)
        {
            Relative = [Relative(ChainSaw, change: Replace(ChainSaw, "with a potency of ", "with a potency between 100 and "))],
        }));
        Assert.Contains("スキャッターガン比：算出できない", lines);
    }

    /// <summary>詳細表示は対象数ごとの値、式、比べ方、時間、制約、前提を書く。開発者表示は16体までの値と1次式も書く。</summary>
    [Fact]
    public void Relative_Detailed_And_Developer()
    {
        var detailed = Lines(ResxLocalizer.Japanese, ChainSaw, Machinist, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("スキャッターガンを1.00とした相対威力（同じ対象数、範囲はすべての敵に命中）", detailed);
        Assert.Contains(" ・倍率: 1体 5.08、2体 4.44、3体 4.23、4体 4.13、5体 4.06", detailed);
        Assert.Contains(" ・式: (660 + 495×(N-1)) ÷ (130×N)", detailed);
        Assert.Contains(" ・比べ方: 1GCDずつ（同じ行動時間）", detailed);
        Assert.Contains(" ・時間: 固有のリキャスト60秒、GCDを1回消費", detailed);
        Assert.Contains(" ・多数の対象: 対象が多いほど3.81倍に近づく", detailed);
        Assert.Contains(" ・GCDの間隔: シートに列がないので、基準と同じとみなす（推定）", detailed);

        // 比較条件にバフなどを含めないと書いてあれば繰り返さない。比較のない技では、相対威力の側に書く。
        Assert.Single(detailed, l => l.Contains("バフ", StringComparison.Ordinal));
        Assert.Contains(" ・前提: リキャストごとの使用頻度を含めない（ほかは上の比較条件と同じ）", detailed);
        Assert.Contains(Lines(ResxLocalizer.Japanese, Excavator, Machinist, mode: TooltipDisplayMode.Detailed), l => l.StartsWith(" ・前提: バフ、ゲージの獲得", StringComparison.Ordinal));

        var flame = Lines(ResxLocalizer.Japanese, Flamethrower, Machinist, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・11回（公開資料）の式: (120×11回×N) ÷ (130×N×4回分)", flame);
        Assert.Contains(" ・時間: フレイムスロアー 10秒（説明文の継続時間）、スキャッターガン 2.5秒（シートの値）→ 4回分", flame);
        Assert.Contains(" ・回数: ゲーム内で未実測", flame);
        Assert.Contains(" ・10回（時間から推定）: 2.31（対象数によらない）", flame);
        Assert.DoesNotContain(flame, l => l.Contains("多数の対象", StringComparison.Ordinal));
        Assert.Contains(Lines(ResxLocalizer.Japanese, Flamethrower, Machinist, mode: TooltipDisplayMode.Developer), l => l.StartsWith("相対威力 ChannelFull(10, Assumed): 1:1200/520=2.3077", StringComparison.Ordinal) && l.Contains("16:19200/8320=2.3077", StringComparison.Ordinal));

        var bio = Lines(ResxLocalizer.Japanese, Bioblaster, Machinist, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・継続ダメージ完走時の式: (50×N + 50×5回×N) ÷ (130×N)", bio);
        Assert.Contains(" ・行動時間: 継続ダメージの継続時間は、行動を拘束する時間に含めない", bio);

        var check = Lines(ResxLocalizer.Japanese, DoubleCheck, Machinist, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・比べ方: GCD外のアビリティをスキャッターガン1回（1GCD）分の威力に換算。時間あたりやGCDの置き換えの比較ではない", check);
        Assert.Contains(" ・時間: 固有のリキャスト30秒、最大チャージ3", check);

        var english = Lines(ResxLocalizer.English, ChainSaw, Machinist, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・Ratio: 1 target: 5.08, 2: 4.44, 3: 4.23, 4: 4.13, 5: 4.06", english);

        var developer = Lines(ResxLocalizer.Japanese, ChainSaw, Machinist, mode: TooltipDisplayMode.Developer);
        Assert.Contains(developer, l => l.StartsWith("相対威力 Direct: 1:660/130=5.0769", StringComparison.Ordinal) && l.Contains("16:8085/2080=3.8870", StringComparison.Ordinal));
        Assert.Contains("相対威力: ルール mch-area、基準の回数 1、時間 推定、Direct: 165+495N ÷ 0+130N", developer);
    }

    /// <summary>診断 JSON には、16体までの値、1次式、時間の根拠、制約を残す。</summary>
    [Fact]
    public void Relative_Diagnostic_KeepsRowsAndBasis()
    {
        var info = Analyzer().Analyze(Flamethrower, ComparisonContext.ForLevel(Machinist, 100))!;
        var json = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions);
        var relative = Assert.Single(json.GetProperty("relative").EnumerateArray().ToList());
        Assert.Equal("channel", relative.GetProperty("basis").GetString());
        Assert.Equal(4m, relative.GetProperty("baselineUses").GetDecimal());
        var scenarios = relative.GetProperty("scenarios").EnumerateArray().ToList();
        Assert.Equal(["assumed", "publicSource"], scenarios.Select(s => s.GetProperty("tickBasis").GetString()));
        var scenario = scenarios[1];
        Assert.Equal(16, scenario.GetProperty("rows").GetArrayLength());
        Assert.Equal(2.5385m, scenario.GetProperty("rows")[2].GetProperty("ratio").GetDecimal());
        Assert.Contains(relative.GetProperty("constraints").EnumerateArray(), c => c.GetString() == "ticksUnmeasured");
        Assert.Equal("publicSource", relative.GetProperty("ticks").GetProperty("basis").GetString());
    }

    [Fact]
    public void RelativeKeys_ExistInBothLanguages() =>
        Assert.All(RelativePotencyTooltipFormatter.RequiredKeys, key =>
        {
            Assert.NotEmpty(ResxLocalizer.Japanese.Get(key));
            Assert.NotEmpty(ResxLocalizer.English.Get(key));
        });
}
