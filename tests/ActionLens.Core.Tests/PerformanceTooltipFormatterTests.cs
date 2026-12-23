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

public class PerformanceTooltipFormatterTests
{
    private static PerformanceInfo Analyze(uint id, int level, WhiteMageCatalog? catalog = null, Func<uint, bool?>? isUnlocked = null)
    {
        catalog ??= new WhiteMageCatalog();
        var analyzer = new PerformanceAnalyzer(
            new PotencyRepository(catalog), catalog.Engine(), new SustainedResolver(SustainedEffectSet.LoadEmbedded()),
            new HealEstimator(HealModelSet.LoadEmbedded()));
        return analyzer.Analyze(id, new ComparisonContext(WhiteMageCatalog.Job, level, isUnlocked ?? (_ => true)))!;
    }

    /// <summary>そろえる行は、印を除いた「 ・項目名: 値」の形にして比べる。</summary>
    private static IReadOnlyList<string> Japanese(uint id, int level, TooltipDisplayMode mode, WhiteMageCatalog? catalog = null) =>
        TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.Japanese, WhiteMageCatalog.NameJa).Format(mode, id, Analyze(id, level, catalog)));

    private static string EnglishName(uint id) => new WhiteMageCatalog().Find(id)!.EnglishName;

    private static IReadOnlyList<string> English(uint id, int level, TooltipDisplayMode mode) =>
        TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.English, EnglishName).Format(mode, id, Analyze(id, level)));

    [Theory]
    [InlineData(25860, 100, "3体以上でグレアガより高威力(範囲はすべての敵に命中時)")]
    [InlineData(25859, 100, "3体以上でホーリガより低威力(範囲はすべての敵に命中時)")]
    [InlineData(139, 80, "3体以上でグレアより高威力(範囲はすべての敵に命中時)")]
    [InlineData(139, 60, "2体以上でストンガより高威力(範囲はすべての敵に命中時)")]
    [InlineData(16534, 100, "2人でハート・オブ・ソラスと同回復力、3人以上で合計回復力がハート・オブ・ソラスより高い(範囲は全員に効果時)")]
    [InlineData(16534, 80, "3人以上で合計回復力がハート・オブ・ソラスより高い(範囲は全員に効果時)")]
    [InlineData(16531, 100, "2人でハート・オブ・ラプチャーと同回復力、3人以上で合計回復力がハート・オブ・ラプチャーより低い(範囲は全員に効果時)")]
    public void Normal_IsOneConclusion(uint id, int level, string expected) =>
        Assert.Equal([expected], Japanese(id, level, TooltipDisplayMode.Normal));

    [Fact]
    public void Normal_Misery_ShowsSingleUseAndCycle()
    {
        Assert.Equal(
            [
                // 条件の付いた結論が2行以上なので、前提を共通の見出しに1回だけ書き、条件ごとの行にまとめる。
                // グレアガは単体技、ホーリガは範囲技なので、見出しは「範囲技同士は同数命中時」。
                "威力比較(範囲技同士は同数命中時)",
                " ・ブラッドリリー完成時: 対象数によらずグレアガ・ホーリガより高威力",
                " ・リリー3つから(4GCD換算): 1体でグレアガと同威力、2体以上でグレアガより高威力。対象数によらずホーリガより高威力",
                "威力減衰: 主対象1400、2体目以降700(残り50%)、合計は2体で2100・3体で2800",
            ],
            Japanese(16535, 100, TooltipDisplayMode.Normal));
        Assert.Equal(
            [" ・リリー3つから(4GCD換算): 対象数によらずグレア・ホーリーより高威力"],
            Japanese(16535, 80, TooltipDisplayMode.Normal).Where(l => l.StartsWith(" ・リリー", StringComparison.Ordinal)));
    }

    /// <summary>比較ルールのないアクションと、相手が未習得のアクションには、通常表示で何も足さない(従来の表示のまま)。</summary>
    [Theory]
    [InlineData(120, 100)]
    [InlineData(7433, 100)]
    [InlineData(127, 30)]
    [InlineData(16531, 60)]
    public void Normal_AddsNothing_WithoutAResult(uint id, int level) =>
        Assert.Empty(Japanese(id, level, TooltipDisplayMode.Normal));

    [Fact]
    public void Detailed_ShowsNumbersAndConditions()
    {
        Assert.Equal(
            [
                "3体以上でグレアガより高威力",
                "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)",
                " ・ホーリガ: 150×N",
                " ・グレアガ: 350",
                "比較条件: 有効レベル100、同じ使用枠のGCD。"
                    + "説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)",
            ],
            Japanese(25860, 100, TooltipDisplayMode.Detailed));
    }

    /// <summary>
    /// 比較の多いハート・オブ・ミゼリでも、式は手順ごとに1回、比較条件は1回だけ書く。4GCD換算は1GCDあたりの式で、威力のない手順を添える。
    /// </summary>
    [Fact]
    public void Detailed_Misery_DefinesEachFormulaOnce()
    {
        Assert.Equal(
            [
                "ブラッドリリー完成時: 対象数によらずグレアガ・ホーリガより高威力",
                "リリー3つから(4GCD換算): 1体でグレアガと同威力、2体以上でグレアガより高威力。対象数によらずホーリガより高威力",
                "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)",
                " ・ハート・オブ・ミゼリ: 1400+700×(N-1)",
                " ・4GCD換算: 350+175×(N-1)(ハート・オブ・ソラス×3回を含む)",
                " ・グレアガ: 350",
                " ・ホーリガ: 150×N",
                "比較条件: 有効レベル100、同じ使用枠のGCD。説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)。"
                    + "攻撃できない時間にリリーを準備した場合も、完成時と同じ",
                "威力減衰: 主対象1400、2体目以降700(残り50%)、合計は2体で2100・3体で2800",
            ],
            Japanese(16535, 100, TooltipDisplayMode.Detailed));
        Assert.Equal(
            [
                "Blood Lily ready: Higher potency than Glare III and Holy III at any target count",
                "From 3 Lilies (per GCD over 4): Equal potency to Glare III with 1 target(s); Higher total potency than Glare III with 2+ targets. "
                    + "Higher potency than Holy III at any target count",
                "Potency comparison (of N enemies, AoE actions hit all N, single-target actions hit 1)",
                " ・Afflatus Misery: 1400+700×(N-1)",
                " ・Per GCD over 4: 350+175×(N-1) (incl. Afflatus Solace ×3)",
                " ・Glare III: 350",
                " ・Holy III: 150×N",
            ],
            English(16535, 100, TooltipDisplayMode.Detailed).Take(7));
    }

    [Fact]
    public void Detailed_KeepsOriginalFalloffText_AndBonusScenario()
    {
        // 原文と、比較ごとの計算は、開発者表示に残す。
        Assert.Contains(
            Japanese(16535, 100, TooltipDisplayMode.Developer),
            l => l.Contains("1400+700×(対象数-1)[残り50%、原文「50% less for all remaining enemies」]"));
        Assert.DoesNotContain(Japanese(16535, 100, TooltipDisplayMode.Detailed), l => l.Contains("原文", StringComparison.Ordinal));
        Assert.Contains(
            "インドゥルゲンティアの追加回復(1人+200、ハート・オブ・ラプチャーだけに適用)が発生する場合: 1人 600対800(下回る)、2人 1200対800(上回る)、3人 1800対800(上回る)",
            Japanese(16534, 100, TooltipDisplayMode.Detailed));
    }

    /// <summary>基準側(単体)の Tooltip では、単体を主語にし、数値の順序と判定も合わせる。</summary>
    [Fact]
    public void Baseline_IsTheSubject_Japanese()
    {
        Assert.Equal(
            [
                "3体以上でホーリガより低威力",
                "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)",
                " ・グレアガ: 350",
                " ・ホーリガ: 150×N",
                "比較条件: 有効レベル100、同じ使用枠のGCD。"
                    + "説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)",
            ],
            Japanese(25859, 100, TooltipDisplayMode.Detailed));
        Assert.Equal(
            [
                "2人でハート・オブ・ラプチャーと同回復力、3人以上で合計回復力がハート・オブ・ラプチャーより低い",
                "回復力の比較(N人のうち、範囲技はN人すべて、単体技は1人に効果がある場合)",
                " ・ハート・オブ・ソラス: 800",
                " ・ハート・オブ・ラプチャー: 400×N",
                "比較条件: 有効レベル100、同じリソースを消費。説明文の回復力だけによる理論値で、オーバーヒールや状況に合うかは考慮しない",
            ],
            Japanese(16531, 100, TooltipDisplayMode.Detailed).Take(5));

        // 補足の文(追加回復の場合)は、比較条件の後に書く。
        var heart = Japanese(16531, 100, TooltipDisplayMode.Detailed);
        Assert.Equal(
            "インドゥルゲンティアの追加回復(1人+200、ハート・オブ・ラプチャーだけに適用)が発生する場合: 1人 800対600(上回る)、2人 800対1200(下回る)、3人 800対1800(下回る)",
            heart[heart.ToList().FindIndex(l => l.StartsWith("比較条件: ", StringComparison.Ordinal)) + 1]);
    }

    [Theory]
    [InlineData(25859, 100, "Lower total potency than Holy III with 3+ targets", "Potency comparison (of N enemies, AoE actions hit all N, single-target actions hit 1)",
        " ・Glare III: 350", " ・Holy III: 150×N", " ・Reverses at: 3+ targets")]
    [InlineData(25860, 100, "Higher total potency than Glare III with 3+ targets", "Potency comparison (of N enemies, AoE actions hit all N, single-target actions hit 1)",
        " ・Holy III: 150×N", " ・Glare III: 350", " ・Reverses at: 3+ targets")]
    [InlineData(16531, 100, "Equal cure potency to Afflatus Rapture with 2 target(s); Lower total cure potency than Afflatus Rapture with 3+ targets",
        "Cure potency comparison (of N targets, AoE actions reach all N, single-target actions reach 1)", " ・Afflatus Solace: 800", " ・Afflatus Rapture: 400×N", " ・Reverses at: 3+ targets")]
    [InlineData(16534, 100, "Equal cure potency to Afflatus Solace with 2 target(s); Higher total cure potency than Afflatus Solace with 3+ targets",
        "Cure potency comparison (of N targets, AoE actions reach all N, single-target actions reach 1)", " ・Afflatus Rapture: 400×N", " ・Afflatus Solace: 800", " ・Reverses at: 3+ targets")]
    public void DisplayedAction_IsTheSubject_English(uint id, int level, string summary, string heading, string own, string other, string reverses)
    {
        Assert.Equal([summary, heading, own, other], English(id, level, TooltipDisplayMode.Detailed).Take(4));

        // 逆転する対象数は結論の行と同じ内容なので、式を隠したときだけ、見出しの下に書く。
        Assert.DoesNotContain(reverses, English(id, level, TooltipDisplayMode.Detailed));
        var lines = new PerformanceTooltipFormatter(ResxLocalizer.English, EnglishName).Lines(TooltipDisplayMode.Detailed, id, Analyze(id, level));
        Assert.Equal([summary, heading, reverses], TooltipRow.ToPlain(TooltipBlocks.Render(lines, new TooltipInfoSettings { ShowEvidence = false })).Take(3));
    }

    [Fact]
    public void Bonus_NamesTheAffectedAction_FromBothSides_English()
    {
        Assert.Contains(
            "If Temperance adds +200 per target (applies to Afflatus Rapture only): 1: 800 vs 600 (higher); 2: 800 vs 1200 (lower); 3: 800 vs 1800 (lower)"
                .Replace("Temperance", EnglishName(7433)),
            English(16531, 100, TooltipDisplayMode.Detailed));
        Assert.Contains(
            $"If {EnglishName(7433)} adds +200 per target (applies to Afflatus Rapture only): 1: 600 vs 800 (lower); 2: 1200 vs 800 (higher); 3: 1800 vs 800 (higher)",
            English(16534, 100, TooltipDisplayMode.Detailed));
    }

    /// <summary>複数 GCD の比較も、基準側から見れば左右と判定が入れ替わる。式は1GCDあたりで書く。</summary>
    [Theory]
    [InlineData(80, "リリー3つから(4GCD換算): 対象数によらずハート・オブ・ソラス×3回+ハート・オブ・ミゼリ×1回より低威力", " ・グレア: 290",
        " ・4GCD換算: 310+155×(N-1)(ハート・オブ・ソラス×3回を含む)")]
    [InlineData(100, "リリー3つから(4GCD換算): 1体でハート・オブ・ソラス×3回+ハート・オブ・ミゼリ×1回と同威力、"
        + "2体以上でハート・オブ・ソラス×3回+ハート・オブ・ミゼリ×1回より低威力", " ・グレアガ: 350", " ・4GCD換算: 350+175×(N-1)(ハート・オブ・ソラス×3回を含む)")]
    public void Sequence_FromTheBaselineSide(int level, string summary, string own, string other)
    {
        var info = Analyze(16535, level);
        var result = info.Comparisons.Single(r => r.Rule.Id == "whm-glare-lily-cycle");

        var lines = TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.Japanese, WhiteMageCatalog.NameJa)
            .Format(TooltipDisplayMode.Detailed, result.Baseline[0].ActionId, info with { Comparisons = [result] }));

        Assert.Equal([summary, "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)", own, other], lines.Take(4));
    }

    /// <summary>全レベルで、両側の表示が同じ計算結果の裏返しになること。</summary>
    [Fact]
    public void BothSides_AreMirrored_AtEveryLevel()
    {
        foreach (var level in Enumerable.Range(45, 56))
        {
            foreach (var result in Analyze(16534, level).Comparisons.Concat(Analyze(level >= 82 ? 25860u : 139u, level).Comparisons).Where(r => r.Table != null))
            {
                // 対象数ごとの値は、開発者表示に残っている。
                var candidate = Rows(Japanese(result.Candidate[0].ActionId, level, TooltipDisplayMode.Developer));
                var baseline = Rows(Japanese(result.Baseline[0].ActionId, level, TooltipDisplayMode.Developer));
                Assert.NotEmpty(candidate);
                Assert.Equal(candidate, baseline.Select(Mirror));
            }
        }

        // 対象数の行を「1体 350対150(上回る)」の形に戻す。
        static List<string> Rows(IReadOnlyList<string> lines) =>
        [
            .. lines.Select(l => System.Text.RegularExpressions.Regex.Match(l, @"^ ・(\d+[体人]): +(\d+) +対 +(\d+) +\((.+)\)$"))
                .Where(m => m.Success).Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}対{m.Groups[3].Value}({m.Groups[4].Value})"),
        ];

        static string Mirror(string row)
        {
            var m = System.Text.RegularExpressions.Regex.Match(row, @"^(\S+) (\d+)対(\d+)\((.+)\)$");
            var outcome = m.Groups[4].Value switch { "上回る" => "下回る", "下回る" => "上回る", var same => same };
            return $"{m.Groups[1].Value} {m.Groups[3].Value}対{m.Groups[2].Value}({outcome})";
        }
    }

    [Fact]
    public void Detailed_Periodic_StatesTheAssumption() =>
        Assert.Equal(
            [
                "着弾威力: 85",
                "継続威力: 85×10=850",
                "合計威力: 935〔仮定〕",
                "発生: 対象付与・30秒・3秒間隔",
            ],
            Japanese(16532, 100, TooltipDisplayMode.Detailed));

    [Fact]
    public void Developer_ShowsParsingAndRules()
    {
        var text = string.Join('\n', Japanese(25859, 100, TooltipDisplayMode.Developer));

        Assert.Contains("威力の解析: 構造化済み", text);
        Assert.Contains("構造化した値: 威力 350", text);
        Assert.Contains("未解析の効果: なし", text);
        Assert.Contains("比較ルール: whm-glare-holy (TargetCount, Comparable, 端数処理なし)", text);
        Assert.Contains("解析前(英語): ", text);
        Assert.Contains("gnum72", text);
        Assert.Contains("条件の評価後(英語): Deals unaspected damage with a potency of 350", text);
    }

    /// <summary>計算できないときは、どのモードでも優劣の文を出さない。</summary>
    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    [InlineData(TooltipDisplayMode.Developer)]
    public void Unparsed_NeverShowsAConclusion(TooltipDisplayMode mode)
    {
        var catalog = new WhiteMageCatalog().With(25860, f => f with { EnglishDescription = "Potency works in a new way: 150." });

        var lines = Japanese(25860, 100, mode, catalog);

        Assert.Equal("比較: 判定不能", lines[0]);
        Assert.DoesNotContain(lines, l => l.Contains("高威力") || l.Contains("同威力") || l.Contains("上回る"));
        if (mode != TooltipDisplayMode.Normal)
        {
            Assert.Contains(" ・理由: 解析できない効果がある (ホーリガ)", lines);
        }
    }

    [Fact]
    public void English_HasTheSameConclusion()
    {
        var formatter = new PerformanceTooltipFormatter(ResxLocalizer.English, id => new WhiteMageCatalog().Find(id)!.EnglishName);

        Assert.Equal(
            ["Higher total potency than Glare III with 3+ targets (AoE hits every enemy)"],
            formatter.Format(TooltipDisplayMode.Normal, 25860, Analyze(25860, 100)));
    }

    /// <summary>全アクション、全モード、日英で、文言の欠落や書式の誤りがないこと。</summary>
    [Fact]
    public void AllActionsAndModes_AreFormatted() =>
        Assert.All(WhiteMageCatalog.Ids, id =>
        {
            foreach (var level in new[] { 1, 45, 80, 100 })
            {
                foreach (var loc in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
                {
                    foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
                    {
                        var lines = new PerformanceTooltipFormatter(loc, WhiteMageCatalog.NameJa).Format(mode, id, Analyze(id, level));
                        Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l)));
                    }
                }
            }
        });

    [Fact]
    public void ResourceKeys_ArePresent() =>
        Assert.All(PerformanceTooltipFormatter.RequiredKeys, key =>
        {
            Assert.NotEmpty(ResxLocalizer.Japanese.Get(key));
            Assert.NotEmpty(ResxLocalizer.English.Get(key));
        });

    /// <summary>習得条件がないアクションは、API が false を返しても「未習得」にしない。</summary>
    [Theory]
    [InlineData(16534, false, false, null)] // ハート・オブ・ラプチャー(条件はレベルだけ)
    [InlineData(16534, true, false, null)]
    [InlineData(139, false, true, false)] // ホーリー(ジョブクエストが必要)
    [InlineData(139, true, true, true)]
    [InlineData(139, null, true, null)]
    public void Json_DistinguishesNoConditionFromNotUnlocked(uint id, bool? apiResult, bool hasCondition, bool? expected)
    {
        var diagnostic = PerformanceDiagnostic.From(Analyze(id, 80, isUnlocked: _ => apiResult));
        var json = JsonSerializer.SerializeToElement(diagnostic, ActionDiagnostics.JsonOptions);

        Assert.Equal(hasCondition, json.GetProperty("hasUnlockCondition").GetBoolean());
        Assert.Equal(
            expected switch { true => JsonValueKind.True, false => JsonValueKind.False, null => JsonValueKind.Null },
            json.GetProperty("isUnlocked").ValueKind);
    }

    [Fact]
    public void Json_ContainsTheBasisOfTheComparison()
    {
        var area = new AreaResolver(CorrectionSet.LoadEmbedded()).Resolve(new WhiteMageCatalog().Find(16534)!.Area, 100);
        var report = ActionDiagnostics.Create(
            AreaTestData.GameVersion, "0.0.1.0", "ハート・オブ・ラプチャー", AreaTestData.Info(area), area, Analyze(16534, 100));

        var root = JsonDocument.Parse(ActionDiagnostics.ToJson(report)).RootElement;
        var performance = root.GetProperty("performance");
        var comparison = performance.GetProperty("comparisons")[0];

        Assert.Equal(24, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("parsed", performance.GetProperty("status").GetString());
        Assert.Equal("whm-solace-rapture", comparison.GetProperty("ruleId").GetString());
        Assert.Equal(3, comparison.GetProperty("result").GetProperty("firstHigher").GetInt32());
        Assert.Equal("equal", comparison.GetProperty("result").GetProperty("rows")[1].GetProperty("outcome").GetString());
        Assert.Equal(200, comparison.GetProperty("bonusScenario").GetProperty("potency").GetInt32());
        Assert.True(root.TryGetProperty("area", out _));
    }
}
