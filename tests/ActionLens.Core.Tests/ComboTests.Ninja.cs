// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 忍者の基本コンボの、忍気を含めた比較。消費技(六道輪廻、口寄せの術・大蝦蟇)はアビリティなので、GCD の合間に使い、GCD は増やさない。
/// 命水、秘技、分身の術、月影雷獣の忍気、バフは含めない。値はすべて 2026.11.25 のゲームデータ。
/// </summary>
public sealed partial class ComboTests
{
    private const int NinjaJob = 30;
    private const uint Bhavacakra = 7402, HellfrogMedium = 7401, HakkeMujinsatsu = 16488, AeolianEdge = 2255;

    /// <summary>
    /// Lv100: 単体は1コンボ(9GCD)で忍気75、範囲は1コンボ(2GCD)で10。消費は50。1周は単体 コンボ2回(18GCD)+消費技3回、範囲 コンボ5回(10GCD)+消費技1回。
    /// 消費技は GCD に数えない。単体 (7080+3S)/18、範囲 (1100N+S)/10。消費技は1体で六道輪廻(400)、2体以上で口寄せの術・大蝦蟇(250N)。
    /// 4体 560 対 540、5体 601.67 対 675 で5体以上(直接威力は4体以上)。
    /// </summary>
    [Fact]
    public void NinjaNinki_Lv100_AbilitiesAddNoGcd()
    {
        var g = Gauge("nin-basic");
        Assert.True(g.IsDetermined);
        Assert.Equal(GaugeSpenderKind.Ability, g.SpenderKind);
        Assert.Equal((50, 75, 10), (g.Cost, g.SingleGain, g.AreaGain));
        Assert.Equal((2, 3, 5, 1), (g.SingleCombos, g.SingleSpenders, g.AreaCombos, g.AreaSpenders));
        Assert.Equal([Bhavacakra, HellfrogMedium], g.Spenders.Select(s => s.ActionId));
        Assert.Equal(18, g.Table!.Rows[0].SingleDivisor);
        Assert.Equal(10, g.Table.Rows[0].AreaDivisor);
        Assert.Equal(
            [(1, 460m, 150m), (2, 476.67m, 270m), (3, 518.33m, 405m), (4, 560m, 540m), (5, 601.67m, 675m)],
            Averages(g, 5));
        Assert.Equal(5, g.Table.FirstHigher);
        Assert.Equal([Bhavacakra, HellfrogMedium, HellfrogMedium], g.SpenderAt.Take(3));
        Assert.Equal(4, Evaluate("nin-basic").Pairs[0].PerGcd.FirstHigher);
    }

    /// <summary>
    /// 忍気を得るのは Lv62(手裏剣術) から。Lv61 以下はゲージを得ないので、直接威力の比較のまま(「直接威力のみ」の印も付けない)。
    /// Lv62〜67 は口寄せの術・大蝦蟇だけ、Lv68 から六道輪廻。獲得量は Lv78(+60)と Lv84(+75)で増える。
    /// </summary>
    [Theory]
    [InlineData(61, null, 0)]
    [InlineData(62, 3, 45)]
    [InlineData(67, 3, 45)]
    [InlineData(68, 3, 45)]
    [InlineData(78, 3, 60)]
    [InlineData(83, 3, 60)]
    [InlineData(84, 4, 75)]
    [InlineData(93, 4, 75)]
    [InlineData(94, 5, 75)]
    public void NinjaNinki_LevelSync(int level, int? firstHigher, int singleGain)
    {
        var g = Gauge("nin-basic", level);
        Assert.Equal(firstHigher, g.Table?.FirstHigher);
        Assert.Equal(singleGain, g.SingleGain);
        Assert.Equal(level >= 68 ? [Bhavacakra, HellfrogMedium] : level >= 62 ? [HellfrogMedium] : [], g.Spenders.Select(s => s.ActionId));
        if (level < 62)
        {
            Assert.Equal([GaugeReason.NoGain], g.Reasons);
            Assert.False(g.Failed);
            Assert.DoesNotContain(ComboLines(HakkeMujinsatsu, NinjaJob, level: level), l => l.Contains("直接威力のみ", StringComparison.Ordinal));
        }
    }

    /// <summary>命水の効果中の六道輪廻(550)は使わない。説明文の通常の威力(400)だけ。</summary>
    [Fact]
    public void NinjaNinki_MeisuiIsNotIncluded()
    {
        var g = Gauge("nin-basic");
        Assert.Equal(400, g.Spenders.Single(s => s.ActionId == Bhavacakra).Component.Value);
    }

    /// <summary>消費技の片方だけ消費量を読めなくなったら、残りの消費技だけで比べず、計算しない。通常表示は直接威力の結論に「直接威力のみ」。</summary>
    [Theory]
    [InlineData(Bhavacakra)]
    [InlineData(HellfrogMedium)]
    public void NinjaNinki_OneSpenderUnresolved_IsDirectOnly(uint changed)
    {
        var change = (ActionFacts f) => f.Id == changed
            ? DescriptionData.Replace(f, "Ninki Gauge Cost:", "Ninki Price:")
            : f;
        var g = Gauge("nin-basic", change: change);
        Assert.Equal([GaugeReason.Unresolved], g.Reasons);
        Assert.Contains(new GaugeExcluded(changed, GaugeExclusion.Unresolved), g.Excluded);
        Assert.Equal(["範囲コンボ：4体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD、直接威力のみ）"], ComboLinesChanged(HakkeMujinsatsu, NinjaJob, change));
    }

    /// <summary>アビリティの消費技として指定した技が GCD を消費するなら、含めない(意図した除外で、残りの技で比べる)。</summary>
    [Fact]
    public void NinjaNinki_GcdSpender_IsExcludedInAbilityMode()
    {
        var change = (ActionFacts f) => f.Id == HellfrogMedium ? f with { CooldownGroup = 58, Recast100ms = 25 } : f;
        var g = Gauge("nin-basic", change: change);
        Assert.True(g.IsDetermined);
        Assert.Contains(new GaugeExcluded(HellfrogMedium, GaugeExclusion.GlobalCooldown), g.Excluded);
        Assert.Equal([Bhavacakra], g.Spenders.Select(s => s.ActionId));
    }

    /// <summary>診断 JSON の消費技の種類。アビリティの消費技は "ability"、GCD の消費技は "weaponskill"。</summary>
    [Fact]
    public void NinjaNinki_Json_HasSpenderKind()
    {
        var json = System.Text.Json.JsonSerializer.SerializeToElement(
            Analyzer().Analyze(HakkeMujinsatsu, ComparisonContext.ForLevel(NinjaJob, 100))!.Combos.Select(Diagnostics.ComboDiagnostic.From).ToList(), Diagnostics.ActionDiagnostics.JsonOptions);
        Assert.Equal("ability", json[0].GetProperty("singles")[0].GetProperty("gauge").GetProperty("spenderKind").GetString());
        var gnb = System.Text.Json.JsonSerializer.SerializeToElement(
            Analyzer().Analyze(16137, ComparisonContext.ForLevel(Gunbreaker, 100))!.Combos.Select(Diagnostics.ComboDiagnostic.From).ToList(), Diagnostics.ActionDiagnostics.JsonOptions);
        Assert.Equal("weaponskill", gnb[0].GetProperty("singles")[0].GetProperty("gauge").GetProperty("spenderKind").GetString());
    }

    /// <summary>詳細表示の、アビリティの消費技の前提と1周(GCD 数に消費技を数えない)。日本語と英語。</summary>
    [Fact]
    public void NinjaNinki_Display_JapaneseAndEnglish()
    {
        Assert.Equal(
            [
                "範囲コンボ（範囲はすべての敵に命中時・忍気を消費技で使う場合の平均威力/GCD）：",
                " ・土遁の術の効果中（幻影野槌も全対象に命中）: 4体以上で単体コンボより高威力（3体では僅差）",
                " ・土遁の術の効果なし: 5体以上で単体コンボより高威力",
            ],
            ComboLines(HakkeMujinsatsu, NinjaJob));

        var detailed = ComboLines(HakkeMujinsatsu, NinjaJob, TooltipDisplayMode.Detailed);
        Assert.Contains(" ・前提: コンボで得た忍気を六道輪廻/口寄せの術・大蝦蟇で使い切る（消費技はアビリティなので、GCDの合間に使いGCDは増やさない）", detailed);
        Assert.Contains(" ・単体: コンボ2回＝18GCD（合間に消費技3回）", detailed);
        Assert.Contains(" ・範囲: コンボ5回＝10GCD（合間に消費技1回）", detailed);
        Assert.Contains(" ・5体時: 範囲675 対 単体601.67", detailed);
        Assert.Contains(" ・消費技: 1体 六道輪廻、2体以上 口寄せの術・大蝦蟇", detailed);

        var english = ComboLines(AeolianEdge, NinjaJob, TooltipDisplayMode.Detailed, loc: ResxLocalizer.English);
        Assert.Contains(" •Premise: all Ninki Gauge from the combos spent on Bhavacakra/Hellfrog Medium (abilities used between GCDs; no GCDs added)", english);
        Assert.Contains(" •Single: combo ×2 = 18 GCD (spender ×3 between GCDs)", english);
        Assert.Contains(" •Spender: 1 target: Bhavacakra; 2+ targets: Hellfrog Medium", english);
    }

    // ---- 土遁の術の効果中の幻影野槌 ----

    private const uint Doton = 2270, HollowNozuchi = 25776;

    /// <summary>
    /// Lv100、土遁の術の効果中: 幻影野槌(70、範囲)は八卦無刃殺をコンボで実行すると発生する(範囲コンボ1回に1回、単体コンボでは発生しない)。
    /// 範囲の1周(コンボ5回)に 5×70N を加え、(1100N + 350N + S)/10。3体 510 対 518.33(差 1.6%、僅差)、4体 680 対 560 で4体以上。
    /// 土遁の術自体の継続ダメージは、どちらのコンボでも同じなので含めない。土遁の術の効果なしの結論(5体以上)は変えない。
    /// </summary>
    [Fact]
    public void NinjaNozuchi_Lv100_FourTargetsWithDoton()
    {
        var g = Gauge("nin-basic");
        Assert.Equal(5, g.Table!.FirstHigher);
        Assert.Equal([], g.NearTieTargets);
        var x = Assert.Single(g.Extras);
        Assert.Equal((HollowNozuchi, Doton, 70, true), (x.ActionId, x.RequiresActionId, x.Component.Value, x.HitsMultipleTargets));
        Assert.Equal((0, 1), (x.SingleUses, x.AreaUses));
        Assert.Equal(4, x.Table.FirstHigher);
        Assert.Equal([3], x.NearTieTargets);
        Assert.Equal(
            [(1, 460m, 185m), (2, 476.67m, 340m), (3, 518.33m, 510m), (4, 560m, 680m)],
            x.Table.Rows.Take(4).Select(r => (r.Targets, decimal.Round(r.SingleAverage, 2), decimal.Round(r.AreaAverage, 2))));
        Assert.False(g.ExtraUnresolved);
    }

    /// <summary>
    /// レベル同期: 幻影野槌は Lv86 から(Lv85 以下は追加攻撃なしの比較だけ)。Lv86〜93 は効果中3体以上・効果なし4体以上、Lv94 以上は4体以上・5体以上。
    /// </summary>
    [Theory]
    [InlineData(85, null, 4)]
    [InlineData(86, 3, 4)]
    [InlineData(93, 3, 4)]
    [InlineData(94, 4, 5)]
    [InlineData(100, 4, 5)]
    public void NinjaNozuchi_LevelSync(int level, int? withDoton, int without)
    {
        var g = Gauge("nin-basic", level);
        Assert.Equal(without, g.Table!.FirstHigher);
        Assert.Equal(withDoton, g.Extras.SingleOrDefault()?.Table.FirstHigher);
        var normal = ComboLines(HakkeMujinsatsu, NinjaJob, level: level);
        Assert.Equal(withDoton != null, normal.Any(l => l.Contains("土遁の術の効果中", StringComparison.Ordinal)));
    }

    /// <summary>幻影野槌の威力を読めなければ、土遁の術の効果中の比較だけを計算せず(残りで補わない)、効果なしの比較は残す。</summary>
    [Fact]
    public void NinjaNozuchi_Unresolved_KeepsTheResultWithoutDoton()
    {
        var change = (ActionFacts f) => f.Id == HollowNozuchi
            ? DescriptionData.Replace(f, "with a potency of 70", "with some potency")
            : f;
        var g = Gauge("nin-basic", change: change);
        Assert.True(g.IsDetermined);
        Assert.True(g.ExtraUnresolved);
        Assert.Empty(g.Extras);
        Assert.Equal(5, g.Table!.FirstHigher);
        Assert.Equal(
            ["範囲コンボ：5体以上で単体コンボより高威力（範囲はすべての敵に命中時・忍気を消費技で使う場合の平均威力/GCD・土遁の術の効果中は計算できない）"],
            ComboLinesChanged(HakkeMujinsatsu, NinjaJob, change));
    }

    /// <summary>詳細表示: 効果中の結論を先に、前提(全対象に命中、発生する回数)と、効果なしの結論、継続ダメージを含めない注記。日本語と英語。</summary>
    [Fact]
    public void NinjaNozuchi_Display_JapaneseAndEnglish()
    {
        var detailed = ComboLines(HakkeMujinsatsu, NinjaJob, TooltipDisplayMode.Detailed);
        Assert.Contains("基本コンボ（忍気を消費技で使う場合）：土遁の術の効果中は4体以上で範囲優位（3体では僅差）", detailed);
        Assert.Contains(" ・土遁の術の効果中: 幻影野槌（威力70）が範囲コンボ1回に1回発生し（単体コンボでは発生しない）、範囲内のすべての敵に命中する場合", detailed);
        Assert.Contains(" ・4体時: 範囲680 対 単体560", detailed);
        Assert.Contains(" ・土遁の術の効果なし: 5体以上で範囲優位", detailed);
        Assert.Contains(" ・5体時: 範囲675 対 単体601.67", detailed);
        Assert.Contains("土遁の術自体の継続ダメージは、どちらのコンボを選んでも同じなので含めない。敵が土遁の術の範囲から離れると、「土遁の術の効果なし」の結果になる。", detailed);
        Assert.Contains("基本コンボ（ゲージの消費を含まない直接威力）：4体以上で範囲優位", detailed);

        var english = ComboLines(AeolianEdge, NinjaJob, loc: ResxLocalizer.English);
        Assert.Equal(
            [
                "AoE combo (AoE hits every enemy, average potency per GCD with Ninki Gauge spent on spenders):",
                " •While Doton is active (Hollow Nozuchi hits every enemy): higher potency than single-target combo with 4+ targets (close at 3 targets)",
                " •Without Doton: higher potency than single-target combo with 5+ targets",
            ],
            english);

        var developer = ComboLines(HakkeMujinsatsu, NinjaJob, TooltipDisplayMode.Developer);
        Assert.Contains(developer, l => l.StartsWith("追加攻撃 幻影野槌 70（前提 土遁の術）: 発生 単体0回/範囲1回", StringComparison.Ordinal));
        Assert.Contains("僅差（大きいほうの2%以下）: 3", developer);
    }

    /// <summary>診断 JSON: 追加攻撃の比較(extras)と僅差の対象数(nearTieTargets)。追加攻撃のない比較(table)は変えない。</summary>
    [Fact]
    public void NinjaNozuchi_Json_HasExtrasAndNearTie()
    {
        var json = System.Text.Json.JsonSerializer.SerializeToElement(
            Analyzer().Analyze(HakkeMujinsatsu, ComparisonContext.ForLevel(NinjaJob, 100))!.Combos.Select(Diagnostics.ComboDiagnostic.From).ToList(), Diagnostics.ActionDiagnostics.JsonOptions);
        var gauge = json[0].GetProperty("singles")[0].GetProperty("gauge");
        Assert.Equal(5, gauge.GetProperty("table").GetProperty("firstHigher").GetInt32());
        Assert.Equal(0, gauge.GetProperty("nearTieTargets").GetArrayLength());
        var extra = gauge.GetProperty("extras")[0];
        Assert.Equal(HollowNozuchi, extra.GetProperty("actionId").GetUInt32());
        Assert.Equal(Doton, extra.GetProperty("requiresActionId").GetUInt32());
        Assert.Equal(4, extra.GetProperty("table").GetProperty("firstHigher").GetInt32());
        Assert.Equal(3, extra.GetProperty("nearTieTargets")[0].GetInt32());
        Assert.False(gauge.GetProperty("extraUnresolved").GetBoolean());

        // 僅差を指定しないルールでは null。
        var gnb = System.Text.Json.JsonSerializer.SerializeToElement(
            Analyzer().Analyze(16137, ComparisonContext.ForLevel(Gunbreaker, 100))!.Combos.Select(Diagnostics.ComboDiagnostic.From).ToList(), Diagnostics.ActionDiagnostics.JsonOptions);
        var gnbGauge = gnb[0].GetProperty("singles")[0].GetProperty("gauge");
        Assert.True(!gnbGauge.TryGetProperty("nearTieTargets", out var n) || n.ValueKind == System.Text.Json.JsonValueKind.Null);
    }

    /// <summary>
    /// 条件ごとの結論は、対象数と僅差の対象数がどちらも同じときだけ1行にまとめる。幻影野槌を威力5にすると、どちらも5体以上だが、
    /// 効果中だけ4体が僅差(550 対 560)になるので、2行に分ける。効果なしの結果は変えない。
    /// </summary>
    [Fact]
    public void NinjaNozuchi_SameTargetsButDifferentNearTie_IsSplit()
    {
        var change = (ActionFacts f) => f.Id == HollowNozuchi
            ? DescriptionData.Replace(f, "with a potency of 70", "with a potency of 5")
            : f;
        var g = Gauge("nin-basic", change: change);
        var x = Assert.Single(g.Extras);
        Assert.Equal((5, 5), (g.Table!.FirstHigher, x.Table.FirstHigher));
        Assert.Equal([], g.NearTieTargets);
        Assert.Equal([4], x.NearTieTargets);
        Assert.Equal(
            [
                "範囲コンボ（範囲はすべての敵に命中時・忍気を消費技で使う場合の平均威力/GCD）：",
                " ・土遁の術の効果中（幻影野槌も全対象に命中）: 5体以上で単体コンボより高威力（4体では僅差）",
                " ・土遁の術の効果なし: 5体以上で単体コンボより高威力",
            ],
            ComboLinesChanged(HakkeMujinsatsu, NinjaJob, change));
    }
}
