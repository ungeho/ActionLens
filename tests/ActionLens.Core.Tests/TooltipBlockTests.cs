// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;
using Newtonsoft.Json;

namespace ActionLens.Core.Tests;

/// <summary>情報ブロックの表示設定(必須情報の保護、隠した情報の見出し・空行・用語解説、開発者表示、設定の保存)。</summary>
public partial class TooltipBlockTests
{
    private static readonly Dictionary<uint, (ActionFacts Facts, string NameJa)> Source = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(
            DescriptionData.Read("comparison_samples_source_2026.11.25.json"))
        .GetProperty("actions").EnumerateArray()
        .Select(e => (Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!, NameJa: e.GetProperty("nameJa").GetString()!))
        .ToDictionary(x => x.Facts.Id);

    private static readonly PerformanceAnalyzer Analyzer = CreateAnalyzer();

    private static readonly TooltipInfoSettings EvidenceOff = new() { ShowEvidence = false };

    private sealed class Catalog : IActionCatalog
    {
        public ActionFacts? Find(uint actionId) => Source.TryGetValue(actionId, out var s) ? s.Facts : null;
    }

    private static PerformanceAnalyzer CreateAnalyzer()
    {
        var potencies = new PotencyRepository(new Catalog());
        var areas = new AreaResolver(CorrectionSet.LoadEmbedded());
        var sustained = new SustainedResolver(SustainedEffectSet.LoadEmbedded());
        return new(
            potencies, new ComparisonEngine(ComparisonRuleSet.LoadEmbedded(), potencies, areas, null, new ComboEngine(ComboRuleSet.LoadEmbedded(), potencies, areas, sustained)), sustained, new HealEstimator(HealModelSet.LoadEmbedded()),
            new ComboEngine(ComboRuleSet.LoadEmbedded(), potencies, areas, sustained));
    }

    private static ResxLocalizer Loc(bool english) => english ? ResxLocalizer.English : ResxLocalizer.Japanese;

    private static IReadOnlyList<TooltipLine> Performance(uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Detailed, int level = 100, bool english = false) =>
        new PerformanceTooltipFormatter(Loc(english), x => english ? Source[x].Facts.EnglishName : Source[x].NameJa)
            .Lines(mode, id, Analyzer.Analyze(id, ComparisonContext.ForLevel(job, level))!);

    /// <summary>白魔道士の技(テスト用の白魔道士のデータ)。</summary>
    private static IReadOnlyList<TooltipLine> WhiteMage(uint id, TooltipDisplayMode mode = TooltipDisplayMode.Detailed, int level = 100, bool english = false)
    {
        var catalog = new WhiteMageCatalog();
        var analyzer = new PerformanceAnalyzer(
            new PotencyRepository(catalog), catalog.Engine(), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        var info = analyzer.Analyze(id, new ComparisonContext(WhiteMageCatalog.Job, level, _ => true))!;
        return new PerformanceTooltipFormatter(Loc(english), english ? x => catalog.Find(x)!.EnglishName : WhiteMageCatalog.NameJa).Lines(mode, id, info);
    }

    private static IReadOnlyList<string> Plain(IEnumerable<TooltipLine> lines, TooltipInfoSettings settings, TooltipDisplayMode mode = TooltipDisplayMode.Detailed, bool english = false) =>
        TooltipRow.ToPlain(TooltipBlocks.Compose(mode, lines, settings, Loc(english)));

    /// <summary>必須の部分は、すべての情報を隠しても、そのままの文字で残る(複数の部分からなる行では、その部分が行に含まれる)。</summary>
    private static void AssertRequiredKept(IReadOnlyList<TooltipLine> lines, bool english = false)
    {
        var shown = TooltipBlocks.Render(lines, TooltipInfoSettings.None);
        foreach (var line in lines.Where(l => !l.IsBlank && !l.IsHeading))
        {
            foreach (var part in line.Parts.Where(p => p.Kind == TooltipInfoKind.Required))
            {
                Assert.Contains(shown, s => s == part.Text || s.Contains(part.Text, StringComparison.Ordinal) || TooltipRow.Unbullet(part.Text) == s);
            }
        }

        // 隠した部分は残らない(行ごと隠す部分は、その文字がどこにも出ない)。
        var optional = lines.Where(l => l.Parts.Count == 1 && l.Parts[0].Kind != TooltipInfoKind.Required).Select(l => l.Parts[0].Text).ToHashSet();
        Assert.DoesNotContain(shown, optional.Contains);
        _ = english;
    }

    // ---- 共通の構造 ----

    [Fact]
    public void Render_AllShown_IsTheSameAsBefore()
    {
        IReadOnlyList<TooltipLine> lines =
        [
            TooltipLine.Required("結論"),
            .. TooltipLine.Group("見出し", [TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item("g", "式", "1+2")), TooltipLine.Required(TooltipRow.Item("g", "結果", "3"))]),
            TooltipLine.Join("。", new TooltipPart(TooltipInfoKind.Conditions, "条件"), new TooltipPart(TooltipInfoKind.Required, "注記")),
            TooltipLine.Blank,
            TooltipLine.Of(TooltipInfoKind.Supplement, "補足"),
        ];

        Assert.Equal(["結論", "見出し", " ・式: 1+2", " ・結果: 3", "条件。注記", "", "補足"], TooltipRow.ToPlain(TooltipBlocks.Render(lines, TooltipInfoSettings.All)));
        Assert.Equal(["結論", "見出し", " ・結果: 3", "注記"], TooltipRow.ToPlain(TooltipBlocks.Render(lines, TooltipInfoSettings.None)));
    }

    [Fact]
    public void Render_RemovesHeadingsAndBlankLines_OfHiddenBlocks()
    {
        IReadOnlyList<TooltipLine> lines =
        [
            TooltipLine.Required("結論"),
            TooltipLine.Blank,
            .. TooltipLine.Group("追加効果", [TooltipLine.Of(TooltipInfoKind.Supplement, TooltipRow.Item("g", "単体", "a")), TooltipLine.Of(TooltipInfoKind.Supplement, TooltipRow.Item("g", "範囲", "b"))]),
            TooltipLine.Of(TooltipInfoKind.Supplement, "回復: c"),
            TooltipLine.Blank,
            TooltipLine.Blank,
            TooltipLine.Required("注記"),
            TooltipLine.Blank,
            TooltipLine.Of(TooltipInfoKind.Evidence, "末尾の根拠"),
        ];

        // 見出しも空行も残らない。続けて出る空行は1つにする。
        Assert.Equal(["結論", "", "注記"], TooltipBlocks.Render(lines, TooltipInfoSettings.None));
        Assert.Equal(["結論", "", "追加効果", " ・単体: a", " ・範囲: b", "回復: c", "", "注記"], TooltipRow.ToPlain(TooltipBlocks.Render(lines, EvidenceOff)));
    }

    /// <summary>見出しの項目が最小数に満たなくなれば、見出しを外し、元の「項目名: 値」の形に戻す。</summary>
    [Fact]
    public void Render_UngroupsWhenTooFewItemsRemain()
    {
        IReadOnlyList<TooltipLine> lines =
        [
            .. TooltipLine.Group("時刻", [TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item("g", "遅延", "1秒")), TooltipLine.Required(TooltipRow.Item("g", "防御", "0.5秒"))], minimum: 2),
        ];

        Assert.Equal(["時刻", " ・遅延: 1秒", " ・防御: 0.5秒"], TooltipRow.ToPlain(TooltipBlocks.Render(lines, TooltipInfoSettings.All)));
        Assert.Equal(["防御: 0.5秒"], TooltipBlocks.Render(lines, EvidenceOff));
    }

    [Fact]
    public void Render_LabelIsDroppedWithItsParts()
    {
        var line = new TooltipLine(
            [new(TooltipInfoKind.Conditions, "設置15秒"), new(TooltipInfoKind.Conditions, "3秒間隔"), new(TooltipInfoKind.Required, "設置時tickの有無は不明(合計外)")],
            "・", "発生");
        var conditionsOnly = new TooltipLine([new(TooltipInfoKind.Conditions, "設置15秒")], "・", "発生");

        Assert.Equal(["発生: 設置15秒・3秒間隔・設置時tickの有無は不明(合計外)"], TooltipBlocks.Render([line], TooltipInfoSettings.All));
        Assert.Equal(["発生: 設置時tickの有無は不明(合計外)"], TooltipBlocks.Render([line], TooltipInfoSettings.None));
        Assert.Empty(TooltipBlocks.Render([conditionsOnly], TooltipInfoSettings.None));
    }

    [Theory]
    [InlineData(TooltipInfoKind.Evidence)]
    [InlineData(TooltipInfoKind.Conditions)]
    [InlineData(TooltipInfoKind.Supplement)]
    [InlineData(TooltipInfoKind.Glossary)]
    public void Settings_ToggleOnlyTheirOwnKind(TooltipInfoKind kind)
    {
        var lines = Enum.GetValues<TooltipInfoKind>().Select(k => TooltipLine.Of(k, k.ToString())).ToList();
        var settings = new TooltipInfoSettings
        {
            ShowEvidence = kind != TooltipInfoKind.Evidence,
            ShowConditions = kind != TooltipInfoKind.Conditions,
            ShowSupplements = kind != TooltipInfoKind.Supplement,
            ShowGlossary = kind != TooltipInfoKind.Glossary,
        };

        Assert.Equal(Enum.GetValues<TooltipInfoKind>().Where(k => k != kind).Select(k => k.ToString()), TooltipBlocks.Render(lines, settings));
    }

    /// <summary>必須情報を隠す設定はない。</summary>
    [Fact]
    public void Required_CannotBeHidden()
    {
        Assert.True(TooltipInfoSettings.None.Shows(TooltipInfoKind.Required));
        Assert.Equal(4, typeof(TooltipInfoSettings).GetProperties().Count(p => p.PropertyType == typeof(bool)));
    }

    // ---- 用語解説 ----

    /// <summary>隠した行にだけ出てくる用語は、解説しない。見出しも残らない。</summary>
    [Fact]
    public void Glossary_ExplainsOnlyVisibleTerms()
    {
        IReadOnlyList<TooltipLine> lines = [TooltipLine.Required("効果適用遅延: 約0.62秒"), TooltipLine.Of(TooltipInfoKind.Conditions, "ACTログ上の、ActionEffectとEffectResultの時刻の差")];

        var all = Plain(lines, TooltipInfoSettings.All);
        var hidden = Plain(lines, new TooltipInfoSettings { ShowConditions = false });

        Assert.Contains(all, l => l.StartsWith(" ・ActionEffect: ", StringComparison.Ordinal));
        Assert.DoesNotContain(hidden, l => l.StartsWith(" ・ActionEffect: ", StringComparison.Ordinal) || l.StartsWith(" ・EffectResult: ", StringComparison.Ordinal));
        Assert.Equal(["効果適用遅延: 約0.62秒", "用語", " ・効果適用遅延: " + ResxLocalizer.Japanese.Get("Glossary.Short.ApplicationDelay")], hidden);
        Assert.Equal(["効果適用遅延: 約0.62秒"], Plain(lines, TooltipInfoSettings.None));
    }

    // ---- 威力比較(ハート・オブ・ミゼリ) ----

    [Fact]
    public void Misery_EachSetting_ChangesOnlyItsBlock()
    {
        var lines = WhiteMage(16535);
        var all = Plain(lines, TooltipInfoSettings.All);

        var noEvidence = Plain(lines, EvidenceOff);
        Assert.DoesNotContain(noEvidence, l => l.StartsWith(" ・ハート・オブ・ミゼリ: ", StringComparison.Ordinal));
        Assert.Contains("威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)", noEvidence);
        Assert.Contains(" ・逆転する対象数: なし", noEvidence);

        var noConditions = Plain(lines, new TooltipInfoSettings { ShowConditions = false });
        Assert.DoesNotContain(noConditions, l => l.Contains("比較条件", StringComparison.Ordinal));
        Assert.Contains("説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)。攻撃できない時間にリリーを準備した場合も、完成時と同じ", noConditions);

        var noSupplements = Plain(lines, new TooltipInfoSettings { ShowSupplements = false });
        Assert.Contains(noSupplements, l => l.StartsWith("比較条件: 有効レベル100、同じ使用枠のGCD。説明文の威力だけの理論値", StringComparison.Ordinal)
            && !l.Contains("リリーを準備", StringComparison.Ordinal));

        Assert.Equal(all.Count, Plain(lines, TooltipInfoSettings.All).Count);
    }

    [Fact]
    public void Misery_AllOff_KeepsResultsAndConditions()
    {
        Assert.Equal(
            [
                "ブラッドリリー完成時: 対象数によらずグレアガ・ホーリガより高威力",
                "リリー3つから(4GCD換算): 1体でグレアガと同威力、2体以上でグレアガより高威力。対象数によらずホーリガより高威力",
                "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)",
                " ・逆転する対象数: なし",
                "説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)",
                "威力減衰: 主対象1400、2体目以降700(残り50%)、合計は2体で2100・3体で2800",
            ],
            Plain(WhiteMage(16535), TooltipInfoSettings.None));
        Assert.Equal(
            [
                "Blood Lily ready: Higher potency than Glare III and Holy III at any target count",
                "From 3 Lilies (per GCD over 4): Equal potency to Glare III with 1 target(s); Higher total potency than Glare III with 2+ targets. "
                    + "Higher potency than Holy III at any target count",
                "Potency comparison (of N enemies, AoE actions hit all N, single-target actions hit 1)",
                " ・Reverses at: never",
                "Based on description potency only (excludes buffs, additional effects and resources; not an optimal-action judgement)",
            ],
            Plain(WhiteMage(16535, english: true), TooltipInfoSettings.None, english: true).Take(5));
    }

    // ---- 比較の前提 ----

    /// <summary>前提は手順の性質で決まる: すべて範囲なら同数の敵、範囲と単体が混ざれば範囲は全員(単体は1体)、範囲がなければなし。</summary>
    [Theory]
    [InlineData(new[] { true, true }, ComparisonPremise.SameTargets)]
    [InlineData(new[] { true, false }, ComparisonPremise.AreaHitsAll)]
    [InlineData(new[] { false, true, true }, ComparisonPremise.AreaHitsAll)]
    [InlineData(new[] { false, false }, ComparisonPremise.None)]
    [InlineData(new bool[0], ComparisonPremise.None)]
    public void Premise_FollowsTheSteps(bool[] hits, ComparisonPremise expected) => Assert.Equal(expected, ComparisonPremises.Of(hits));

    [Fact]
    public void Premise_Combined_UsesTheWordingThatFitsEveryPair()
    {
        Assert.Equal(ComparisonPremise.SameTargets, ComparisonPremises.Combine([ComparisonPremise.SameTargets, ComparisonPremise.SameTargets]));
        Assert.Equal(ComparisonPremise.AreaHitsAll, ComparisonPremises.Combine([ComparisonPremise.SameTargets, ComparisonPremise.AreaHitsAll]));
        Assert.Equal(ComparisonPremise.AreaHitsAll, ComparisonPremises.Combine([ComparisonPremise.SameTargets, ComparisonPremise.None]));
        Assert.Equal(ComparisonPremise.None, ComparisonPremises.Combine([]));
    }

    /// <summary>
    /// 通常表示で条件の付いた結論が2行以上なら、前提を共通の見出しに1回だけ書き、条件ごとの行にまとめる。
    /// ハート・オブ・ミゼリは、グレアガ(単体)とホーリガ(範囲)が混ざるので「範囲技同士は同数命中時」。表示設定では消えない。
    /// </summary>
    [Fact]
    public void Normal_GroupsConditions_UnderOnePremise()
    {
        var normal = Plain(WhiteMage(16535, TooltipDisplayMode.Normal), TooltipInfoSettings.None, TooltipDisplayMode.Normal);
        Assert.Equal(
            [
                "威力比較(範囲技同士は同数命中時)",
                " ・ブラッドリリー完成時: 対象数によらずグレアガ・ホーリガより高威力",
                " ・リリー3つから(4GCD換算): 1体でグレアガと同威力、2体以上でグレアガより高威力。対象数によらずホーリガより高威力",
            ],
            normal.Take(3));
        Assert.Equal(Plain(WhiteMage(16535, TooltipDisplayMode.Normal), TooltipInfoSettings.All, TooltipDisplayMode.Normal), normal);
        Assert.DoesNotContain(normal, l => l.Contains("命中時)", StringComparison.Ordinal) && l.StartsWith(" ・", StringComparison.Ordinal));

        var english = Plain(WhiteMage(16535, TooltipDisplayMode.Normal, english: true), TooltipInfoSettings.None, TooltipDisplayMode.Normal, true);
        Assert.Equal("Potency comparison (AoE vs AoE: same N enemies hit)", english[0]);
        Assert.StartsWith(" ・Blood Lily", english[1]);
        Assert.Contains("Glare III", english[1]);
        Assert.Contains("Holy III", english[1]);
    }

    /// <summary>
    /// 比較ルールのすべての技で、通常表示の前提と詳細表示の見出しが、手順の性質(範囲か単体か)と合う。
    /// 単体と範囲の比較に「同数の敵に命中時」を付けない。
    /// </summary>
    [Theory]
    [MemberData(nameof(Actions))]
    public void Premise_MatchesTheSidesOfEachComparison(uint id, int job, int level)
    {
        foreach (var english in new[] { false, true })
        {
            if (Analyzer.Analyze(id, ComparisonContext.ForLevel(job, level)) is not { } analysis)
            {
                return;
            }

            var loc = Loc(english);
            var formatter = new PerformanceTooltipFormatter(loc, x => english ? Source[x].Facts.EnglishName : Source[x].NameJa);
            var normal = TooltipBlocks.Render(formatter.Lines(TooltipDisplayMode.Normal, id, analysis), TooltipInfoSettings.All);
            var grouped = normal.Any(l => l.Length > 0 && l[0] == TooltipRow.Start);
            var detailed = TooltipBlocks.Render(formatter.Lines(TooltipDisplayMode.Detailed, id, analysis), TooltipInfoSettings.None);
            foreach (var metric in new[] { ComparisonMetric.Damage, ComparisonMetric.Healing })
            {
                // 実戦向けの比較を計算できた結論は、前提を含む専用の条件を添える(直接威力の前提の文は使わない)。
                // 効果中の比較は、状態の名前を行の先頭に書き、前提は直接威力の比較と同じ文を添える。
                var practical = analysis.Comparisons.Where(r => r.Trend != null && r.Rule.Metric == metric && r.Practical?.Primary != null).ToList();
                Assert.All(practical, r => Assert.Contains(normal, l => l.Contains(
                    (r.Practical!.Kind == PracticalKind.StateVariants ? loc.Get("Perf.Practical.StatePrefix") : loc.Get($"Perf.Practical.Suffix.{r.Practical!.Kind}")).Split("{0}")[r.Practical.Kind == PracticalKind.StateVariants ? 1 : 0],
                    StringComparison.Ordinal)));
                var premises = analysis.Comparisons.Where(r => r.Trend != null && r.Rule.Metric == metric && (r.Practical?.Primary == null || r.Practical.Kind == PracticalKind.StateVariants))
                    .Select(r => r.Premise()).ToList();
                var same = loc.Get($"Perf.SameTargets.{metric}");
                var all = loc.Get($"Perf.AreaHitsAll.{metric}");
                // 効果中と効果なしで結論を分けた比較(乱れ撃ち)は、「{相手}との比較(前提)：」の見出しに前提を1回だけ書く。
                var colon = loc.Get("Perf.Practical.ConditionsColon");
                var splitHeadings = normal.Where((l, i) => l.EndsWith(colon, StringComparison.Ordinal) && i + 1 < normal.Count && normal[i + 1].Length > 0 && normal[i + 1][0] == TooltipRow.Start).ToList();
                if (splitHeadings.Count > 0 && premises.Count > 0)
                {
                    Assert.All(premises, p => Assert.Contains(splitHeadings, l => l.Contains(p == ComparisonPremise.SameTargets ? same : all, StringComparison.Ordinal)));
                    continue;
                }

                if (grouped && premises.Count > 0)
                {
                    // 条件ごとの行にまとめた場合は、前提を見出しに1回だけ書く。
                    var key = premises.Distinct().Count() > 1 && premises.Contains(ComparisonPremise.SameTargets) ? "Mixed"
                        : premises.Distinct().Count() == 1 ? premises[0].ToString() : nameof(ComparisonPremise.AreaHitsAll);
                    Assert.Contains(loc.Get($"Perf.SummaryHeading.{key}.{metric}"), normal);
                    continue;
                }

                // 実戦向けの比較を算出できなければ、前提の後に「直接威力のみ」の印が付く。
                var directOnly = loc.Get("Perf.Practical.DirectOnly");
                Assert.Equal(premises.Contains(ComparisonPremise.SameTargets), normal.Any(l => l.EndsWith(same, StringComparison.Ordinal) || l.EndsWith(same + directOnly, StringComparison.Ordinal) || l.Contains(same + loc.Get("Perf.Conditional"), StringComparison.Ordinal)));
                Assert.Equal(premises.Contains(ComparisonPremise.AreaHitsAll), normal.Any(l => l.EndsWith(all, StringComparison.Ordinal) || l.EndsWith(all + directOnly, StringComparison.Ordinal) || l.Contains(all + loc.Get("Perf.Conditional"), StringComparison.Ordinal)));
                premises = analysis.Comparisons.Where(r => r.Trend != null && r.Rule.Metric == metric).Select(r => r.Premise()).ToList();
                if (premises.Count > 0)
                {
                    var heading = ComparisonPremises.Combine(premises) switch
                    {
                        ComparisonPremise.SameTargets => "BlockHeading",
                        ComparisonPremise.AreaHitsAll => "BlockHeadingMixed",
                        _ => "BlockHeadingPlain",
                    };
                    // 実戦向けの比較だけなら、直接威力のまとまりは比べ方ごとの見出し(「直接威力だけの比較」「効果なしの比較」)で区別する。
                    var kinds = analysis.Comparisons.Where(r => r.Trend != null && r.Rule.Metric == metric).Select(r => r.Practical?.Kind).Distinct().ToList();
                    Assert.Contains(kinds is [{ } kind] ? loc.Get($"Perf.Practical.DirectHeading.{kind}") : loc.Get($"Perf.{heading}.{metric}"), detailed);
                }
            }
        }
    }

    /// <summary>基本コンボは単体コンボと範囲コンボの比較なので、「範囲はすべての敵に命中時」。</summary>
    [Fact]
    public void Combo_StatesThatTheAreaComboHitsEveryEnemy()
    {
        var combos = new ComboTooltipFormatter(Loc(false), x => Source[x].NameJa);
        var analysis = Analyzer.Analyze(9, ComparisonContext.ForLevel(19, 100))!;
        var normal = TooltipBlocks.Render(combos.Lines(TooltipDisplayMode.Normal, analysis.Combos), TooltipInfoSettings.None);
        Assert.Contains(normal, l => l.Contains("（範囲はすべての敵に命中時・", StringComparison.Ordinal));
        Assert.DoesNotContain(normal, l => l.Contains("同数の敵", StringComparison.Ordinal));
        var detailed = TooltipBlocks.Render(combos.Lines(TooltipDisplayMode.Detailed, analysis.Combos), TooltipInfoSettings.None);
        Assert.Contains(detailed, l => l.StartsWith("Lv100の直接威力による比較(敵N体のうち、範囲コンボはN体すべて、単体コンボは1体に命中する場合)。", StringComparison.Ordinal));
    }

    /// <summary>開発者表示は、設定にかかわらず全情報を出す。</summary>
    [Fact]
    public void Developer_IgnoresTheSettings()
    {
        var lines = WhiteMage(16535, TooltipDisplayMode.Developer);
        Assert.Equal(Plain(lines, TooltipInfoSettings.All, TooltipDisplayMode.Developer), Plain(lines, TooltipInfoSettings.None, TooltipDisplayMode.Developer));
        Assert.Contains(Plain(lines, TooltipInfoSettings.None, TooltipDisplayMode.Developer), l => l.StartsWith(" ・ハート・オブ・ミゼリ: ", StringComparison.Ordinal));
    }

    /// <summary>診断 JSON は表示設定を受け取らない(全情報を出す)。</summary>
    [Fact]
    public void DiagnosticsJson_DoesNotDependOnTheSettings()
    {
        Assert.DoesNotContain(typeof(ActionDiagnostics).GetMethods().SelectMany(m => m.GetParameters()), p => p.ParameterType == typeof(TooltipInfoSettings));
    }

    // ---- すべての技で、必須情報が残る ----

    /// <summary>比較ルールにあるすべての技(各ジョブ、Lv100・80・70)と、基本コンボの代表例。</summary>
    public static TheoryData<uint, int, int> Actions()
    {
        var cases = ComparisonRuleSet.LoadEmbedded().Rules
            .SelectMany(r => r.Jobs.SelectMany(j => r.Baseline.Concat(r.Candidate).SelectMany(s => s.Series).Select(id => (Id: id, Job: j))))
            .Concat(new (uint Id, int Job)[] { (9, 19), (31, 21), (36963, 34), (7527, 35), (2255, 30), (25772, 22) })
            .Distinct()
            .SelectMany(x => new[] { 100, 80, 70 }.Select(level => (x.Id, x.Job, Level: level)));
        var data = new TheoryData<uint, int, int>();
        foreach (var (id, job, level) in cases)
        {
            data.Add(id, job, level);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void Performance_KeepsRequired_ForEveryAction(uint id, int job, int level)
    {
        foreach (var english in new[] { false, true })
        {
            if (Analyzer.Analyze(id, ComparisonContext.ForLevel(job, level)) is not { } analysis)
            {
                return;
            }

            foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed })
            {
                AssertRequiredKept(new PerformanceTooltipFormatter(Loc(english), x => english ? Source[x].Facts.EnglishName : Source[x].NameJa).Lines(mode, id, analysis), english);
            }
        }
    }

    [Fact]
    public void TimingFormatters_KeepRequired()
    {
        var delays = ApplicationDelaySet.LoadEmbedded();
        var aims = CountdownAimSet.LoadEmbedded();
        var defenses = DefenseOnsetSet.LoadEmbedded();
        var movements = MovementTimingSet.LoadEmbedded();
        var checkedLines = 0;
        foreach (var english in new[] { false, true })
        {
            var loc = Loc(english);
            foreach (var id in AreaTestData.Dataset.Keys)
            {
                var area = AreaTestData.Resolve(id);
                var delay = delays.Resolve(area, AreaTestData.GameVersion);
                var priority = new DelayPriority([], HasUnverifiedEffectTimes: true, IsDescriptionAvailable: true);
                IReadOnlyList<TooltipLine> lines =
                [
                    .. DefenseOnsetTooltipFormatter.Lines(TooltipDisplayMode.Detailed, DelayDisplayScope.AllMeasured, delay, priority, defenses.Resolve(area.Raw, AreaTestData.GameVersion), loc),
                    .. CountdownAimTooltipFormatter.Lines(TooltipDisplayMode.Detailed, true, DelayDisplayScope.AllMeasured, aims.Resolve(id, delay, AreaTestData.GameVersion), loc),
                    .. MovementTooltipFormatter.Lines(TooltipDisplayMode.Detailed, movements.Resolve(area.Raw, AreaTestData.GameVersion), loc),
                ];
                AssertRequiredKept(lines, english);
                checkedLines += lines.Count;
            }
        }

        Assert.True(checkedLines > 100);
    }

    // ---- 短い注記(数値の意味に必要な条件) ----

    /// <summary>詳しい説明を出す設定では詳しい説明だけ、隠す設定では短い注記だけを出す。初期値の表示は変わらない。</summary>
    [Fact]
    public void Brief_ReplacesTheDetailedTextOnlyWhenItIsHidden()
    {
        IReadOnlyList<TooltipLine> lines = [TooltipLine.Required("値: 1秒"), TooltipLine.WithBrief(TooltipInfoKind.Conditions, "長い定義の説明", "短い定義")];
        Assert.Equal(["値: 1秒", "長い定義の説明"], TooltipBlocks.Render(lines, TooltipInfoSettings.All));
        Assert.Equal(["値: 1秒", "短い定義"], TooltipBlocks.Render(lines, TooltipInfoSettings.None));
        Assert.Equal(["値: 1秒", "短い定義"], TooltipBlocks.Render(lines, new TooltipInfoSettings { ShowConditions = false }));
        Assert.Equal(["値: 1秒", "長い定義の説明"], TooltipBlocks.Render(lines, new TooltipInfoSettings { ShowEvidence = false, ShowSupplements = false }));
        Assert.Equal("長い定義の説明", lines[1].Text);
    }

    /// <summary>
    /// 測定データのすべての技で、選択できる情報をすべて隠しても、数値の意味に必要な条件が短い注記で残る:
    /// 効果適用遅延の定義、防御効果の時刻の起点(ActionEffect)、0秒着弾の目安の起点と先行入力なしの参考値であること、
    /// 移動の時刻の起点とクライアント座標であること、ダメージの時刻ではないこと。すべて表示する設定では、従来どおり詳しい説明だけ。
    /// </summary>
    [Fact]
    public void TimingFormatters_KeepTheMeaningOfEachValue()
    {
        var delays = ApplicationDelaySet.LoadEmbedded();
        var aims = CountdownAimSet.LoadEmbedded();
        var defenses = DefenseOnsetSet.LoadEmbedded();
        var movements = MovementTimingSet.LoadEmbedded();
        string[] briefs =
        [
            "Delay.DefinitionShort", "Defense.DelayedShort", "Defense.OnUseShort", "CountdownAim.DifferenceShort", "CountdownAim.QueuedShort",
            "Movement.DefinitionShort", "Movement.NotDamageShort", "Movement.DefinitionStationaryShort",
        ];
        var seen = new HashSet<string>();
        foreach (var english in new[] { false, true })
        {
            var loc = Loc(english);
            foreach (var id in AreaTestData.Dataset.Keys)
            {
                var area = AreaTestData.Resolve(id);
                var delay = delays.Resolve(area, AreaTestData.GameVersion);
                var priority = new DelayPriority([], HasUnverifiedEffectTimes: false, IsDescriptionAvailable: true);
                var groups = new (IReadOnlyList<TooltipLine> Lines, string[] Keys)[]
                {
                    (DelayTooltipFormatter.Lines(TooltipDisplayMode.Detailed, DelayDisplayScope.AllMeasured, delay, priority, loc), ["Delay.DefinitionShort"]),
                    (DefenseOnsetTooltipFormatter.Lines(TooltipDisplayMode.Detailed, DelayDisplayScope.AllMeasured, delay, priority, defenses.Resolve(area.Raw, AreaTestData.GameVersion), loc),
                        ["Delay.DefinitionShort", "Defense.DelayedShort", "Defense.OnUseShort"]),
                    (CountdownAimTooltipFormatter.Lines(TooltipDisplayMode.Detailed, true, DelayDisplayScope.AllMeasured, aims.Resolve(id, delay, AreaTestData.GameVersion), loc),
                        ["CountdownAim.DifferenceShort", "CountdownAim.QueuedShort"]),
                    (MovementTooltipFormatter.Lines(TooltipDisplayMode.Detailed, movements.Resolve(area.Raw, AreaTestData.GameVersion), loc),
                        ["Movement.DefinitionShort", "Movement.NotDamageShort", "Movement.DefinitionStationaryShort"]),
                };
                foreach (var (lines, keys) in groups)
                {
                    var all = TooltipBlocks.Render(lines, TooltipInfoSettings.All);
                    var none = TooltipBlocks.Render(lines, TooltipInfoSettings.None);
                    foreach (var key in briefs)
                    {
                        Assert.DoesNotContain(loc.Get(key), all);
                    }

                    foreach (var line in lines.Where(l => l.Parts.Any(p => p.BriefOf != null)))
                    {
                        var brief = line.Parts.Single(p => p.BriefOf != null);
                        var key = keys.Single(k => loc.Get(k) == brief.Text);
                        seen.Add(key);
                        Assert.Contains(brief.Text, none);
                        Assert.Contains(line.Text, all);
                        Assert.DoesNotContain(line.Text, none);
                    }
                }

                // 値があれば、その意味の注記も必ず残る。
                var countdown = TooltipBlocks.Render(CountdownAimTooltipFormatter.Lines(
                    TooltipDisplayMode.Detailed, true, DelayDisplayScope.AllMeasured, aims.Resolve(id, delay, AreaTestData.GameVersion), loc), TooltipInfoSettings.None);
                if (countdown.Count > 0)
                {
                    Assert.Contains(loc.Get("CountdownAim.DifferenceShort"), countdown);
                    Assert.Contains(loc.Get("CountdownAim.QueuedShort"), countdown);
                    Assert.Contains(loc.Get("CountdownAim.Network"), countdown);
                }
            }
        }

        Assert.Equal(briefs.Order(), seen.Order());
    }

    // ---- 整列と折り返し ----

    /// <summary>隠した後の行も、共通の整列処理でそろえられる(まとまりが途中で切れない)。</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Alignment_WorksAfterHiding(bool english)
    {
        var loc = Loc(english);
        var lines = TooltipBlocks.Compose(TooltipDisplayMode.Detailed, WhiteMage(16535, english: english), EvidenceOff, loc);
        var result = TooltipAligner.Layout(lines, new LengthMeasurer(), new TooltipAlignmentOptions(loc.Get(TooltipAligner.KeyBullet), 400));
        Assert.Equal(lines.Count(l => l.Length > 0 && l[0] == TooltipRow.Start), result.Rows);
        Assert.DoesNotContain(result.Lines, l => l.Contains(TooltipRow.Start) || l.Contains(TooltipRow.Separator));
    }

    private sealed class LengthMeasurer : ITextMeasurer
    {
        public int Measure(string text) => text.Length * 12;
    }

    // ---- 設定の保存と読み込み(Dalamud と同じ Json.NET) ----

    /// <summary>プラグインの設定(ActionLens.Configuration)と同じ形。Dalamud の型に依存するので、形だけを写す。</summary>
    private sealed class SavedConfiguration
    {
        public int Version { get; set; } = 3;

        public bool ShowInfoEvidence { get; set; } = true;

        public bool ShowInfoConditions { get; set; } = true;

        public bool ShowInfoSupplements { get; set; } = true;

        public bool ShowInfoGlossary { get; set; } = true;

        public TooltipInfoSettings InfoBlocks => new()
        {
            ShowEvidence = ShowInfoEvidence, ShowConditions = ShowInfoConditions, ShowSupplements = ShowInfoSupplements, ShowGlossary = ShowInfoGlossary,
        };

        public bool ShouldSerializeInfoBlocks() => false;
    }

    private static readonly JsonSerializerSettings DalamudJson = new()
    {
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
        TypeNameHandling = TypeNameHandling.Objects,
    };

    [Fact]
    public void Settings_RoundTrip()
    {
        var saved = new SavedConfiguration { ShowInfoEvidence = false, ShowInfoGlossary = false };
        var json = JsonConvert.SerializeObject(saved, Formatting.Indented, DalamudJson);
        var loaded = JsonConvert.DeserializeObject<SavedConfiguration>(json, DalamudJson)!;

        // 保存されるのは4つの真偽値だけ(計算した値と、別のアセンブリの型名は書き出さない)。
        Assert.DoesNotContain("InfoBlocks", json, StringComparison.Ordinal);
        Assert.DoesNotContain("ActionLens.Core.Tooltip", json, StringComparison.Ordinal);

        Assert.False(loaded.InfoBlocks.ShowEvidence);
        Assert.True(loaded.InfoBlocks.ShowConditions);
        Assert.True(loaded.InfoBlocks.ShowSupplements);
        Assert.False(loaded.InfoBlocks.ShowGlossary);
    }

    /// <summary>以前の設定(項目がない)を読むと、すべて表示(従来の表示)になる。</summary>
    [Fact]
    public void Settings_FromAnOlderVersion_ShowEverything()
    {
        var loaded = JsonConvert.DeserializeObject<SavedConfiguration>("{\"Version\":3}", DalamudJson)!;
        Assert.True(loaded.InfoBlocks is { ShowEvidence: true, ShowConditions: true, ShowSupplements: true, ShowGlossary: true });
    }
}
