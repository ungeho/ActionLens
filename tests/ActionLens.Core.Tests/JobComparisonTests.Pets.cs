// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>自身ではなく、設置物・分身・英雄の影身・召喚獣が攻撃する技の相対威力。倍率は説明文の威力の比で、補正の違いは反映しない。</summary>
public partial class JobComparisonTests
{
    private const uint EarthlyStar = 7439;
    private const uint StellarDetonation = 8324;
    private const uint PhantomKamaitachi = 25774;
    private const uint LivingShadow = 16472;
    private static readonly uint[] SummonerPetActions = [25805, 25806, 25807, 25838, 25839, 25840, 7429, 7449, 16516, 16518, 36998, 36999];

    // ---- アーサリースター ----
    /// <summary>2つの段階を別の場合として示し、合計しない。設置と起爆のどちらの技にも、同じ値を出す。基準はレベルで変わる。</summary>
    [Theory]
    [InlineData(EarthlyStar, 62, 120, "1.71", "2.58")]
    [InlineData(EarthlyStar, 82, 130, "1.58", "2.38")]
    [InlineData(EarthlyStar, 100, 140, "1.46", "2.21")]
    [InlineData(StellarDetonation, 62, 120, "1.71", "2.58")]
    [InlineData(StellarDetonation, 100, 140, "1.46", "2.21")]
    public void EarthlyStar_SeparatesStages(uint id, int level, int baseline, string early, string grown)
    {
        var r = RelativeOf(id, 33, level);
        Assert.Equal((RelativeTimeBasis.OffGcd, (decimal)baseline), (r.Basis, r.BaselinePerUse.First));
        Assert.Equal([("starEarly", 7440u, 205m), ("starGrown", 7441u, 310m)], r.Scenarios.Select(s => (s.Condition!.Id, s.Condition.ActionId, s.DirectMain!.Value)));
        Assert.Equal([early, grown], r.Scenarios.Select(s => RelativePotencyTooltipFormatter.Ratio(s.RatioAt(1))));
        Assert.All(r.Scenarios, s => Assert.True(s.IsConstant));
        Assert.Equal([RelativeConstraint.WaitNotActionTime, RelativeConstraint.DetonatedOnce, RelativeConstraint.PlacedModifierNotApplied], r.Constraints);
        Assert.Equal(PetKind.Placed, r.Pet!.Kind);
        Assert.Empty(r.Pet.Estimates);
    }

    [Fact]
    public void EarthlyStar_IsShownAsDescriptionRatio()
    {
        Assert.Contains("グラビラ1回分との比（説明文の威力、設置物の補正未反映）：", Lines(ResxLocalizer.Japanese, EarthlyStar, 33));
        Assert.Contains(" ・設置から10秒未満で起爆（ステラバースト）: 1.46倍", Lines(ResxLocalizer.Japanese, EarthlyStar, 33));
        Assert.Contains(" ・Detonated after 10s (Stellar Explosion): 2.21×", Lines(ResxLocalizer.English, StellarDetonation, 33));
        Assert.Contains(Lines(ResxLocalizer.Japanese, EarthlyStar, 33, mode: TooltipDisplayMode.Detailed), l => l.StartsWith(" ・補正: 不明", StringComparison.Ordinal));
    }

    /// <summary>詳細表示の項目名は短くし、爆発の正式名は値の側に書く。設置と起爆のどちらの技でも同じ。計算値は通常表示と同じ。</summary>
    [Theory]
    [InlineData(EarthlyStar)]
    [InlineData(StellarDetonation)]
    public void EarthlyStar_UsesShortNamesInDetail(uint id)
    {
        var lines = Lines(ResxLocalizer.Japanese, id, 33, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・10秒未満: ステラバースト 1.46（対象数によらない）", lines);
        Assert.Contains(" ・10秒経過後: ステラエクスプロージョン 2.21（対象数によらない）", lines);
        Assert.Contains(" ・10秒未満の式: (205×N) ÷ (140×N)", lines);
        Assert.Contains(" ・10秒経過後の式: (310×N) ÷ (140×N)", lines);
        Assert.DoesNotContain(lines, l => l.Contains("設置から10秒未満で起爆", StringComparison.Ordinal));

        var english = Lines(ResxLocalizer.English, id, 33, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・Within 10s: Stellar Burst: 1.46 (any number of targets)", english);
        Assert.Contains(" ・After 10s: Stellar Explosion: 2.21 (any number of targets)", english);

        // 通常表示の名前は変えない。
        Assert.Contains(" ・10秒経過後に爆発（ステラエクスプロージョン）: 2.21倍", Lines(ResxLocalizer.Japanese, id, 33));
    }

    // ---- 残影鎌鼬 ----
    /// <summary>説明文の威力の比を主な値とし、2つの資料の概算は、平均せずに別々の推定として示す。概算は Lv100 だけ。</summary>
    [Fact]
    public void PhantomKamaitachi_KeepsBothEstimatesApart()
    {
        var r = RelativeOf(PhantomKamaitachi, 30);
        Assert.Equal((RelativeTimeBasis.SameGcd, "6.36"), (r.Basis, Ratio(r, 1)));
        Assert.Equal("6.36", Ratio(r, 5));
        Assert.Equal([0.93m, 0.9m], r.Pet!.Estimates.Select(e => e.Factor));
        Assert.Equal([new RelativeOmission(25776, 2270)], r.Omitted);

        var lines = Lines(ResxLocalizer.Japanese, PhantomKamaitachi, 30, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・補正込みの推定: 5.92（×0.93。The Balance（パッチ7.4）の「約7%減」）", lines);
        Assert.Contains(" ・補正込みの推定: 5.73（×0.9。Consolegameswiki（2026-10-14編集）の「約90%」）", lines);
        Assert.Equal("基本範囲コンボ比（説明文の威力、ペット補正未反映）：6.36倍", Assert.Single(Lines(ResxLocalizer.Japanese, PhantomKamaitachi, 30), l => l.Contains('倍')));
        Assert.Contains("vs basic AoE combo (tooltip potency; pet modifier not applied): 6.36×", Lines(ResxLocalizer.English, PhantomKamaitachi, 30));
    }

    [Fact]
    public void Estimates_AreNotUsedBelowTheirLevel()
    {
        var r = RelativeOf(PhantomKamaitachi, 30, 90);
        Assert.Equal("6.36", Ratio(r, 1));
        Assert.Empty(r.Pet!.Estimates);
        Assert.DoesNotContain(RelativeConstraint.PetEstimateNotAdopted, r.Constraints);
        var lines = Lines(ResxLocalizer.Japanese, PhantomKamaitachi, 30, 90, TooltipDisplayMode.Detailed);
        Assert.Contains(lines, l => l.StartsWith(" ・補正: 不明", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("推定", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("その違いを反映していない", StringComparison.Ordinal));
    }

    // ---- 影身具現 ----
    /// <summary>5回の攻撃を、単体・範囲と減衰を分けて合計する。1体の合計と、追加対象1体の値。</summary>
    [Theory]
    [InlineData(80, 1700, 680, 130)]
    [InlineData(87, 1700, 680, 130)]
    [InlineData(88, 2100, 840, 130)]
    [InlineData(90, 2250, 847.5, 130)]
    [InlineData(99, 2250, 847.5, 140)]
    [InlineData(100, 2450, 1312.5, 140)]
    public void LivingShadow_SumsEveryAttack(int level, decimal main, decimal additional, decimal baseline)
    {
        var r = RelativeOf(LivingShadow, 32, level);
        var s = Assert.Single(r.Scenarios);
        Assert.Equal((RelativeTimeBasis.OffGcd, RelativeScenarioKind.FullSequence), (r.Basis, s.Kind));
        Assert.Null(r.ActionSeconds); // 22秒の活動時間を、行動時間として使わない
        Assert.Equal(5, s.Hits.Count);
        Assert.Equal((main, additional, main, additional), (s.DirectMain!.Value, s.DirectAdditional!.Value, s.Hits.Sum(h => h.Main), s.Hits.Sum(h => h.Additional)));
        foreach (var n in new[] { 1, 2, 3, 8 })
        {
            Assert.Equal((main + (additional * (n - 1))) / (baseline * n), s.RatioAt(n));
        }
    }

    [Fact]
    public void LivingShadow_AttacksChangeByTrait()
    {
        uint[] Attacks(int level) => [.. RelativeOf(LivingShadow, 32, level).Scenarios[0].Hits.Select(h => h.ActionId)];
        Assert.Equal([17904u, 17907, 17908, 17909, 17915], Attacks(80));
        Assert.Equal(Attacks(80), Attacks(89));
        Assert.Equal([17904u, 25881, 17908, 17909, 17915], Attacks(90));
        Assert.Equal([17904u, 25881, 17908, 17909, 36933], Attacks(100));

        var hits = RelativeOf(LivingShadow, 32).Scenarios[0].Hits;
        Assert.Equal([new(17904, 420, 420), new(25881, 570, 427.5m), new(17908, 420, 0), new(17909, 420, 0), new(36933, 620, 465)], hits);
        Assert.DoesNotContain(38512u, hits.Select(h => h.ActionId)); // 移動だけのシャドウストライド

        // 自身のディセスティームは、別の技としての比較のまま。
        Assert.Contains(RelativeConstraint.GrantedAttackNotIncluded, RelativeOf(LivingShadow, 32).Constraints);
        Assert.DoesNotContain(RelativeConstraint.GrantedAttackNotIncluded, RelativeOf(LivingShadow, 32, 99).Constraints);
        Assert.Null(RelativeOf(36932, 32).Pet);
    }

    [Fact]
    public void LivingShadow_ShowsAttacksAndConflictingEstimates()
    {
        Assert.Contains("基本範囲コンボ1GCD分との比（説明文の威力、ペット補正未反映、全攻撃の命中時）：3体 12.08倍、5体 11.00倍", Lines(ResxLocalizer.Japanese, LivingShadow, 32));
        var lines = Lines(ResxLocalizer.Japanese, LivingShadow, 32, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・全攻撃の命中時: 1体 17.50、2体 13.44、3体 12.08、4体 11.41、5体 11.00", lines);
        Assert.Contains(lines, l => l.StartsWith(" ・補正込みの推定: 暗黒中の自身を1.00として、1体 18.38", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith(" ・補正込みの推定: 1体 15.75", StringComparison.Ordinal));
        Assert.Contains(" ・攻撃の内訳: アビサルドレイン 420×N → シャドウブリンガー 570 + 427.5×(N-1) → 漆黒の剣 420 → ブラッドスピラー 420 → ディセスティーム 620 + 465×(N-1)", lines);
    }

    /// <summary>
    /// 暗黒中の自身と比べた推定は、条件を値の行と制約に書く。暗黒は概算に反映済みなので、×1.1 も ÷1.1 も重ねない。
    /// 条件の記載がない資料を、同じ条件として書かない。推定のないレベルでは、推定の制約を出さない。
    /// </summary>
    [Fact]
    public void LivingShadow_StatesWhatEachEstimateIsComparedWith()
    {
        var r = RelativeOf(LivingShadow, 32);
        Assert.Equal([("balanceEsteem", PetEstimateCondition.PlayerUnderDarkside), ("wikiEsteem", PetEstimateCondition.Unstated)], r.Pet!.Estimates.Select(e => (e.Id, e.Condition)));
        Assert.Contains(RelativeConstraint.PetEstimateUnderDarkside, r.Constraints);
        Assert.Equal("18.38", RelativePotencyTooltipFormatter.Ratio(r.Scenarios[0].RatioAt(1) * r.Pet.Estimates[0].Factor));

        var lines = Lines(ResxLocalizer.Japanese, LivingShadow, 32, mode: TooltipDisplayMode.Detailed);
        Assert.Single(lines, l => l.Contains("暗黒中の自身を1.00として、", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("1体 15.75", StringComparison.Ordinal) && l.Contains("暗黒の有無の記載なし", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("説明文の威力による倍率は、自身に暗黒がない場合の比", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("重ねて掛けない", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("どちらの倍率にも", StringComparison.Ordinal));
        Assert.Contains(Lines(ResxLocalizer.English, LivingShadow, 32, mode: TooltipDisplayMode.Detailed), l =>
            l.StartsWith(" ・Estimate with modifier: With your attacks under Darkside as 1.00: 1 target: 18.38", StringComparison.Ordinal));

        Assert.DoesNotContain(RelativeConstraint.PetEstimateUnderDarkside, RelativeOf(LivingShadow, 32, 99).Constraints);
        Assert.DoesNotContain(RelativeConstraint.PetEstimateUnderDarkside, RelativeOf(PhantomKamaitachi, 30).Constraints);
    }

    /// <summary>説明文から威力を読めない攻撃があれば、残りだけの合計を出さない。</summary>
    [Fact]
    public void LivingShadow_IsNotComputedWhenAnAttackIsUnreadable()
    {
        var r = RelativeOf(LivingShadow, 32, change: f => f.Id == LivingShadow
            ? DescriptionData.Replace(f, "Disesteem Potency", "Unknown Potency") : f);
        Assert.Equal([RelativeReason.NoPotency], r.Reasons);
        Assert.Empty(r.Scenarios);
    }

    // ---- 召喚士 ----
    /// <summary>GCD を使う召喚は同じ GCD として、使わないエンキンドルは GCD 外の換算として比べる。指示と攻撃本体は同じ値。</summary>
    [Theory]
    [InlineData(25805, 25849, 50, RelativeTimeBasis.SameGcd, "6.00", "4.00")]
    [InlineData(25806, 25850, 74, RelativeTimeBasis.SameGcd, "5.00", "3.33")]
    [InlineData(25838, 25852, 90, RelativeTimeBasis.SameGcd, "6.25", "4.17")]
    [InlineData(25839, 25853, 100, RelativeTimeBasis.SameGcd, "6.67", "4.44")]
    [InlineData(25840, 25854, 100, RelativeTimeBasis.SameGcd, "6.67", "4.44")]
    [InlineData(7429, 7449, 100, RelativeTimeBasis.OffGcd, "10.83", "7.22")]
    [InlineData(16516, 16518, 100, RelativeTimeBasis.OffGcd, "10.83", "7.22")]
    [InlineData(36998, 36999, 100, RelativeTimeBasis.OffGcd, "12.50", "8.33")]
    public void SummonerOrders_UseTheOrderedAttack(uint id, uint attack, int level, RelativeTimeBasis basis, string one, string three)
    {
        var r = RelativeOf(id, 27, level);
        Assert.Equal((basis, attack, one, three), (r.Basis, r.OrderedActionId, Ratio(r, 1), Ratio(r, 3)));
        Assert.Contains(RelativeConstraint.OrderedAttack, r.Constraints);
        Assert.Contains(RelativeConstraint.PetModifierNotApplied, r.Constraints);
        Assert.Empty(r.Pet!.Estimates);
        if (basis == RelativeTimeBasis.OffGcd)
        {
            var own = RelativeOf(attack, 27, level);
            Assert.Equal((0u, r.Scenarios[0].Action), (own.OrderedActionId, own.Scenarios[0].Action));
        }
    }

    /// <summary>Lv50 より前の召喚は、イフリートとタイタンが単体攻撃、ガルーダが範囲攻撃。</summary>
    [Fact]
    public void SummonerOrders_BeforeEnkindle()
    {
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 25805, 27, 49), l => l.Contains("比（", StringComparison.Ordinal));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, 25806, 27, 49), l => l.Contains("比（", StringComparison.Ordinal));
        var garuda = RelativeOf(25807, 27, 49);
        Assert.Equal((25848u, "1.00", true), (garuda.OrderedActionId, Ratio(garuda, 3), garuda.Scenarios[0].IsConstant));
    }

    [Fact]
    public void SummonerOrders_AreShownOnThePlayersAction()
    {
        Assert.Contains("トライディザスター比（説明文の威力、ペット補正未反映）：3体 4.44倍、5体 4.00倍", Lines(ResxLocalizer.Japanese, 25838, 27));
        Assert.Contains("トライディザスター1回分との比（説明文の威力、ペット補正未反映）：3体 7.22倍、5体 6.50倍", Lines(ResxLocalizer.Japanese, 7429, 27));
        Assert.Contains(" ・実行される攻撃: アク・モーン", Lines(ResxLocalizer.Japanese, 7429, 27, mode: TooltipDisplayMode.Detailed));
        Assert.Contains(" ・Ordered attack: Akh Morn", Lines(ResxLocalizer.English, 7429, 27, mode: TooltipDisplayMode.Detailed));
    }

    // ---- 共通 ----
    /// <summary>ペットの技だけに付く。ほかの技と、アヴァターの技(自身と同じとみなす)には付かない。</summary>
    [Fact]
    public void Pet_IsOnlyOnTheseActions()
    {
        uint[] expected = [EarthlyStar, StellarDetonation, PhantomKamaitachi, LivingShadow, .. SummonerPetActions];
        Assert.Equal(expected.Order(), RelativeRules.Rules.SelectMany(r => r.Actions).Where(a => a.Pet != null).SelectMany(a => a.Series).Order());
        Assert.Null(RelativeOf(24393, 39).Pet);
        Assert.Contains(RelativeConstraint.AvatarAttack, RelativeOf(24393, 39).Constraints);

        // 単独の比較対象にしない技は、対象外のまま。
        Assert.Equal([25776u, 16191, 16192, 16193, 16194, 16195, 16196], RelativeRules.Exclusions.SelectMany(e => e.Actions));
    }

    /// <summary>概算には必ず出典とパッチがある。倍率そのものには、掛けない。</summary>
    [Fact]
    public void PetEstimates_HaveSources()
    {
        Assert.Empty(RelativeRules.Issues);
        Assert.All(RelativeRules.Pets, p => Assert.NotEmpty(p.Evidence));
        Assert.All(RelativeRules.Pets.SelectMany(p => p.Estimates), e => Assert.Contains("https://", e.Source, StringComparison.Ordinal));
        var ratio = RelativeOf(PhantomKamaitachi, 30).Scenarios[0].RatioAt(1);
        Assert.Equal(700m / 110m, ratio);
    }

    [Theory]
    [InlineData("\"factor\": 0.93", "\"factor\": 0", "ninjaShadow")]
    [InlineData("\"pet\": \"ninjaShadow\"", "\"pet\": \"livingShadow\"", "nin-area")]
    [InlineData("\"pet\": \"ninjaShadow\"", "\"pet\": \"unknown\"", "nin-area")]
    [InlineData("\"level\": 90, \"attacks\"", "\"level\": 70, \"attacks\"", "drk-area")]
    [InlineData("\"text\": \"Akh Morn\"", "\"text\": \"\"", "smn-area")]
    public void PetData_IsValidated(string from, string to, string where)
    {
        var assembly = typeof(RelativeRuleSet).Assembly;
        using var reader = new StreamReader(assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("relative-potency-rules.json", StringComparison.Ordinal)))!);
        var json = reader.ReadToEnd();
        Assert.Contains(from, json, StringComparison.Ordinal);
        Assert.Contains(RelativeRuleSet.Parse(json.Replace(from, to, StringComparison.Ordinal)).Issues, i => i.Contains(where, StringComparison.Ordinal));
    }

    [Fact]
    public void PetDiagnostic_KeepsSourcesAndBreakdown()
    {
        static JsonElement Json(uint id, int job) =>
            JsonDocument.Parse(JsonSerializer.Serialize(RelativeDiagnostic.From(RelativeOf(id, job)), ActionDiagnostics.JsonOptions)).RootElement;

        var shadow = Json(LivingShadow, 32);
        Assert.Equal("pet", shadow.GetProperty("pet").GetProperty("kind").GetString());
        Assert.Equal([1.05m, 0.9m], shadow.GetProperty("pet").GetProperty("estimates").EnumerateArray().Select(e => e.GetProperty("factor").GetDecimal()));
        Assert.Equal(["playerUnderDarkside", "unstated"], shadow.GetProperty("pet").GetProperty("estimates").EnumerateArray().Select(e => e.GetProperty("condition").GetString()!));
        var hits = shadow.GetProperty("scenarios")[0].GetProperty("hits").EnumerateArray().ToList();
        Assert.Equal((5, 427.5m), (hits.Count, hits[1].GetProperty("additional").GetDecimal()));

        Assert.Equal(7449u, Json(7429, 27).GetProperty("orderedActionId").GetUInt32());
        Assert.Empty(Json(7429, 27).GetProperty("pet").GetProperty("estimates").EnumerateArray());
        var ordinary = Json(25874, 33);
        Assert.Equal((JsonValueKind.Null, 0u), (ordinary.GetProperty("pet").ValueKind, ordinary.GetProperty("orderedActionId").GetUInt32()));
    }
}
