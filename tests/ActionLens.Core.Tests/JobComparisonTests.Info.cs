// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>相対威力の情報の分類(必須・根拠・詳しい条件・補足)と、並びと、そろえるまとまり。</summary>
public partial class JobComparisonTests
{
    private static readonly (ILocalizer Loc, Func<uint, string> Name)[] Languages = [(ResxLocalizer.Japanese, NameJa), (ResxLocalizer.English, NameEn)];

    /// <summary>ルールにあるすべての技の、レベルごとの相対威力(計算できたもの)。</summary>
    private static IEnumerable<IReadOnlyList<RelativePotencyResult>> EveryRelative()
    {
        var engine = RelativeEngine();
        return from rule in RelativeRules.Rules
               from id in rule.Actions.SelectMany(a => a.Series).Distinct()
               from level in new[] { 30, 50, 70, 80, 90, 100 }
               let results = engine.Compare(id, ComparisonContext.ForLevel(rule.Jobs[0], level)).Where(r => r.Computed).ToList()
               where results.Count > 0
               select (IReadOnlyList<RelativePotencyResult>)results;
    }

    private static IReadOnlyList<string> Rendered(IReadOnlyList<TooltipLine> lines, TooltipInfoSettings settings) => TooltipRow.ToPlain(TooltipBlocks.Render(lines, settings));

    /// <summary>制約はすべて分類してある。推定値の注意だけが補足で、必須でない制約の短い注記は必須になる。</summary>
    [Fact]
    public void Constraints_AreAllClassified()
    {
        foreach (var constraint in Enum.GetValues<RelativeConstraint>())
        {
            var note = ConstraintNote.Of(constraint);
            Assert.Equal(note.Topic == ConstraintTopic.Estimate, note.Kind == TooltipInfoKind.Supplement);
            Assert.NotEqual(TooltipInfoKind.Evidence, note.Kind);
            Assert.False(note.HasBrief && note.Kind == TooltipInfoKind.Required, constraint.ToString());
        }

        // 短い注記も残さないのは、結果の読み方を変えない説明だけ。
        Assert.Equal(
            [
                RelativeConstraint.CurrentRecast, RelativeConstraint.DamageOverTimeNotActionTime, RelativeConstraint.ChannelBlocksAbilities,
                RelativeConstraint.PetDurationNotActionTime, RelativeConstraint.WaitNotActionTime,
            ],
            Enum.GetValues<RelativeConstraint>().Where(c => ConstraintNote.Of(c) is { Kind: TooltipInfoKind.Conditions, HasBrief: false }));
    }

    /// <summary>
    /// すべての技・レベル・日英で、選択できる情報をすべて隠しても、倍率・比べ方・結果の読み方を変える制約・前提が必須の文で残る。
    /// すべて表示すれば、短い注記ではなく詳しい文が出る。開発者表示では、制約の全文と名前が出る。
    /// </summary>
    [Fact]
    public void Relative_AllOff_KeepsTheMeaningOfTheRatio()
    {
        var seen = new HashSet<RelativeConstraint>();
        foreach (var results in EveryRelative())
        {
            foreach (var (loc, name) in Languages)
            {
                var formatter = new RelativePotencyTooltipFormatter(loc, name);
                var lines = formatter.Lines(TooltipDisplayMode.Detailed, results);
                var (none, all) = (Rendered(lines, TooltipInfoSettings.None), Rendered(lines, TooltipInfoSettings.All));
                var developer = Rendered(formatter.Lines(TooltipDisplayMode.Developer, results), TooltipInfoSettings.None.For(TooltipDisplayMode.Developer));
                Assert.All(all.Concat(none).Concat(developer), l => Assert.DoesNotContain('\u2212', l)); // Axis フォントにないマイナス記号
                string Text(string key) => loc.Get($"Perf.Relative.{key}");
                bool Has(IReadOnlyList<string> shown, string text) => shown.Any(l => l.EndsWith($": {text}", StringComparison.Ordinal));

                Assert.Contains(none, l => l.StartsWith($" ・{Text("MethodLabel")}: ", StringComparison.Ordinal));
                Assert.Contains(none, l => l.StartsWith($" ・{Text("PremiseLabel")}: ", StringComparison.Ordinal));
                foreach (var result in results)
                {
                    // 必須の行(倍率など)は、設定にかかわらず同じ文で残る。
                    Assert.All(lines.Where(l => l.Parts is [{ Kind: TooltipInfoKind.Required, BriefOf: null }]), l => Assert.Contains(TooltipRow.ToPlain(l.Text), none));
                    foreach (var constraint in result.Constraints.Except([RelativeConstraint.CurrentRecast]))
                    {
                        // 属性状態の詳細では、スタック数は倍率の行に、詠唱は行動時間の行に書く。
                        if (result.State != null && constraint is RelativeConstraint.StackDependent or RelativeConstraint.CastLongerThanGcd && results.All(r => r.State != null))
                        {
                            continue;
                        }

                        seen.Add(constraint);
                        var note = ConstraintNote.Of(constraint);
                        Assert.True(Has(all, Text($"Constraint.{constraint}")), $"{result.ActionId} {constraint}");
                        Assert.True(Has(developer, Text($"Constraint.{constraint}")), $"{result.ActionId} {constraint}");
                        if (note.Kind == TooltipInfoKind.Required)
                        {
                            Assert.True(Has(none, Text($"Constraint.{constraint}")), $"{result.ActionId} {constraint}");
                        }
                        else
                        {
                            Assert.False(Has(none, Text($"Constraint.{constraint}")), $"{result.ActionId} {constraint}");
                        }

                        if (note.HasBrief)
                        {
                            Assert.True(Has(none, Text($"ConstraintBrief.{constraint}")), $"{result.ActionId} {constraint}");
                            Assert.False(Has(all, Text($"ConstraintBrief.{constraint}")), $"{result.ActionId} {constraint}");
                        }
                    }

                    if (result.Constraints.Count > 0)
                    {
                        Assert.Contains(developer, l => l.Contains(string.Join(", ", result.Constraints), StringComparison.Ordinal));
                    }
                }
            }
        }

        Assert.True(seen.Count > 20, string.Join(", ", seen));
    }

    /// <summary>資料別の推定値は、補足を隠せば注意ごと消え、表示すれば出典・係数・推定の条件が同じ行に付く。補正を反映していないことは必ず残る。</summary>
    [Fact]
    public void PetEstimates_AreSupplements_WithTheirSource()
    {
        var count = 0;
        foreach (var results in EveryRelative().Where(r => r is [{ Pet: not null }]))
        {
            var result = results[0];
            foreach (var (loc, name) in Languages)
            {
                var lines = new RelativePotencyTooltipFormatter(loc, name).Lines(TooltipDisplayMode.Detailed, results);
                var label = $" ・{loc.Get("Perf.Relative.PetEstimateLabel")}: ";
                var caution = $" ・{loc.Get("Perf.Relative.Topic.Estimate")}: ";
                var hidden = Rendered(lines, new TooltipInfoSettings { ShowSupplements = false });
                Assert.DoesNotContain(hidden, l => l.StartsWith(label, StringComparison.Ordinal) || l.StartsWith(caution, StringComparison.Ordinal));
                Assert.Contains(Rendered(lines, TooltipInfoSettings.None), l => l.StartsWith($" ・{loc.Get("Perf.Relative.Topic.Attacker")}: ", StringComparison.Ordinal));

                // 補足だけを出しても、出典と注意が一緒に出る。
                var shown = Rendered(lines, new TooltipInfoSettings { ShowEvidence = false, ShowConditions = false }).Where(l => l.StartsWith(label, StringComparison.Ordinal)).ToList();
                Assert.Equal(result.Pet!.Estimates.Count, shown.Count);
                foreach (var (estimate, line) in result.Pet.Estimates.Zip(shown))
                {
                    count++;
                    Assert.Contains(loc.Get($"Perf.Relative.PetSource.{estimate.Id}"), line, StringComparison.Ordinal);
                    Assert.Contains($"×{estimate.Factor:0.##}", line, StringComparison.Ordinal);
                    if (estimate.Condition == PetEstimateCondition.PlayerUnderDarkside)
                    {
                        Assert.Contains(loc == ResxLocalizer.Japanese ? "暗黒中の自身を1.00として" : "under Darkside as 1.00", line, StringComparison.Ordinal);
                    }
                }

                Assert.Equal(shown.Count > 0, Rendered(lines, TooltipInfoSettings.All).Any(l => l.StartsWith(caution, StringComparison.Ordinal)));
            }
        }

        Assert.True(count > 0);
    }

    /// <summary>倍率、読み方を決める注記、推定値、根拠、詳しい条件の順に書く。</summary>
    [Fact]
    public void Relative_Detailed_Order()
    {
        var lines = Lines(ResxLocalizer.Japanese, LivingShadow, 32, mode: TooltipDisplayMode.Detailed).ToList();
        string[] starts =
        [
            "基本範囲コンボを1.00とした相対威力", " ・全攻撃の命中時: ", " ・比べ方: ", " ・攻撃の主体: ", " ・計算範囲: ", " ・補正込みの推定: ", " ・推定の注意: ",
            " ・全攻撃の命中時の式: ", " ・攻撃の内訳: ", " ・基準: ", " ・時間: ", " ・行動時間: ", " ・前提: ", "威力減衰: ",
        ];
        var positions = starts.Select(s => lines.FindIndex(l => l.StartsWith(s, StringComparison.Ordinal))).ToList();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.Order(), positions);
    }

    /// <summary>条件名の付く長い項目名を、注記や詳しい条件の短い項目名と同じまとまりに入れない(長い文が狭い列で折り返される)。</summary>
    [Fact]
    public void Relative_LongLabels_DoNotShareAGroupWithNotes()
    {
        foreach (var results in EveryRelative())
        {
            foreach (var (loc, name) in Languages)
            {
                foreach (var line in TooltipBlocks.Render(new RelativePotencyTooltipFormatter(loc, name).Lines(TooltipDisplayMode.Detailed, results), TooltipInfoSettings.All))
                {
                    if (TooltipRow.TryParse(line, out var group, out var label, out _) && (group.EndsWith(":note", StringComparison.Ordinal) || group.EndsWith(":detail", StringComparison.Ordinal)))
                    {
                        Assert.True(label.Sum(c => c < 0x2000 ? 1 : 2) <= 17, $"{group} {label}");
                    }
                }
            }
        }
    }

    /// <summary>威力・回復は時刻より前に書く。防御効果の時刻がある技だけは、時刻が主な結果なので先に書く。</summary>
    [Fact]
    public void Order_PutsConclusionsBeforeTimes()
    {
        static IReadOnlyList<TooltipLine> One(string text) => [TooltipLine.Required(text)];
        IEnumerable<string> Arrange(bool defensive) =>
            TooltipOrder.Arrange(One("範囲"), One("時刻"), defensive, One("目安"), One("移動"), One("威力")).Select(l => l.Text);

        Assert.Equal(["範囲", "威力", "時刻", "目安", "移動"], Arrange(false));
        Assert.Equal(["範囲", "時刻", "目安", "移動", "威力"], Arrange(true));
    }

    /// <summary>土遁の術の範囲にとどまることは結果の成立条件なので、詳しい条件を隠しても短い注記で残る。</summary>
    [Fact]
    public void ComboGauge_KeepsTheAreaCondition()
    {
        var potencies = new PotencyRepository(new Catalog());
        var areas = new Areas.AreaResolver(Areas.CorrectionSet.LoadEmbedded());
        var sustained = new Sustained.SustainedResolver(Sustained.SustainedEffectSet.LoadEmbedded());
        var combos = new Combos.ComboEngine(Combos.ComboRuleSet.LoadEmbedded(), potencies, areas, sustained);
        var info = new PerformanceAnalyzer(potencies, Engine(potencies), sustained, new Healing.HealEstimator(Healing.HealModelSet.LoadEmbedded()), combos)
            .Analyze(16488, ComparisonContext.ForLevel(30, 100))!;
        var lines = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, NameJa).Lines(TooltipDisplayMode.Detailed, 16488, info);
        Assert.Contains("敵が土遁の術の範囲にとどまる場合の比較（土遁の術自体の継続ダメージは含めない）", Rendered(lines, TooltipInfoSettings.None));
        Assert.Contains(Rendered(lines, TooltipInfoSettings.All), l => l.StartsWith("土遁の術自体の継続ダメージは、どちらのコンボを選んでも同じなので含めない", StringComparison.Ordinal));
    }
}
