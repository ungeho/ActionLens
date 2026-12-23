// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 忍者の実戦向けの比較。雷遁の術と火遁の術は月影雷獣の GCD を含めて同じ GCD 数で比べ、土遁の術と水遁の術は継続ダメージの回数で比べる。
/// 値はすべて 2026.11.25 のゲームデータ(説明文とシート)。
/// </summary>
public sealed partial class JobComparisonTests
{
    private const int Ninja = 30;
    private const uint Raiton = 2267, Katon = 2266, Doton = 2270, Suiton = 2271, ForkedRaiju = 25777, FleetingRaiju = 25778, HollowNozuchi = 25776;

    private static IReadOnlyList<string> NinjaLines(
        ILocalizer loc, uint id, int level = 100, Func<ActionFacts, ActionFacts>? change = null, TooltipDisplayMode mode = TooltipDisplayMode.Normal)
    {
        var potencies = new PotencyRepository(new Catalog { Change = change ?? (f => f) });
        var analyzer = new PerformanceAnalyzer(
            potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        return TooltipRow.ToPlain(new PerformanceTooltipFormatter(loc, loc == ResxLocalizer.English ? x => Source[x].Facts.EnglishName : NameJa)
            .Format(mode, id, analyzer.Analyze(id, ComparisonContext.ForLevel(Ninja, level))!));
    }

    // ---- 雷遁の術と火遁の術 ----

    /// <summary>
    /// Lv100: 雷遁の術 740 + 月影雷獣 700 = 1440、火遁の術 350N + 基本コンボの平均 393.33(3540/9)。3体で 1443.33 > 1440 なので3体以上。
    /// 雷獣牙と雷獣爪は同じ状態で使える技なので、どちらか1つを1回だけ数える(足さない)。幻影野槌を含む場合も3体以上(2体は 1233.33 < 1440)。
    /// </summary>
    [Fact]
    public void RaitonKaton_Lv100_CountsOneRaijuOnly()
    {
        var p = Practical("nin-two-mudra");
        Assert.Equal(PracticalKind.FollowUpGcd, p.Kind);
        Assert.Empty(p.Reasons);
        Assert.Equal([PracticalScenarioKind.FollowUpUsed, PracticalScenarioKind.FollowUpWithExtra], p.Scenarios.Select(s => s.Kind));
        Assert.Equal([3, 3], FirstHigher(p));

        var f = p.FollowUp!;
        Assert.True(f.GrantedByBaseline);
        Assert.Equal(700, f.FollowUpPotency);
        Assert.False(f.FollowUpHitsMultipleTargets);
        Assert.Equal([ForkedRaiju, FleetingRaiju], f.Alternatives.Order());
        Assert.Equal(393.33m, decimal.Round(f.FillerSingle, 2));
        Assert.Equal(new LinearTotal(0, 110), f.FillerArea);

        var used = p.Scenarios[0].Trend;
        Assert.Equal(new LinearTotal(1440, 0), used.Baseline);
        Assert.Equal(1443.33m, decimal.Round(used.Candidate.At(3), 2));
        Assert.Equal(1093.33m, decimal.Round(used.Candidate.At(2), 2));

        var nozuchi = Assert.Single(p.Extras);
        Assert.Equal((HollowNozuchi, Doton, 70), (nozuchi.ActionId, nozuchi.RequiresActionId, nozuchi.Potency));
        Assert.True(nozuchi.HitsMultipleTargets);
        Assert.False(nozuchi.OnBaseline);
        Assert.True(nozuchi.OnCandidate);
        Assert.True(nozuchi.OnFiller);
        Assert.False(nozuchi.EnabledByCandidate);
        Assert.Equal(1233.33m, decimal.Round(p.Scenarios[1].Trend.Candidate.At(2), 2));
    }

    /// <summary>Lv90〜93: 雷獣 560、基本コンボ 2800/9。直接威力は2体以上だが、雷獣を含めると3体以上(1210 対 2体 1011.11、3体 1361.11)。</summary>
    [Fact]
    public void RaitonKaton_Lv90_FollowUpChangesTheConclusion()
    {
        var result = Evaluate("nin-two-mudra", 90);
        Assert.Equal(2, result.Trend!.FirstHigher);
        Assert.Equal(560, result.Practical!.FollowUp!.FollowUpPotency);
        Assert.Equal([3, 3], FirstHigher(result.Practical));
        Assert.Equal(new LinearTotal(1210, 0), result.Practical.Scenarios[0].Trend.Baseline);
    }

    /// <summary>
    /// Lv89 以下は月影雷獣を習得していない(雷遁の術も付与しない)。解析の失敗ではないので「直接威力のみ」の印は付けず、直接威力の結論(2体以上)だけを示す。
    /// 幻影野槌を習得する Lv86 も同じ。
    /// </summary>
    [Theory]
    [InlineData(35)]
    [InlineData(86)]
    [InlineData(89)]
    public void RaitonKaton_BeforeRaiju_IsDirectComparisonWithoutMarker(int level)
    {
        var p = Practical("nin-two-mudra", level);
        Assert.Equal([PracticalReason.NotApplicableAtLevel], p.Reasons);
        Assert.False(p.Failed);
        Assert.Equal(["2体以上で雷遁の術より高威力(範囲はすべての敵に命中時)"], NinjaLines(ResxLocalizer.Japanese, Katon, level));
    }

    /// <summary>
    /// 月影雷獣の片方だけ発動条件を読めなくなったら、残りの1つで比べず、計算しない(解析の失敗)。通常表示は直接威力の結論に「直接威力のみ」。
    /// </summary>
    [Theory]
    [InlineData(ForkedRaiju)]
    [InlineData(FleetingRaiju)]
    public void RaitonKaton_OneRaijuUnresolved_IsDirectOnly(uint changed)
    {
        var change = Replace(changed, "Can only be executed while under the effect of", "Usable under");
        var p = Practical("nin-two-mudra", change: change);
        Assert.Equal([PracticalReason.FollowUpUnavailable], p.Reasons);
        Assert.True(p.Failed);
        Assert.Equal(["3体以上で雷遁の術より高威力(範囲はすべての敵に命中時)(直接威力のみ)"], NinjaLines(ResxLocalizer.Japanese, Katon, change: change));
    }

    /// <summary>月影雷獣を習得しているのに、雷遁の術の説明文から付与を読めなければ、前提なしとは扱わず、解析の失敗にする。</summary>
    [Fact]
    public void RaitonKaton_GrantUnreadable_IsFailure()
    {
        var p = Practical("nin-two-mudra", change: Replace(Raiton, "Grants a stack of", "Gives"));
        Assert.Equal([PracticalReason.FollowUpUnavailable], p.Reasons);
        Assert.True(p.Failed);
    }

    /// <summary>幻影野槌の威力を読めなければ、幻影野槌なしの比較にせず、計算しない。</summary>
    [Fact]
    public void RaitonKaton_NozuchiUnresolved_IsFailure()
    {
        var p = Practical("nin-two-mudra", change: Replace(HollowNozuchi, "with a potency of 70", "with some potency"));
        Assert.Equal([PracticalReason.ExtraUnresolved], p.Reasons);
        Assert.Null(p.Primary);
    }

    /// <summary>代わりの攻撃(基本コンボ)を計算できなければ、派生技の比較もしない(直接威力の比較は残る)。</summary>
    [Fact]
    public void RaitonKaton_WithoutCombos_IsNotGuessed()
    {
        var rule = Rules.Rules.Single(r => r.Id == "nin-two-mudra");
        var potencies = new PotencyRepository(new Catalog());
        var engine = new ComparisonEngine(Rules, potencies, new Areas.AreaResolver(Areas.CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()));
        var result = engine.Evaluate(rule, ComparisonContext.ForLevel(Ninja, 100));
        Assert.Equal(3, result.Trend!.FirstHigher);
        Assert.Equal([PracticalReason.FillerUnavailable], result.Practical!.Reasons);
    }

    /// <summary>通常表示は結論と条件だけ。詳細表示に、前提(派生技と代わりの攻撃)、幻影野槌の場合、含めない効果、直接威力の比較を書く。</summary>
    [Fact]
    public void RaitonKaton_Display_JapaneseAndEnglish()
    {
        // 土遁の術の有無で対象数は同じでも、僅差の対象数が違うので、条件ごとの行に分ける(効果中を先に)。
        Assert.Equal(
            [
                "雷遁の術との比較(範囲はすべての敵に命中、月影雷獣爪または月影雷獣牙を含めて同じGCD数で比較)：",
                " ・土遁の術の効果中（幻影野槌も全対象に命中）: 3体以上で雷遁の術より高威力",
                " ・土遁の術の効果なし: 3体以上で雷遁の術より高威力（3体では僅差）",
            ],
            NinjaLines(ResxLocalizer.Japanese, Katon));
        Assert.Equal(
            [
                "火遁の術との比較(範囲はすべての敵に命中、月影雷獣爪または月影雷獣牙を含めて同じGCD数で比較)：",
                " ・土遁の術の効果中（幻影野槌も全対象に命中）: 3体以上で火遁の術より低威力",
                " ・土遁の術の効果なし: 3体以上で火遁の術より低威力（3体では僅差）",
            ],
            NinjaLines(ResxLocalizer.Japanese, Raiton).Where(l => l.Contains("火遁", StringComparison.Ordinal) || l.Contains("土遁の術の効果", StringComparison.Ordinal)));

        // Lv90 は、どちらの条件も3体以上で僅差なし(結果が同じ)なので1行。
        Assert.Equal(
            ["3体以上で雷遁の術より高威力(範囲はすべての敵に命中、月影雷獣爪または月影雷獣牙を含めて同じGCD数で比較)"],
            NinjaLines(ResxLocalizer.Japanese, Katon, 90));

        var detailed = NinjaLines(ResxLocalizer.Japanese, Katon, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・前提: 雷遁の術の側は月影雷獣爪または月影雷獣牙(威力700)を1回使い、火遁の術の側はそのGCDで基本コンボ(1GCDあたり平均393.33)を使う", detailed);
        Assert.Contains(detailed, l => l.Contains("忍気などのゲージ、バフ、ほかの状態は含めない", StringComparison.Ordinal));
        Assert.Contains(" ・直接威力で逆転する対象数: 3体以上", detailed);

        var english = NinjaLines(ResxLocalizer.English, Katon, mode: TooltipDisplayMode.Detailed);
        Assert.Equal(
            [
                "Compared with Raiton (AoE hits every enemy; same number of GCDs including Forked Raiju or Fleeting Raiju):",
                " ・While Doton is active: Higher total potency than Raiton with 3+ targets (Hollow Nozuchi hits every enemy)",
                " ・Without Doton: Higher total potency than Raiton with 3+ targets (close at 3 targets)",
            ],
            english.Take(3));
        Assert.DoesNotContain(english, l => l.Contains("Katon higher at", StringComparison.Ordinal));
    }

    // ---- 土遁の術と水遁の術 ----

    /// <summary>
    /// Lv100: 土遁の術は直接威力 0、継続 80。回数は資料の7回と、継続時間 18秒 ÷ 3秒(仮定)の6回が食い違い、どちらも未実測なので少ないほうの6回で結論を出す。
    /// 1体は 480・560 とも 580 に届かない。2体で 960 > 580 なので2体以上(7回でも2体以上)。必要回数は 2体4回、3体3回、4〜7体2回、8体以上1回。
    /// </summary>
    [Fact]
    public void DotonSuiton_Lv100_UsesTheLowerTickCount()
    {
        var result = Evaluate("nin-doton-suiton");
        Assert.Null(result.Trend!.FirstHigher);
        Assert.Null(Assert.Single(result.Candidate).Component);

        var p = result.Practical!;
        var dot = p.DamageOverTime!;
        Assert.Equal((80, 7, ValueBasis.PublicSource), (dot.PerTick, dot.Ticks.Value.Minimum, dot.Ticks.Basis));
        Assert.Equal((6, 6, 7), (dot.EstimatedTicks, dot.GuaranteedTicks, dot.UpperTicks));
        Assert.Equal([2], FirstHigher(p));
        Assert.Equal(2, dot.UpperFirstHigher);
        Assert.Equal(new LinearTotal(0, 480), p.Scenarios[0].Trend.Candidate);
        Assert.False(dot.At(1)!.WithinGuaranteed);
        Assert.Equal([4, 3, 2, 2, 2, 2, 1], dot.Requirements.Skip(1).Take(7).Select(r => r.Ticks));
    }

    /// <summary>
    /// Lv45〜93 は水遁の術 500。7回(560)なら1体でも上回るが、6回(480)では上回らない。結論は少ないほうの6回で2体以上とし、7回の場合の1体以上は詳細表示に分けて書く。
    /// </summary>
    [Theory]
    [InlineData(45)]
    [InlineData(93)]
    public void DotonSuiton_BeforeLv94_SevenTicksWouldChangeOneTarget(int level)
    {
        var p = Practical("nin-doton-suiton", level);
        Assert.Equal([2], FirstHigher(p));
        Assert.Equal(1, p.DamageOverTime!.UpperFirstHigher);
        Assert.Equal(7, p.DamageOverTime.At(1)!.Ticks);
        Assert.False(p.DamageOverTime.At(1)!.WithinGuaranteed);

        var detailed = NinjaLines(ResxLocalizer.Japanese, Doton, level, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・7回すべて入るなら: 1体以上で上回る", detailed);
        Assert.Contains(" ・1体: 7回以上(少ないほうの6回では上回らない)", detailed);
        Assert.Contains(" ・1 target: 7+ ticks (never with the lower 6)", NinjaLines(ResxLocalizer.English, Doton, level, mode: TooltipDisplayMode.Detailed));
    }

    /// <summary>
    /// 幻影野槌は、土遁の術の効果中にほかの技(火遁の術、八卦無刃殺など)で発生する。回数は固定しないので結論には加えず、1回あたりの威力だけを示す。
    /// 習得前(Lv85)には出さない。
    /// </summary>
    [Fact]
    public void DotonSuiton_Nozuchi_IsPerOccurrenceOnly()
    {
        var nozuchi = Assert.Single(Practical("nin-doton-suiton").Extras);
        Assert.True(nozuchi.EnabledByCandidate);
        Assert.False(nozuchi.OnCandidate);
        Assert.False(nozuchi.OnBaseline);
        Assert.Empty(Practical("nin-doton-suiton", 85).Extras);

        var detailed = NinjaLines(ResxLocalizer.Japanese, Doton, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・幻影野槌: 土遁の術の効果中にほかの技で発生すると、1回ごとに範囲の側に70×Nを加える(回数は固定しないので結論には含めない)", detailed);
    }

    /// <summary>通常表示は、少ないほうの回数と、回数が未実測であること。水遁の術の追加効果(影渡)は、威力の比較が最適な使い方ではないことを比較条件に書く。</summary>
    [Fact]
    public void DotonSuiton_Display_JapaneseAndEnglish()
    {
        var normal = NinjaLines(ResxLocalizer.Japanese, Suiton);
        Assert.Contains("2体以上で土遁の術より低威力(範囲はすべての敵に命中、継続ダメージ6回がすべて入る場合〔回数は資料と推定で6〜7回、少ないほう〕)", normal);
        Assert.Contains("2体では、継続ダメージが4回以上入れば逆転(対象が多いほど少ない回数で逆転)", normal);

        var detailed = NinjaLines(ResxLocalizer.Japanese, Doton, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・前提: 土遁の術の継続ダメージ(1回80)が6回すべて入る(資料では7回、継続時間からの推定では6回。どちらも未実測なので少ないほう)", detailed);
        Assert.Contains(" ・土遁の術: 0", detailed);
        Assert.Contains(detailed, l => l.Contains("単体の側は、ほかのアビリティの使用条件になる効果も付与する", StringComparison.Ordinal));

        var english = NinjaLines(ResxLocalizer.English, Doton, mode: TooltipDisplayMode.Detailed);
        Assert.Equal(
            "Higher total potency than Suiton with 2+ targets (AoE hits every enemy; all 6 damage-over-time ticks land [sources and estimate give 6-7; the lower is used])",
            english[0]);
        Assert.Contains(" ・Reverses on direct potency at: never", english);
    }

    /// <summary>診断 JSON に、派生技(followUp)、条件付きの追加攻撃(extras)、推定の回数(estimatedTicks など)を出す。</summary>
    [Fact]
    public void Ninja_Json_HasFollowUpExtrasAndEstimatedTicks()
    {
        JsonElement Practical(uint id, string ruleId) => JsonSerializer.SerializeToElement(
                PerformanceDiagnostic.From(Analyzer().Analyze(id, ComparisonContext.ForLevel(Ninja, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("comparisons").EnumerateArray().Single(c => c.GetProperty("ruleId").GetString() == ruleId).GetProperty("practical");

        var raiton = Practical(Katon, "nin-two-mudra");
        Assert.Equal("followUpGcd", raiton.GetProperty("kind").GetString());
        Assert.Equal(700, raiton.GetProperty("followUp").GetProperty("followUpPotency").GetInt32());
        Assert.Equal(2, raiton.GetProperty("followUp").GetProperty("alternatives").GetArrayLength());
        Assert.Equal(HollowNozuchi, raiton.GetProperty("extras")[0].GetProperty("actionId").GetUInt32());

        var doton = Practical(Doton, "nin-doton-suiton").GetProperty("damageOverTime");
        Assert.Equal((6, 6, 2), (doton.GetProperty("estimatedTicks").GetInt32(), doton.GetProperty("guaranteedTicks").GetInt32(), doton.GetProperty("upperFirstHigher").GetInt32()));
    }

    /// <summary>土遁の術の継続ダメージを読めなければ、直接威力 0 の比較だけが残り、実戦向けは計算しない(「直接威力のみ」)。</summary>
    [Fact]
    public void DotonSuiton_DotUnreadable_IsNotGuessed()
    {
        var result = Evaluate("nin-doton-suiton", change: Replace(Doton, "dealing damage with a potency of 80", "dealing damage"));
        Assert.NotEqual(ComparisonStatus.Comparable, result.Status);
    }

    // ---- 僅差 ----

    /// <summary>
    /// 僅差は「差が大きいほうの2%以下」(同威力は含めない)。Lv100 の雷遁の術と火遁の術は3体で 1443.33 対 1440(差 0.23%)なので僅差。
    /// 優劣の判定(3体以上)は変えない。幻影野槌を含む場合(3体 1653.33 対 1440)は僅差ではない。Lv90 は3体 1361.11 対 1210 で僅差ではない。
    /// </summary>
    [Fact]
    public void RaitonKaton_NearTie_AtThreeTargets()
    {
        var p = Practical("nin-two-mudra");
        Assert.Equal(3, p.Primary!.Trend.FirstHigher);
        Assert.Equal([3], p.Scenarios[0].NearTieTargets);
        Assert.Equal([], p.Scenarios[1].NearTieTargets);
        Assert.Equal([], Practical("nin-two-mudra", 90).Scenarios[0].NearTieTargets);

        Assert.Contains("実戦向けの僅差（大きいほうの2%以下）: 3", NinjaLines(ResxLocalizer.Japanese, Katon, mode: TooltipDisplayMode.Developer));
        Assert.DoesNotContain(NinjaLines(ResxLocalizer.Japanese, Katon, 90), l => l.Contains("僅差", StringComparison.Ordinal));
    }

    /// <summary>僅差を指定しないルール(機工士など)では、僅差の対象数を持たない(表示も変えない)。</summary>
    [Fact]
    public void NearTie_OnlyForRulesThatAskForIt()
    {
        Assert.All(Practical("mch-overheat").Scenarios, s => Assert.Null(s.NearTieTargets));
    }

    /// <summary>
    /// 通常表示: 継続ダメージの回数で対象数が変わる(Lv45〜93 は6回なら2体以上、7回なら1体以上)なら、条件ごとの短い行を添える。
    /// Lv94 以上はどちらの回数でも2体以上なので、行を添えない。
    /// </summary>
    [Fact]
    public void DotonSuiton_Normal_ShowsTheTickCondition()
    {
        var lv93 = NinjaLines(ResxLocalizer.Japanese, Doton, 93);
        Assert.Contains(" ・7回すべて入るなら: 1体以上で土遁の術が上回る", lv93);
        Assert.Contains(" ・If all 7 ticks land: Doton higher at 1+ targets", NinjaLines(ResxLocalizer.English, Suiton, 93));
        Assert.DoesNotContain(NinjaLines(ResxLocalizer.Japanese, Doton), l => l.Contains("回すべて入るなら", StringComparison.Ordinal));
    }

    /// <summary>
    /// 詳細表示の結論は、通常表示と同じく条件ごとの行にする(火遁の術と雷遁の術のどちらから見ても同じ処理)。
    /// 実戦向けの比較のまとまりには、結論を繰り返さない(以前は先頭の行が土遁の術の効果なしの僅差だけで、効果中の行とも重複していた)。
    /// そろえる行の項目名は短くし、前提(幻影野槌も全対象に命中)は値の後ろに書く。
    /// </summary>
    [Theory]
    [InlineData(Katon, "雷遁の術より高威力")]
    [InlineData(Raiton, "火遁の術より低威力")]
    public void RaitonKaton_Detailed_ConclusionMatchesNormal(uint id, string conclusion)
    {
        var detailed = NinjaLines(ResxLocalizer.Japanese, id, mode: TooltipDisplayMode.Detailed);
        Assert.Contains($" ・土遁の術の効果中: 3体以上で{conclusion}（幻影野槌も全対象に命中）", detailed);
        Assert.Contains($" ・土遁の術の効果なし: 3体以上で{conclusion}（3体では僅差）", detailed);
        Assert.Single(detailed, l => l.Contains("3体では僅差", StringComparison.Ordinal));
        Assert.DoesNotContain(detailed, l => l.Contains("が上回る:", StringComparison.Ordinal) || l.Contains("全対象に命中するなら", StringComparison.Ordinal));

        // 通常表示と結論(対象数と僅差)が同じ。
        var normal = NinjaLines(ResxLocalizer.Japanese, id);
        Assert.Contains($" ・土遁の術の効果中（幻影野槌も全対象に命中）: 3体以上で{conclusion}", normal);
        Assert.Contains($" ・土遁の術の効果なし: 3体以上で{conclusion}（3体では僅差）", normal);
    }

    /// <summary>
    /// 狭い幅(値に使える幅が半分を下回らない範囲。英語は項目名が長いので 480)で、項目名と値の配置が崩れない: 折り返した行は値の開始位置で字下げし、
    /// 項目名のすぐ後に値の断片(「3体」だけ)を残さない。箇条書きの記号は1行に1つだけ。日本語と英語、火遁の術と雷遁の術。
    /// </summary>
    [Theory]
    [InlineData(Katon, false, 360)]
    [InlineData(Raiton, false, 360)]
    [InlineData(Katon, true, 480)]
    [InlineData(Raiton, true, 480)]
    public void RaitonKaton_Detailed_LayoutAtNarrowWidth(uint id, bool english, int width)
    {
        var loc = english ? ResxLocalizer.English : ResxLocalizer.Japanese;
        var potencies = new PotencyRepository(new Catalog());
        var analyzer = new PerformanceAnalyzer(
            potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        var raw = new PerformanceTooltipFormatter(loc, english ? x => Source[x].Facts.EnglishName : NameJa)
            .Format(TooltipDisplayMode.Detailed, id, analyzer.Analyze(id, ComparisonContext.ForLevel(Ninja, 100))!);
        var bullet = loc.Get(TooltipAligner.KeyBullet);
        var result = TooltipAligner.Layout(raw, new WidthMeasurer(), new TooltipAlignmentOptions(bullet, width));

        var rows = result.Lines.Where(l => l.StartsWith(" " + bullet, StringComparison.Ordinal)).ToList();
        // 箇条書きの記号が重ならない(項目名や値の先頭に、もう1つの記号を付けない)。
        Assert.All(result.Lines, l => Assert.False(l.TrimStart(' ').StartsWith(bullet + bullet, StringComparison.Ordinal)
            || l.TrimStart(' ').StartsWith(bullet + " " + bullet, StringComparison.Ordinal)
            || (l.StartsWith(" " + bullet, StringComparison.Ordinal) && l[(1 + bullet.Length)..].TrimStart(' ').StartsWith(bullet, StringComparison.Ordinal)), l));
        foreach (var (line, i) in result.Lines.Select((l, i) => (l, i)))
        {
            if (!line.StartsWith(" " + bullet, StringComparison.Ordinal) || i + 1 >= result.Lines.Count || !result.Lines[i + 1].StartsWith("   ", StringComparison.Ordinal))
            {
                continue;
            }

            // 折り返した行の字下げは、値の開始位置(コロンの後)。
            var valueStart = line.IndexOf(": ", StringComparison.Ordinal) + 2;
            var indent = result.Lines[i + 1].Length - result.Lines[i + 1].TrimStart(' ').Length;
            Assert.True(Math.Abs(new WidthMeasurer().Measure(line[..valueStart]) - (indent * new WidthMeasurer().Measure(" "))) <= 7, line);
        }

        Assert.Contains(rows, l => l.Contains(english ? "While Doton is active" : "土遁の術の効果中", StringComparison.Ordinal));
    }

    /// <summary>半角 7、全角 14 の幅で測る(ゲームの文字幅の近似)。</summary>
    private sealed class WidthMeasurer : ITextMeasurer
    {
        public int Measure(string text) => text.Sum(c => c < 0x2000 ? 7 : 14);
    }
}
