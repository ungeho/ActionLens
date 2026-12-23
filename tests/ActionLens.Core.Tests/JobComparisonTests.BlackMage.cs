// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 黒魔道士の相対威力。アストラルファイア中とアンブラルブリザード中で、基準と補正を分ける。
/// 期待値は、説明文の威力と特性の補正から手で計算した値(2026.11.25)。
/// </summary>
public partial class JobComparisonTests
{
    private const int BlackMage = 25;
    private const uint FireII = 147, Freeze = 159, Flare = 162, Foul = 7422, ThunderII = 7447, ThunderIV = 7420,
        BlizzardII = 25793, HighFireII = 25794, HighBlizzardII = 25795, HighThunderII = 36987, FlareStar = 36989;

    private static RelativePotencyResult? BlackMageOf(
        uint id, string state, int level = 100, Func<ActionFacts, ActionFacts>? change = null, Func<uint, int?>? recast = null) =>
        RelativeEngine(change).Compare(id, ComparisonContext.ForLevel(BlackMage, level) with { CurrentRecastMs = recast ?? (_ => null) })
            .SingleOrDefault(r => r.State?.Id == state || r.Rule.State == state);

    // ---- 基準 ----
    /// <summary>アストラルファイア中はファイラの系列、アンブラルブリザード中はブリザラ(Lv12〜39)とフリーズ(Lv40〜)。</summary>
    [Theory]
    [InlineData("astralFire", 17, 0, 0)]
    [InlineData("astralFire", 18, FireII, 80)]
    [InlineData("astralFire", 81, FireII, 80)]
    [InlineData("astralFire", 82, HighFireII, 100)]
    [InlineData("astralFire", 100, HighFireII, 100)]
    [InlineData("umbralIce", 11, 0, 0)]
    [InlineData("umbralIce", 12, BlizzardII, 80)]
    [InlineData("umbralIce", 39, BlizzardII, 80)]
    [InlineData("umbralIce", 40, Freeze, 120)]
    [InlineData("umbralIce", 100, Freeze, 120)]
    public void BlackMage_Baseline_ByLevel(string state, int level, uint id, int potency)
    {
        var baseline = RelativeEngine().Baseline(RelativeRules.Rules.Single(r => r.State == state), ComparisonContext.ForLevel(BlackMage, level));
        Assert.Equal((id, (decimal)potency), (baseline?.ActionId ?? 0, baseline?.PerGcd.First ?? 0));
    }

    /// <summary>特性 296(Lv1)、458(Lv20)、459(Lv35)の、最大スタックでの補正。</summary>
    [Theory]
    [InlineData("astralFire", 19, 296, 1, "1.4", "0.9", null)]
    [InlineData("astralFire", 20, 458, 2, "1.6", "0.8", null)]
    [InlineData("astralFire", 34, 458, 2, "1.6", "0.8", null)]
    [InlineData("astralFire", 35, 459, 3, "1.8", "0.7", SpellAspect.Ice)]
    [InlineData("umbralIce", 19, 296, 1, "0.9", "1", null)]
    [InlineData("umbralIce", 20, 458, 2, "0.8", "1", null)]
    [InlineData("umbralIce", 35, 459, 3, "0.7", "1", SpellAspect.Fire)]
    public void BlackMage_Modifiers_ByLevel(string state, int level, uint trait, int stacks, string fire, string ice, SpellAspect? halved)
    {
        var at = RelativeRules.States.Single(s => s.Id == state).At(level)!;
        Assert.Equal((trait, stacks, halved), (at.Trait, at.Stacks, at.HalvedCast));
        Assert.Equal((decimal.Parse(fire), decimal.Parse(ice)), (at.Factor(SpellAspect.Fire), at.Factor(SpellAspect.Ice)));
        Assert.Equal((1m, 1m), (at.Factor(SpellAspect.Lightning), at.Factor(SpellAspect.Unaspected)));
    }

    // ---- 補正 ----
    /// <summary>
    /// 倍率。行動時間は、GCD の間隔(2.5秒)と詠唱の長いほう。ハイファイラは詠唱3秒なので、2.5秒の技は基準を 2.5÷3 回使う時間と比べる。
    /// </summary>
    [Theory]
    [InlineData(Flare, "astralFire", 100, "2.88", "2.30")] // 240×1.8 ÷ (100×1.8×2.5/3)
    [InlineData(Flare, "astralFire", 50, "3.60", "2.88")] // 240 ÷ (80×2.5/3)
    [InlineData(FlareStar, "astralFire", 100, "6.00", "3.40")]
    [InlineData(Foul, "astralFire", 100, "4.00", "3.33")] // 600 ÷ (180×2.5/3)
    [InlineData(Foul, "umbralIce", 100, "5.00", "4.17")] // 600 ÷ 120
    [InlineData(HighBlizzardII, "astralFire", 100, "0.47", "0.47")] // 100×0.7 ÷ 150
    [InlineData(HighBlizzardII, "umbralIce", 100, "0.69", "0.69")] // 100 ÷ (120×3/2.5)
    [InlineData(HighFireII, "umbralIce", 100, "0.58", "0.58")] // 100×0.7 ÷ 120
    [InlineData(BlizzardII, "astralFire", 19, "0.64", "0.64")] // 80×0.9 ÷ (80×1.4)
    [InlineData(BlizzardII, "astralFire", 30, "0.50", "0.50")] // 80×0.8 ÷ (80×1.6)。詠唱短縮は Lv35 から
    [InlineData(FireII, "umbralIce", 34, "0.80", "0.80")]
    [InlineData(FireII, "umbralIce", 35, "0.84", "0.84")] // 80×0.7 ÷ (80×2.5/3)
    public void BlackMage_Ratios(uint id, string state, int level, string one, string three)
    {
        var r = BlackMageOf(id, state, level)!;
        Assert.True(r.Computed);
        Assert.Equal((one, three), (Ratio(r, 1), Ratio(r, 3)));
        Assert.Contains(RelativeConstraint.ResourceNotIncluded, r.Constraints);
    }

    /// <summary>同じ属性どうしは補正が相殺され、スタック数を変えても倍率が変わらない。無属性との比は変わる。</summary>
    [Fact]
    public void BlackMage_SameAspect_CancelsOut()
    {
        var flare = BlackMageOf(Flare, "astralFire")!;
        Assert.Equal((1.8m, 1.8m), (flare.State!.ActionFactor, flare.State.BaselineFactor));
        Assert.Equal(460u, flare.State.SharedTrait);
        Assert.DoesNotContain(RelativeConstraint.StackDependent, flare.Constraints);
        Assert.Contains(RelativeConstraint.StackDependent, BlackMageOf(Foul, "astralFire")!.Constraints);
        Assert.DoesNotContain(RelativeConstraint.StackDependent, BlackMageOf(Foul, "umbralIce")!.Constraints);
        Assert.DoesNotContain(RelativeConstraint.StackDependent, BlackMageOf(BlizzardII, "astralFire", 19)!.Constraints); // 最大が1スタック
        Assert.Null(BlackMageOf(ThunderII, "astralFire", 55)!.State!.SharedTrait);
        Assert.Equal(460u, BlackMageOf(ThunderII, "astralFire", 56)!.State!.SharedTrait);

        // 補正は合計に1回だけ掛かり、内訳は説明文の威力のまま。
        var scenario = Assert.Single(flare.Scenarios);
        Assert.Equal((240m, 168m, 432m), (scenario.DirectMain!.Value, scenario.DirectAdditional!.Value, scenario.Action.First));
        Assert.Equal((100m, 180m), (flare.State.BaselineRaw.First, flare.BaselinePerUse.First));
        Assert.All(scenario.Rows, row => Assert.Equal(row.Ratio, scenario.RatioAt(row.Targets)));
        Assert.Equal(scenario.Action.At(5), scenario.Rows[4].Action);
    }

    /// <summary>反対属性の詠唱は Lv35 から半分。GCD の間隔は変えないので、行動時間は 2.5秒になる。</summary>
    [Fact]
    public void BlackMage_OppositeElement_HalvesTheCastButNotTheGcd()
    {
        var blizzard = BlackMageOf(HighBlizzardII, "astralFire")!;
        Assert.Equal((1.5m, true, 3m), (blizzard.State!.ActionCastSeconds, blizzard.State.ActionCastHalved, blizzard.State.BaselineCastSeconds));
        Assert.Equal((2.5m, 3m), (blizzard.ActionSeconds!.Value, blizzard.BaselineGcdSeconds!.Value));
        Assert.Contains(RelativeConstraint.ChangesState, blizzard.Constraints);

        var before = BlackMageOf(BlizzardII, "astralFire", 34)!;
        Assert.Equal((3m, false, RelativeTimeBasis.SameGcd), (before.State!.ActionCastSeconds, before.State.ActionCastHalved, before.Basis));
        var same = BlackMageOf(HighBlizzardII, "umbralIce")!; // 同じ属性では短くならない
        Assert.Equal((3m, false, 3m), (same.State!.ActionCastSeconds, same.State.ActionCastHalved, same.ActionSeconds!.Value));
        Assert.DoesNotContain(RelativeConstraint.ChangesState, same.Constraints);
    }

    /// <summary>ファウルは Lv80 の特性で詠唱がなくなる。行動時間は GCD なので、倍率は変わらない。</summary>
    [Fact]
    public void BlackMage_Foul_IsInstantFromLevel80()
    {
        var (before, after) = (BlackMageOf(Foul, "umbralIce", 79)!, BlackMageOf(Foul, "umbralIce", 80)!);
        Assert.Equal((2m, 0m), (before.State!.ActionCastSeconds, after.State!.ActionCastSeconds));
        Assert.Equal(before.Scenarios[0].RatioAt(1), after.Scenarios[0].RatioAt(1));
    }

    /// <summary>継続ダメージは、着弾だけと完走時を分ける。雷属性なので補正は掛からない。</summary>
    [Theory]
    [InlineData(HighThunderII, "astralFire", 100, "0.67", "2.80")] // 100、100+40×8 ÷ 150
    [InlineData(HighThunderII, "umbralIce", 100, "0.83", "3.50")]
    [InlineData(ThunderIV, "umbralIce", 64, "0.67", "2.71")] // 80+35×7 ÷ 120
    [InlineData(ThunderII, "umbralIce", 26, "0.90", "3.60")]
    public void BlackMage_Thunder_SeparatesImpactAndFullDuration(uint id, string state, int level, string impact, string full)
    {
        var r = BlackMageOf(id, state, level)!;
        Assert.Equal([RelativeScenarioKind.ImpactOnly, RelativeScenarioKind.FullDuration], r.Scenarios.Select(s => s.Kind));
        Assert.Equal((impact, full, SpellAspect.Lightning, 1m), (Ratio(r, 3, 0), Ratio(r, 3, 1), r.State!.ActionAspect, r.State.ActionFactor));
        Assert.Contains(RelativeConstraint.DamageOverTimeNotActionTime, r.Constraints);
    }

    // ---- 発動条件 ----
    /// <summary>発動できない属性状態の倍率と、基準自身の倍率は出さない。</summary>
    [Fact]
    public void BlackMage_UnusableStates_AreNotShown()
    {
        Assert.Null(BlackMageOf(Flare, "umbralIce"));
        Assert.Null(BlackMageOf(FlareStar, "umbralIce"));
        Assert.Null(BlackMageOf(HighFireII, "astralFire"));
        Assert.Null(BlackMageOf(BlizzardII, "umbralIce", 39));
        Assert.NotNull(BlackMageOf(BlizzardII, "umbralIce", 40));
        Assert.All([1, 40, 58, 100], level => Assert.Empty(RelativeEngine().Compare(Freeze, ComparisonContext.ForLevel(BlackMage, level))));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, Flare, BlackMage), l => l.Contains("アンブラルブリザード", StringComparison.Ordinal));

        // ルールの指定ではなく説明文の発動条件で除く。
        Assert.Null(BlackMageOf(Foul, "astralFire", change: f => f.Id == Foul
            ? f with { EnglishDescription = f.EnglishDescription + "\nCan only be executed while under the effect of Umbral Ice." } : f));
        Assert.Equal("Astral Fire", SpellAspects.RequiredState("Can only be executed while under the effect of Astral Fire."));
        Assert.Null(SpellAspects.RequiredState("Can only be executed while under the effect of Astral Fire or Umbral Ice."));
    }

    /// <summary>属性を読めなければ、補正なしとはみなさず、計算しない。</summary>
    [Fact]
    public void BlackMage_UnknownAspect_IsNotGuessed()
    {
        var r = BlackMageOf(Foul, "astralFire", change: Replace(Foul, "Deals unaspected damage", "Deals strange damage"))!;
        Assert.Equal([RelativeReason.AspectUnknown], r.Reasons);
        Assert.False(r.Computed);
    }

    /// <summary>ゲームのリキャストは、詠唱が GCD より長い基準(ハイファイラ)では使わない。フリーズが基準なら使う。</summary>
    [Fact]
    public void BlackMage_CurrentRecast_IsUsedOnlyWhenItIsTheActionTime()
    {
        Assert.Equal(RelativeTimeSource.Sheet, BlackMageOf(Foul, "astralFire", recast: _ => 2400)!.TimeSource);
        var ice = BlackMageOf(Foul, "umbralIce", recast: _ => 2400)!;
        Assert.Equal((RelativeTimeSource.Game, RelativeTimeBasis.SameGcd, "5.00"), (ice.TimeSource, ice.Basis, Ratio(ice, 1)));
    }

    // ---- ルールの検証 ----
    [Theory]
    [InlineData("""{"id":"x","jobs":[25],"state":"none","baseline":{"series":[147]},"actions":[{"series":[162]}],"evidence":"e"}""", "属性状態の定義がない")]
    [InlineData("""{"id":"x","jobs":[31],"state":"astralFire","baseline":{"series":[147]},"actions":[{"series":[162]}],"evidence":"e"}""", "属性状態の定義がない")]
    [InlineData("""{"id":"x","jobs":[25],"baseline":{"series":[147]},"actions":[{"series":[162],"constraints":["changesState"]}],"evidence":"e"}""", "属性状態のないルール")]
    [InlineData("""{"id":"x","jobs":[25],"state":"astralFire","baseline":{"series":[147]},"actions":[{"series":[162],"instant":{"level":0,"trait":461}}],"evidence":"e"}""", "詠唱時間をなくす特性")]
    [InlineData("""{"id":"x","jobs":[25],"state":"astralFire","baseline":{"series":[147]},"actions":[{"series":[162]}],"evidence":"e"},{"id":"y","jobs":[25],"state":"astralFire","baseline":{"series":[147]},"actions":[{"series":[162]}],"evidence":"e"}""", "同じ技を2つのルール")]
    [InlineData("""{"id":"x","jobs":[25],"state":"astralFire","baseline":{"series":[147]},"actions":[{"series":[162]}],"evidence":"e"}""", null)]
    public void ElementalRules_AreValidated(string rules, string? issue)
    {
        const string State = """{"id":"astralFire","text":"Astral Fire","job":25,"levels":[{"level":1,"trait":296,"stacks":1,"fire":1.4,"ice":0.9}],"sharedTrait":460,"sharedLevel":56,"evidence":"e"}""";
        var parsed = RelativeRuleSet.Parse($$"""{"schemaVersion":1,"states":[{{State}}],"rules":[{{rules}}]}""");
        Assert.Equal(issue != null, parsed.Issues.Any(i => i.Contains(issue ?? string.Empty, StringComparison.Ordinal)));
        Assert.NotEmpty(RelativeRuleSet.Parse($$"""{"schemaVersion":1,"states":[{{State.Replace("\"evidence\":\"e\"", "\"evidence\":\"\"", StringComparison.Ordinal)}}],"rules":[]}""").Issues);
    }

    // ---- 表示 ----
    [Fact]
    public void BlackMage_Normal()
    {
        var foul = Lines(ResxLocalizer.Japanese, Foul, BlackMage);
        Assert.Contains("ハイファイラ比（同じ時間あたり、アストラルファイア最大3スタック時）：3体 3.33倍、5体 3.20倍", foul);
        Assert.Contains("フリーズ比（アンブラルブリザードの効果中）：3体 4.17倍、5体 4.00倍", foul);
        var english = Lines(ResxLocalizer.English, Foul, BlackMage);
        Assert.Contains("vs High Fire II (per same time; at maximum Astral Fire, 3 stacks): 3.33× (3 targets), 3.20× (5 targets)", english);
        Assert.Contains("vs Freeze (while under Umbral Ice): 4.17× (3 targets), 4.00× (5 targets)", english);
        Assert.DoesNotContain(foul, l => l.Contains("属性状態", StringComparison.Ordinal) || l.Contains("比較用の基準", StringComparison.Ordinal));
    }

    /// <summary>詳細表示は、比較対象、スタック数ごとの倍率、補正、行動時間、式、根拠、基準の位置づけを書く。</summary>
    [Fact]
    public void BlackMage_Detailed()
    {
        var flare = Lines(ResxLocalizer.Japanese, Flare, BlackMage, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("アストラルファイアの効果中のハイファイラを1.00とした相対威力（同じ対象数、範囲はすべての敵に命中）", flare);
        Assert.Contains(" ・1〜3スタック: 1体 2.88、2体 2.45、3体 2.30、4体 2.23、5体 2.19", flare);
        Assert.Contains(" ・式（3スタック）: ((240 + 168×(N-1))×1.8) ÷ (100×N×1.8×0.83回分)", flare);
        Assert.Contains(" ・威力補正: どちらも火属性なので、どのスタック数でも相殺される", flare);
        Assert.Contains(flare, l => l.StartsWith(" ・補正の根拠: 特性「極性マスタリー」、「極性マスタリーII」、「極性マスタリーIII」の説明文", StringComparison.Ordinal) && l.Contains("エノキアン", StringComparison.Ordinal));
        Assert.Contains(" ・行動時間: フレア 2.5秒（詠唱2秒）、ハイファイラ 3秒（詠唱3秒）。シートの値", flare);
        Assert.Contains(" ・基準の前提: 比較用の基準。攻略手順では省くレベルがあり、推奨スキル回しの基本技とは限らない", flare);
        Assert.DoesNotContain("相対威力の共通事項", flare); // 状態が1つなら分けない

        // 開発者表示は、まとめずに全スタック数の値を残す。
        var developer = Lines(ResxLocalizer.Japanese, Flare, BlackMage, mode: TooltipDisplayMode.Developer);
        Assert.All([1, 2, 3], n => Assert.Single(developer, l => l.Contains($"blm-astral-fire({n})", StringComparison.Ordinal)));
        Assert.Contains(developer, l => l.StartsWith(" ・多数の対象: ", StringComparison.Ordinal));
    }

    // ---- スタック数 ----
    /// <summary>
    /// 有効レベルで取り得るスタック数ごとの倍率。補正と詠唱時間短縮は、それぞれのスタック数の値を使う。
    /// 詠唱が半分になるのは3スタックだけなので、1・2スタックの反対属性は詠唱3秒が行動時間になる。
    /// </summary>
    [Theory]
    [InlineData(Foul, "astralFire", 100, "3=4.00|2=4.50|1=5.14")] // 600 ÷ (100×1.8、1.6、1.4 × 2.5/3)
    [InlineData(Foul, "umbralIce", 100, "123=5.00")]
    [InlineData(Flare, "astralFire", 100, "123=2.88")]
    [InlineData(FlareStar, "astralFire", 100, "123=6.00")]
    [InlineData(HighBlizzardII, "astralFire", 100, "3=0.47|2=0.50|1=0.64")] // 70÷150、80÷160、90÷140
    [InlineData(HighBlizzardII, "umbralIce", 100, "123=0.69")]
    [InlineData(HighFireII, "umbralIce", 100, "3=0.58|2=0.56|1=0.63")] // 70÷120、80÷(120×1.2)、90÷(120×1.2)
    [InlineData(HighThunderII, "astralFire", 100, "3=0.67|2=0.75|1=0.86")]
    [InlineData(HighThunderII, "umbralIce", 100, "123=0.83")]
    [InlineData(BlizzardII, "astralFire", 19, "1=0.64")] // 習得レベルの境界
    [InlineData(BlizzardII, "astralFire", 20, "2=0.50|1=0.64")]
    [InlineData(BlizzardII, "astralFire", 34, "2=0.50|1=0.64")]
    [InlineData(BlizzardII, "astralFire", 35, "3=0.47|2=0.50|1=0.64")]
    [InlineData(FireII, "umbralIce", 19, "1=0.90")]
    [InlineData(FireII, "umbralIce", 34, "2=0.80|1=0.90")]
    [InlineData(FireII, "umbralIce", 35, "3=0.84|2=0.80|1=0.90")]
    public void BlackMage_Stacks(uint id, string state, int level, string expected)
    {
        var r = BlackMageOf(id, state, level)!;
        Assert.Equal(expected, string.Join("|", r.StackGroups.Select(g => $"{string.Concat(g.Stacks)}={Ratio(g.Results[0], 1)}")));
        Assert.Equal(r.StackGroups.Count > 1, r.Constraints.Contains(RelativeConstraint.StackDependent));
        Assert.Equal(RelativeRules.States.Single(s => s.Id == state).At(level)!.Stacks, r.State!.Stacks); // 元の結果は最大スタック
        Assert.Equal(Enumerable.Range(1, r.State.Stacks - 1).Reverse(), r.LowerStacks.Select(l => l.State!.Stacks));
    }

    /// <summary>1・2スタックでは詠唱が短くならない。補正も下位の特性の値になる。</summary>
    [Fact]
    public void BlackMage_LowerStacks_UseTheirOwnModifiersAndCast()
    {
        var r = BlackMageOf(HighBlizzardII, "astralFire")!;
        Assert.Equal((1.5m, true, 2.5m), (r.State!.ActionCastSeconds, r.State.ActionCastHalved, r.ActionSeconds!.Value));
        Assert.Equal([(0.8m, 1.6m, 458u), (0.9m, 1.4m, 296u)], r.LowerStacks.Select(l => (l.State!.ActionFactor, l.State.BaselineFactor, l.State.Trait)));
        Assert.All(r.LowerStacks, l => Assert.Equal((3m, false, 3m), (l.State!.ActionCastSeconds, l.State.ActionCastHalved, l.ActionSeconds!.Value)));
        Assert.Empty(RelativeOf(3550, 21).LowerStacks); // 属性状態のないジョブ
        Assert.Empty(RelativeOf(3550, 21).StackGroups);
    }

    /// <summary>まとめるのは、対象数ごとの計算値がすべて同じ場合だけ。表示の丸めで同じに見えるだけならまとめない。</summary>
    [Fact]
    public void BlackMage_StackGroups_CompareExactValues()
    {
        var foul = BlackMageOf(Foul, "umbralIce")!;
        RelativePotencyResult Scaled(RelativePotencyResult r, decimal by) => r with { Scenarios = [.. r.Scenarios.Select(s => s with { Action = s.Action.Scale(by) })] };
        var nearly = foul with { LowerStacks = [Scaled(foul.LowerStacks[0], 1.0001m), foul.LowerStacks[1]] };
        Assert.Equal(Ratio(nearly, 1), Ratio(nearly.LowerStacks[0], 1));
        Assert.Equal(["13", "2"], nearly.StackGroups.Select(g => string.Concat(g.Stacks)));
    }

    /// <summary>通常表示は、スタック数で変わるときだけ最大スタック時の値だと書く。行は増やさない。</summary>
    [Fact]
    public void BlackMage_Normal_StatesTheMaximumOnlyWhenItMatters()
    {
        Assert.Contains("フリーズ比（アンブラルブリザード最大3スタック時）：0.58倍", Lines(ResxLocalizer.Japanese, HighFireII, BlackMage));
        Assert.Contains("ハイファイラ比（同じ時間あたり、アストラルファイアの効果中）：3体 2.30倍、5体 2.19倍", Lines(ResxLocalizer.Japanese, Flare, BlackMage));
        Assert.Contains("ファイラ比（同じ時間あたり、アストラルファイア最大2スタック時）：", Lines(ResxLocalizer.Japanese, ThunderII, BlackMage, 34));
        Assert.Contains("ファイラ比（アストラルファイアの効果中）：0.64倍", Lines(ResxLocalizer.Japanese, BlizzardII, BlackMage, 19)); // 1スタックだけ
        Assert.Contains("vs Freeze (at maximum Umbral Ice, 3 stacks): 0.58×", Lines(ResxLocalizer.English, HighFireII, BlackMage));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, Foul, BlackMage), l => l.StartsWith(" ・", StringComparison.Ordinal));
    }

    /// <summary>最大でないスタック数は、1行ずつの追加だけで書く。補正と、違うときだけ行動時間を添える。</summary>
    [Fact]
    public void BlackMage_Detailed_StackRows()
    {
        var foul = Lines(ResxLocalizer.Japanese, Foul, BlackMage, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・3スタック（最大）: 1体 4.00、2体 3.50、3体 3.33、4体 3.25、5体 3.20", foul);
        Assert.Contains(" ・1スタック: 1体 5.14、2体 4.50、3体 4.29、4体 4.18、5体 4.11（補正 ×1 対 ×1.4）", foul);
        Assert.Contains(" ・1〜3スタック: 1体 5.00、2体 4.38、3体 4.17、4体 4.06、5体 4.00", foul);
        Assert.Contains(" ・威力補正（3スタック）: ファウル（無属性）×1、ハイファイラ（火属性）×1.8", foul);

        var blizzard = Lines(ResxLocalizer.Japanese, HighBlizzardII, BlackMage, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・3スタック（最大）: 0.47（対象数によらない）", blizzard);
        Assert.Contains(" ・1スタック: 0.64（補正 ×0.9 対 ×1.4、行動時間 3秒 対 3秒）", blizzard);
        Assert.Contains(" ・行動時間（3スタック）: ハイブリザラ 2.5秒（詠唱1.5秒、反対の属性なので半分）、ハイファイラ 3秒（詠唱3秒）。シートの値", blizzard);

        Assert.Contains(" ・2スタック: 着弾のみ 0.75、継続ダメージ完走時 3.15（補正 ×1 対 ×1.6）", Lines(ResxLocalizer.Japanese, HighThunderII, BlackMage, mode: TooltipDisplayMode.Detailed));
        var english = Lines(ResxLocalizer.English, HighBlizzardII, BlackMage, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("Relative potency with High Fire II under Astral Fire as 1.00 (same number of targets; AoE hits every enemy)", english);
        Assert.Contains(" ・3 stacks (maximum): 0.47 (any number of targets)", english);
        Assert.Contains(" ・1 stack: 0.64 (modifiers ×0.9 vs ×1.4; action time 3s vs 3s)", english);
        Assert.Contains(" ・1-3 stacks: 0.69 (any number of targets)", english);
        Assert.Contains("Common to the relative potencies above", english);
    }

    /// <summary>2つの状態に共通の行は一度だけ書き、片方だけの制約は、その状態の下に残す。</summary>
    [Theory]
    [InlineData(Foul)]
    [InlineData(HighThunderII)]
    [InlineData(HighBlizzardII)]
    public void BlackMage_Detailed_SharedRowsAppearOnce(uint id)
    {
        foreach (var localizer in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
        {
            var lines = Lines(localizer, id, BlackMage, mode: TooltipDisplayMode.Detailed).ToList();
            Assert.DoesNotContain(lines.Where(l => l.StartsWith(" ・", StringComparison.Ordinal)).GroupBy(l => l), g => g.Count() > 1);
        }

        var japanese = Lines(ResxLocalizer.Japanese, id, BlackMage, mode: TooltipDisplayMode.Detailed).ToList();
        var (ice, common) = (japanese.FindIndex(l => l.StartsWith("アンブラルブリザードの効果中の", StringComparison.Ordinal)), japanese.IndexOf("相対威力の共通事項"));
        Assert.True(ice > 0 && common > ice);
        Assert.All([" ・比べ方: ", " ・補正の根拠: ", " ・計算範囲: 使える回数", " ・前提: "], start =>
            Assert.True(Assert.Single(japanese.Index(), l => l.Item.StartsWith(start, StringComparison.Ordinal)).Index > common));
        var changes = japanese.FindIndex(l => l.StartsWith(" ・成立条件: この技で属性状態が変わる", StringComparison.Ordinal));
        Assert.Equal(id == HighBlizzardII, changes >= 0 && changes < ice);
    }

    // ---- 診断 JSON ----
    [Fact]
    public void BlackMage_Diagnostic_KeepsTheState()
    {
        List<JsonElement> Of(uint id, int job) => [.. JsonSerializer
            .SerializeToElement(PerformanceDiagnostic.From(Analyzer().Analyze(id, ComparisonContext.ForLevel(job, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("relative").EnumerateArray()];

        var foul = Of(Foul, BlackMage);
        Assert.Equal(["blm-astral-fire", "blm-umbral-ice"], foul.Select(r => r.GetProperty("ruleId").GetString()));
        var state = foul[0].GetProperty("state");
        Assert.Equal(("astralFire", 3, 459u), (state.GetProperty("id").GetString(), state.GetProperty("stacks").GetInt32(), state.GetProperty("trait").GetUInt32()));
        Assert.Equal(("unaspected", 1m), (state.GetProperty("actionAspect").GetString(), state.GetProperty("actionFactor").GetDecimal()));
        Assert.Equal(("fire", 1.8m, 3m), (state.GetProperty("baselineAspect").GetString(), state.GetProperty("baselineFactor").GetDecimal(), state.GetProperty("baselineCastSeconds").GetDecimal()));

        // 倍率が同じでまとめて表示する技でも、スタック数ごとの全項目を残す。
        Assert.Equal([2, 1], foul[0].GetProperty("lowerStacks").EnumerateArray().Select(l => l.GetProperty("state").GetProperty("stacks").GetInt32()));
        var lower = foul[1].GetProperty("lowerStacks").EnumerateArray().ToList();
        Assert.Equal(2, lower.Count);
        Assert.All(lower, l => Assert.Equal(5m, l.GetProperty("scenarios")[0].GetProperty("rows")[0].GetProperty("ratio").GetDecimal()));
        Assert.Empty(Assert.Single(Of(3550, 21)).GetProperty("lowerStacks").EnumerateArray());
        Assert.True(!Assert.Single(Of(3550, 21)).TryGetProperty("state", out var none) || none.ValueKind == JsonValueKind.Null);
    }
}
