// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>全ジョブの単体・範囲の比較と、威力減衰の表示。</summary>
public partial class JobComparisonTests
{
    private static readonly Dictionary<uint, (ActionFacts Facts, string NameJa, int Job)> Source = JsonDocument
        .Parse(DescriptionData.Read("comparison_samples_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (
            Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!,
            NameJa: e.GetProperty("nameJa").GetString()!,
            Job: e.GetProperty("job").GetInt32()))
        .ToDictionary(x => x.Facts.Id);

    private static readonly ComparisonRuleSet Rules = ComparisonRuleSet.LoadEmbedded();

    private sealed class Catalog : IActionCatalog
    {
        private readonly WhiteMageCatalog whiteMage = new();

        public Func<ActionFacts, ActionFacts> Change { get; init; } = f => f;

        public ActionFacts? Find(uint actionId) =>
            (Source.TryGetValue(actionId, out var s) ? s.Facts : whiteMage.Find(actionId)) is { } facts ? Change(facts) : null;
    }

    private static ComparisonResult Evaluate(string ruleId, int level = 100, Func<ActionFacts, ActionFacts>? change = null)
    {
        var rule = Rules.Rules.Single(r => r.Id == ruleId);
        return Engine(new PotencyRepository(new Catalog { Change = change ?? (f => f) })).Evaluate(rule, ComparisonContext.ForLevel(rule.Jobs[0], level));
    }

    private static ComparisonEngine Engine(PotencyRepository potencies) =>
        new(Rules, potencies, new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()),
            new Combos.ComboEngine(Combos.ComboRuleSet.LoadEmbedded(), potencies, new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded())));

    private static PerformanceAnalyzer Analyzer()
    {
        var potencies = new PotencyRepository(new Catalog());
        return new(potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()),
            relative: new RelativePotencyEngine(RelativeRuleSet.LoadEmbedded(), potencies, new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()),
                new Combos.ComboEngine(Combos.ComboRuleSet.LoadEmbedded(), potencies, new AreaResolver(CorrectionSet.LoadEmbedded()), new SustainedResolver(SustainedEffectSet.LoadEmbedded()))));
    }

    /// <summary>ペットや設置物が実行する内部の技の日英の名前(Action シート)。説明文がないので、元データのファイルには入らない。</summary>
    private static readonly IReadOnlyDictionary<uint, (string Ja, string En)> InternalNames = new Dictionary<uint, (string Ja, string En)>
    {
        [7440] = ("ステラバースト", "Stellar Burst"), [7441] = ("ステラエクスプロージョン", "Stellar Explosion"), [17904] = ("アビサルドレイン", "Abyssal Drain"), [17907] = ("漆黒の波動", "Flood of Shadow"), [17908] = ("漆黒の剣", "Edge of Shadow"),
        [17909] = ("ブラッドスピラー", "Bloodspiller"), [17915] = ("カーヴ・アンド・スピット", "Carve and Spit"), [25881] = ("シャドウブリンガー", "Shadowbringer"), [36933] = ("ディセスティーム", "Disesteem"),
        [25846] = ("バーニングストライク", "Burning Strike"), [25847] = ("ロックバスター", "Rock Buster"), [25848] = ("エリアルスラッシュ", "Aerial Slash"),
        [25849] = ("地獄の火炎", "Inferno"), [25850] = ("大地の怒り", "Earthen Fury"), [25851] = ("エリアルブラスト", "Aerial Blast"), [25852] = ("地獄の火炎", "Inferno"), [25853] = ("大地の怒り", "Earthen Fury"), [25854] = ("エリアルブラスト", "Aerial Blast"),
    };

    private static string NameEn(uint id) => InternalNames.TryGetValue(id, out var name) ? name.En : Source.TryGetValue(id, out var s) ? s.Facts.EnglishName : WhiteMage.Find(id)!.EnglishName;

    private static readonly WhiteMageCatalog WhiteMage = new();

    private static string NameJa(uint id) => InternalNames.TryGetValue(id, out var name) ? name.Ja : Source.TryGetValue(id, out var s) ? s.NameJa : WhiteMageCatalog.NameJa(id);

    private static IReadOnlyList<string> Japanese(
        uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Normal, int level = 100, Func<uint, int?>? recast = null) =>
        Format(ResxLocalizer.Japanese, id, job, mode, level, recast);

    private static IReadOnlyList<string> Format(
        ILocalizer localizer, uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Normal, int level = 100, Func<uint, int?>? recast = null) =>
        TooltipRow.ToPlain(new PerformanceTooltipFormatter(localizer, NameJa)
            .Format(mode, id, Analyzer().Analyze(id, ComparisonContext.ForLevel(job, level) with { CurrentRecastMs = recast ?? (_ => null) })!));

    // ---- ルールと根拠 ----
    [Fact]
    public void Rules_AreValid_AndCoverNineteenJobs()
    {
        Assert.Empty(Rules.Issues);
        Assert.Equal(60, Rules.Rules.Count(r => r.Basis != null && r.Pairing == ComparisonPairing.SingleVersusArea));
        Assert.Equal(10, Rules.Rules.Count(r => r.Pairing == ComparisonPairing.FalloffVersusArea));
        Assert.Equal(19, Rules.Rules.SelectMany(r => r.Jobs).Distinct().Count());
        Assert.All(Rules.Rules.Where(r => r.Basis == ComparisonBasis.SameSlot), r => Assert.False(string.IsNullOrWhiteSpace(r.Evidence)));
    }

    /// <summary>Lv100 で、すべての組が、解析できた単体と範囲の組になっている。</summary>
    [Fact]
    public void EveryPair_IsSingleVersusArea()
    {
        Assert.All(Rules.Rules.Where(r => r.Basis != null && r.Pairing == ComparisonPairing.SingleVersusArea), rule =>
        {
            var result = Evaluate(rule.Id);
            Assert.Equal(ComparisonStatus.Comparable, result.Status);
            Assert.False(Assert.Single(result.Baseline).HitsMultipleTargets);
            Assert.True(Assert.Single(result.Candidate).HitsMultipleTargets);

            // 継続ダメージだけの技(土遁の術)は、直接威力では上回らない。継続ダメージを含めた比較で上回る。
            if (result.Candidate[0].Component == null)
            {
                Assert.Null(result.Table!.FirstHigher);
                Assert.NotNull(result.Practical!.Primary!.Trend.FirstHigher);
                return;
            }

            Assert.NotNull(result.Table!.FirstHigher);
        });
    }

    /// <summary>リキャスト共有の根拠は、リキャストグループ。時間が同じだけの技は組にしない。</summary>
    [Fact]
    public void SharedRecast_MeansTheSameCooldownGroup()
    {
        var catalog = new Catalog();
        Assert.All(Rules.Rules.Where(r => r.Basis == ComparisonBasis.SharedRecast), rule =>
        {
            var groups = rule.Baseline.Concat(rule.Candidate).SelectMany(s => s.Series).Select(id => catalog.Find(id)!.CooldownGroup).Distinct();
            Assert.NotEqual(ActionFacts.GlobalCooldownGroup, Assert.Single(groups));
        });

        // ダブルチェックとチェックメイト、オンスロートとアップヒーバルは、どちらも30秒だが共有していない。
        Assert.DoesNotContain(Rules.Rules, r => Uses(r, 36979) || Uses(r, 36980) || Uses(r, 7386));

        static bool Uses(ComparisonRule r, uint id) => r.Baseline.Concat(r.Candidate).Any(s => s.Series.Contains(id));
    }

    [Fact]
    public void SharedRecast_IsConditional_WhenTheGroupDiffers()
    {
        var result = Evaluate("war-upheaval-orogeny", change: f => f.Id == 25752 ? f with { CooldownGroup = 20 } : f);

        Assert.Equal(ComparisonStatus.Conditional, result.Status);
        Assert.Equal(ComparisonReason.RecastNotShared, Assert.Single(result.Reasons).Reason);
    }

    /// <summary>リソースが共通のアビリティは、GCD でなくても比べられる。GCD とアビリティの組は比べない。</summary>
    [Fact]
    public void SharedResource_AllowsTwoAbilities_ButNotAMixture()
    {
        Assert.Equal(ComparisonStatus.Comparable, Evaluate("sam-kenki").Status);
        var mixed = Evaluate("sam-kenki", change: f => f.Id == 7491 ? f with { CooldownGroup = ActionFacts.GlobalCooldownGroup } : f);
        Assert.Contains(mixed.Reasons, r => r.Reason == ComparisonReason.NotGlobalCooldown);
    }

    [Fact]
    public void SameSlot_WithoutEvidence_IsRejected()
    {
        var rules = ComparisonRuleSet.Parse("""
            {"schemaVersion":1,"rules":[{"id":"x","kind":"targetCount","metric":"damage","jobs":[24],"basis":"sameSlot","baseline":[{"series":[1]}],"candidate":[{"series":[2]}]}]}
            """);

        Assert.Empty(rules.Rules);
        Assert.Single(rules.Issues);
    }

    // ---- 対象数 ----
    [Theory]
    [InlineData("war-beast-gauge", 100, null, 4)]
    [InlineData("war-beast-gauge", 60, null, 3)]
    [InlineData("war-upheaval-orogeny", 100, null, 3)]
    [InlineData("sam-senei-guren", 100, 2, 3)]
    [InlineData("smn-energy", 100, 2, 3)]
    [InlineData("pld-holy", 100, 4, 5)]
    [InlineData("pld-holy", 72, 3, 4)]
    [InlineData("blm-polyglot", 100, null, 2)]
    [InlineData("gnb-cartridge", 100, null, 2)]
    [InlineData("nin-two-mudra", 93, null, 2)]
    [InlineData("nin-two-mudra", 94, null, 3)]
    [InlineData("rpr-deaths-design", 100, 3, 4)]
    [InlineData("mnk-chakra", 60, null, 4)]
    [InlineData("pct-magenta", 100, null, 3)]
    [InlineData("drk-carve-abyssal", 60, null, 3)]
    [InlineData("drk-carve-abyssal", 100, null, 3)]
    public void Thresholds_FollowTheLevel(string rule, int level, int? equal, int higher)
    {
        var table = Evaluate(rule, level).Table!;

        Assert.Equal(equal is { } n ? [n] : [], table.EqualTargets);
        Assert.Equal(higher, table.FirstHigher);
    }

    // ---- 条件付きの威力 ----
    /// <summary>同じ状態の威力が両側にあれば、両方をその値にして比べる。</summary>
    [Fact]
    public void Variants_PairTheSameCondition()
    {
        var variants = Evaluate("pld-holy").Variants;

        Assert.Equal([(500, 250), (700, 350)], variants.Select(v => (v.Baseline.Value, v.Candidate.Value)));
        Assert.All(variants, v => Assert.Equal((2, 3), (Assert.Single(v.Table.EqualTargets), v.Table.FirstHigher)));
    }

    /// <summary>片側にしかない条件では、相手は無条件の値のまま。</summary>
    [Fact]
    public void Variants_KeepTheOtherSideUnconditional()
    {
        Assert.Equal((550, 250, 3), Flatten(Assert.Single(Evaluate("nin-ninki").Variants)));
        Assert.Contains((620, 200, 4), Evaluate("rpr-gibbet").Variants.Select(Flatten));

        static (int, int, int?) Flatten(ConditionalVariant v) => (v.Baseline.Value, v.Candidate.Value, v.Table.FirstHigher);
    }

    /// <summary>
    /// 乱れ撃ちはリフルジェントアローも3回攻撃にするが、その説明文には書かれていない。片側だけの値で比べない。
    /// 以前は乱れ撃ちの条件を比較から外していた(ignoredConditions)。複数回攻撃の解析で、乱れ撃ちの説明文の回数を両側の比較に使う(2026-12-23)。
    /// </summary>
    [Fact]
    public void Barrage_IsUsedForBothSides()
    {
        var variant = Assert.Single(Evaluate("brd-hawks-eye").Variants);
        Assert.Equal((840m, 300m), (PotencyCalculator.MainTarget(variant.Baseline), PotencyCalculator.MainTarget(variant.Candidate)));
    }

    // ---- リキャスト ----
    /// <summary>必殺剣・紅蓮の基礎値は120秒だが、Lv94 の特性で60秒になる。基礎値の秒数を、現在の値のように書かない。</summary>
    [Theory]
    [InlineData(60000, "リキャストを共有、リキャスト60秒で同じ。説明文の威力")]
    [InlineData(120000, "リキャストを共有、リキャスト120秒で同じ。説明文の威力")]
    [InlineData(null, "リキャストを共有。説明文の威力")]
    public void Recast_UsesTheCurrentValue(int? current, string expected)
    {
        var detailed = Japanese(7496, 34, TooltipDisplayMode.Detailed, recast: _ => current);
        Assert.Contains(detailed, l => l.StartsWith("比較条件: ", StringComparison.Ordinal) && l.Contains(expected));
        Assert.Contains(
            $"リキャスト: 必殺剣・閃影 現在{(current is { } ms ? $"{ms / 1000}秒" : "不明")}・基礎値120秒、GCD なし・固有のリキャスト 120秒・最大チャージ 0、"
                + $"必殺剣・紅蓮 現在{(current is { } m ? $"{m / 1000}秒" : "不明")}・基礎値120秒、GCD なし・固有のリキャスト 120秒・最大チャージ 0",
            Japanese(7496, 34, TooltipDisplayMode.Developer, recast: _ => current));
    }

    /// <summary>標準の Tooltip と同じく 10 ミリ秒未満を切り捨てる。片方しか読めないか、値が違えば、同じとは書かない。</summary>
    [Fact]
    public void Recast_IsTruncated_AndNotAssertedWhenItDiffers()
    {
        Assert.Contains(Japanese(3550, 21, TooltipDisplayMode.Detailed, recast: _ => 2479), l => l.Contains("リキャスト2.47秒で同じ"));
        Assert.DoesNotContain(Japanese(3550, 21, TooltipDisplayMode.Detailed, recast: id => id == 3550 ? 2500 : 2400), l => l.Contains("秒で同じ"));
        Assert.DoesNotContain(Japanese(3550, 21, TooltipDisplayMode.Detailed, recast: id => id == 3550 ? 2500 : null), l => l.Contains("秒で同じ"));
    }

    /// <summary>現在の値を読めなければ、どの組でも、詳細表示に基礎値の秒数を出さない。</summary>
    [Fact]
    public void Recast_BaseValueIsNeverShownAsCurrent() => Assert.All(Rules.Rules.Where(r => r.Basis != null), rule =>
        Assert.All(rule.Baseline.Concat(rule.Candidate), s =>
            Assert.DoesNotContain(Japanese(s.Series[^1], rule.Jobs[0], TooltipDisplayMode.Detailed), l => l.Contains("秒で同じ"))));

    // ---- 合計とみなす多段攻撃 ----
    [Theory]
    [InlineData(60, 510)]
    [InlineData(93, 510)]
    [InlineData(94, 540)]
    public void CarveAndSpit_IsTreatedAsATotal(int level, int potency)
    {
        var result = Evaluate("drk-carve-abyssal", level);
        var component = result.Baseline[0].Component!;

        Assert.Equal((potency, 1, 3), (component.Value, component.Hits, component.HitsInTotal));
        Assert.Equal((potency, 720m), (result.Table!.Rows[2].Baseline, result.Table.Rows[2].Candidate));
        Assert.Contains(
            $"カーヴ・アンド・スピットの威力{potency}は、3回の攻撃の合計とみなす(外部資料とログの集計による)",
            Japanese(3641, 32, TooltipDisplayMode.Detailed, level));
    }

    /// <summary>例外はアクションと文の両方で限定する。説明文が変わったら、比較しない状態に戻る。</summary>
    [Fact]
    public void HitTotal_IsLimitedToTheVerifiedAction()
    {
        var set = HitTotalSet.LoadEmbedded();
        Assert.Empty(set.Issues);
        Assert.Equal([3643u], set.Actions.Select(a => a.ActionId));

        var changed = Evaluate("drk-carve-abyssal", change: f => f.Id == 3643 ? f with { EnglishDescription = f.EnglishDescription.Replace("540", "600") } : f);
        Assert.Equal(ComparisonStatus.Indeterminate, changed.Status);

        const string text = "Delivers a threefold attack with a potency of 540.";
        Assert.Equal(PotencyStatus.Unsupported, PotencyParser.Parse(1, text, 32, 100).Status);
        Assert.Equal(PotencyStatus.Unsupported, PotencyParser.Parse(1, text.Replace("three", "four"), 32, 100, set.Find(3643)).Status);

        var each = Assert.Single(PotencyParser.Parse(1, "Delivers a threefold attack, each hit with a potency of 180.", 32, 100, set.Find(3643)).Components);
        Assert.Equal((3, null), (each.Hits, each.HitsInTotal));
    }

    [Theory]
    [InlineData("""{"actionId":1,"hits":3,"expectedLines":["x"],"evidence":"","sources":["x"]}""")]
    [InlineData("""{"actionId":1,"hits":3,"expectedLines":["x"],"evidence":"x","sources":[]}""")]
    [InlineData("""{"actionId":1,"hits":1,"expectedLines":["x"],"evidence":"x","sources":["x"]}""")]
    public void HitTotal_RequiresEvidence(string action)
    {
        var set = HitTotalSet.Parse($$"""{"schemaVersion":2,"actions":[{{action}}]}""");
        Assert.Single(set.Issues);
        Assert.Null(set.Find(1));
    }

    // ---- 表示 ----
    [Theory]
    [InlineData(21, 3550, "4体以上でフェルクリーヴより高威力(範囲はすべての敵に命中時)")]
    [InlineData(21, 3549, "4体以上でデシメートより低威力(範囲はすべての敵に命中時)")]
    [InlineData(34, 7496, "2体で必殺剣・閃影と同威力、3体以上で必殺剣・閃影より高威力(範囲はすべての敵に命中時)")]
    [InlineData(39, 24384, "3体以上でジビトゥより高威力(条件によっては4体以上)(範囲はすべての敵に命中時)")]
    [InlineData(39, 24383, "3体以上でギロティンより低威力(条件によっては4体以上)(範囲はすべての敵に命中時)")]
    [InlineData(32, 3641, "3体以上でカーヴ・アンド・スピットより高威力(範囲はすべての敵に命中時)")]
    [InlineData(39, 24390, "4体以上でシーフスウェーズより低威力(範囲はすべての敵に命中時)")]
    [InlineData(39, 24392, "3体以上でストークスウェーズより高威力(範囲はすべての敵に命中時)")]
    public void Normal_IsOneLine(int job, uint id, string expected) => Assert.Equal([expected], WithoutRelative(Japanese(id, job)));

    /// <summary>相対威力(「○○比：」で始まる項目)を除いた行。相対威力は JobComparisonTests.RelativeJobs.cs で確かめる。</summary>
    private static IReadOnlyList<string> WithoutRelative(IReadOnlyList<string> lines)
    {
        var at = lines.ToList().FindIndex(l => l.Contains("比：", StringComparison.Ordinal) || l.Contains("比（", StringComparison.Ordinal) || l.StartsWith("vs ", StringComparison.Ordinal) || l.Contains("を1.00とした相対威力", StringComparison.Ordinal));
        return at < 0 ? lines : WithoutRelative([.. lines.Take(at), .. lines.Skip(at + 1).SkipWhile(l => l.StartsWith(" ・", StringComparison.Ordinal))]);
    }

    [Fact]
    public void Detailed_ShowsTotalsVariantsAndBasis() => Assert.Equal(
        [
            "2体以上で六道輪廻より高威力(条件付きの威力では3体以上)",
            "威力の比較(敵N体のうち、範囲技はN体すべて、単体技は1体に命中する場合)",
            " ・口寄せの術・大蝦蟇: 250×N",
            " ・六道輪廻: 400",
            "比較条件: 有効レベル100、リキャストを共有。"
                + "説明文の威力だけの理論値(バフ・追加効果・リソース獲得は含まず、最適行動の判定ではない)",
            "条件付きの威力(状態) 250対550: 3体以上で上回る",
        ],
        WithoutRelative(Japanese(7401, 30, TooltipDisplayMode.Detailed)));

    [Fact]
    public void Falloff_IsShown_WithAndWithoutAComparison()
    {
        Assert.Equal(
            ["2体以上でゼノグロシーより高威力(範囲はすべての敵に命中時)", "威力減衰: 主対象600、2体目以降450(残り75%)、合計は2体で1050・3体で1500"], WithoutRelative(Japanese(7422, 25)));
        Assert.Equal(["威力減衰: 主対象720、2体目以降360(残り50%)、合計は2体で1080・3体で1440"], WithoutRelative(Japanese(25753, 21)));
        Assert.Contains("威力減衰: 主対象650、2体目以降292.5(残り45%)、合計は2体で942.5・3体で1235", Japanese(7525, 35));
    }

    /// <summary>威力が条件で決まる技は、通常表示では割合だけ、詳細表示では条件ごとの値を出す。</summary>
    [Fact]
    public void Falloff_WithOnlyConditionalPotency()
    {
        Assert.Equal(["威力減衰: 2体目以降は主対象の50%"], WithoutRelative(Japanese(7404, 23)));

        // 割合と条件の種類が同じ3つの値は、見出しに共通の割合と条件を1回だけ書く。
        var stacks = Japanese(7404, 23, TooltipDisplayMode.Detailed).ToList();
        var heading = stacks.IndexOf("威力減衰: 2体目以降は主対象の50%[スタック]");
        Assert.True(heading >= 0);
        Assert.Equal(3, stacks.Skip(heading + 1).TakeWhile(l => l.StartsWith(" ・主対象", StringComparison.Ordinal)).Count());
        Assert.Contains("威力減衰: 主対象1000、2体目以降400(残り40%)、合計は2体で1400・3体で1800[状態]", Japanese(16459, 19, TooltipDisplayMode.Detailed));
    }

    /// <summary>全アクション、全モード、日英で、文言の欠落や書式の誤りがなく、減衰があれば必ず表示する。</summary>
    [Fact]
    public void AllActions_AreFormatted()
    {
        var analyzer = Analyzer();
        var formatters = new[] { ResxLocalizer.Japanese, ResxLocalizer.English }.Select(l => new PerformanceTooltipFormatter(l, NameJa)).ToList();
        Assert.All(Source.Values, s =>
        {
            foreach (var level in new[] { 50, 70, 90, 100 })
            {
                var info = analyzer.Analyze(s.Facts.Id, ComparisonContext.ForLevel(s.Job, level))!;
                foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
                {
                    Assert.All(formatters, f => Assert.All(f.Format(mode, s.Facts.Id, info), l => Assert.False(string.IsNullOrWhiteSpace(l) || l.Contains("{0}"))));
                }

                var falloff = info.Profile.Components.Count(c => c is { Kind: PotencyKind.Damage, Falloff: not null });
                Assert.Equal(falloff, TooltipRow.ToPlain(formatters[0].Format(TooltipDisplayMode.Detailed, s.Facts.Id, info))
                    .Count(l => l.StartsWith("威力減衰: 主対象", StringComparison.Ordinal) || l.StartsWith(" ・主対象", StringComparison.Ordinal)));
            }
        });
    }

    [Fact]
    public void Json_HasBasisAndVariants()
    {
        var info = Analyzer().Analyze(16458, ComparisonContext.ForLevel(19, 100))!;
        info = info with { Comparisons = info.Comparisons.Select(c => c with { Baseline = c.Baseline.Select(s => s with { CurrentRecastMs = 2490 }).ToList() }).ToList() };
        var comparison = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions).GetProperty("comparisons")[0];

        Assert.Equal("sharedResource", comparison.GetProperty("basis").GetString());
        Assert.Equal(2, comparison.GetProperty("variants").GetArrayLength());
        Assert.Equal((25, 2490), (comparison.GetProperty("baseline")[0].GetProperty("recast100ms").GetInt32(), comparison.GetProperty("baseline")[0].GetProperty("currentRecastMs").GetInt32()));
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("candidate")[0].GetProperty("currentRecastMs").ValueKind);
    }
}
