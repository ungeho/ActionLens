// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class SustainedTests
{
    /// <summary>tools/ActionPotencyReport が出力した、継続効果を持つアクションの説明文(白魔道士以外)。</summary>
    private static readonly Dictionary<uint, (int Job, ActionFacts Facts)> Samples = JsonDocument
        .Parse(DescriptionData.Read("sustained_samples_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (Job: e.GetProperty("job").GetInt32(), Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!))
        .ToDictionary(x => x.Facts.Id);

    private static readonly SustainedEffectSet Data = SustainedEffectSet.LoadEmbedded();

    private static IEnumerable<uint> AllIds => Samples.Keys.Concat(WhiteMageCatalog.Ids);

    private static PotencyProfile Profile(uint id, int level = 100) => Samples.TryGetValue(id, out var s)
        ? PotencyParser.Parse(id, s.Facts.EnglishDescription, s.Job, level)
        : WhiteMageCatalog.Parse(id, level);

    private static PotencyTimeline Resolve(uint id, int level = 100, SustainedEffectSet? data = null) =>
        new SustainedResolver(data ?? Data).Resolve(Profile(id, level));

    private static PotencyTimeline ResolveText(string description, uint id = 999999) =>
        new SustainedResolver(Data).Resolve(PotencyParser.Parse(id, description, 24, 100));

    private static IReadOnlyList<string> Format(uint id, TooltipDisplayMode mode, int level = 100, ResxLocalizer? loc = null) =>
        new SustainedTooltipFormatter(loc ?? ResxLocalizer.Japanese).Format(mode, Resolve(id, level));

    [Fact]
    public void EmbeddedData_IsValid()
    {
        Assert.Empty(Data.Issues);
        Assert.NotEmpty(Data.Actions);
        Assert.All(Data.Actions, a => Assert.Contains(a.ActionId, AllIds));
        Assert.All(AllIds, id => Assert.Empty(Resolve(id).Issues));
    }

    /// <summary>実機で測定した技の回数。設置型だからといって、追加の tick があるとは限らない。</summary>
    [Theory]
    [InlineData(3569, 1, 9, 900)] // アサイラム
    [InlineData(188, 1, 6, 600)] // 野戦治療の陣
    [InlineData(24298, 0, 5, 500)] // ケーラコレ
    [InlineData(24302, 0, 5, 650)] // ピュシスII
    [InlineData(137, 0, 6, 1500)] // リジェネ
    [InlineData(803, 0, 7, 560)] // 光の囁き
    public void MeasuredTicks(uint id, int initial, int total, int potency)
    {
        var s = Assert.Single(Resolve(id).Sustained);

        Assert.Equal((new TickCount(initial, total, total), ValueBasis.Measured), (s.Ticks!.Value, s.Ticks.Basis));
        Assert.Equal(new PotencyTotal(potency, potency, ValueBasis.Measured), s.BaseTotal);
        Assert.Equal((3m, ValueBasis.Measured), (s.IntervalSeconds!.Value, s.IntervalSeconds.Basis));
    }

    /// <summary>アサイラムの10%は設置時にも継続にも乗り、ピュシスIIの10%は自身に乗らない。</summary>
    [Fact]
    public void OwnModifier_FollowsTheMeasurement()
    {
        var asylum = Assert.Single(Resolve(3569).Sustained);
        Assert.Equal(new PotencyTotal(990, 990, ValueBasis.Measured), asylum.ModifiedTotal);
        Assert.Equal(new TickValues(110, 110), asylum.ModifiedTicks);
        Assert.Equal((100, 900m), (asylum.Component.Value, asylum.BaseTotal!.Maximum)); // 補正前の値も残す

        var physis = Assert.Single(Resolve(24302).Sustained);
        Assert.Equal((10, 15), (physis.Modifiers[0].Percent, physis.Modifiers[0].DurationSeconds));
        Assert.Null(physis.ModifiedTotal);
        Assert.Null(physis.ModifiedTicks);
        Assert.False(physis.Modifiers[0].PeriodicTick!.Value);
        Assert.Equal(10, Assert.Single(Resolve(24302, 90).Sustained).Modifiers[0].DurationSeconds);
    }

    /// <summary>10%上昇は Lv78 の特性で付く。割合は説明文から読むので、シンク中は自動的に外れる。</summary>
    [Fact]
    public void Asylum_HasNoModifier_BeforeTheTrait()
    {
        var s = Assert.Single(Resolve(3569, 76).Sustained);

        Assert.Empty(s.Modifiers);
        Assert.Null(s.ModifiedTotal);
        Assert.Equal(900, s.BaseTotal!.Maximum);
    }

    /// <summary>着弾との合計と、その根拠。</summary>
    [Theory]
    [InlineData(37010, 250, 1125, ValueBasis.Assumed)] // メディガ
    [InlineData(16532, 85, 935, ValueBasis.Assumed)] // ディア
    [InlineData(7388, 300, 800, ValueBasis.Assumed)] // シェイクオフ(バリアは合計に入れない)
    public void Combined_AddsTheImmediateEffect(uint id, int immediate, int total, ValueBasis basis)
    {
        var c = Assert.Single(Resolve(id).Combined);

        Assert.Equal(immediate, c.Immediate.Value);
        Assert.Equal(new PotencyTotal(total, total, basis), c.Total);
    }

    /// <summary>コンボで付く継続効果は、コンボ成立時の着弾とだけ組にする。</summary>
    [Fact]
    public void Combined_MatchesTheCombo() =>
        Assert.Equal([660m, 700m], Resolve(25772).Combined.Select(c => c.Total.Maximum));

    /// <summary>継続ダメージと回復、条件付きの継続効果は、着弾と合算しない。</summary>
    [Theory]
    [InlineData(24314)] // エウクラシア・ドシスIII
    [InlineData(25830)] // 再生の炎
    [InlineData(37011)] // ディヴァインカレス
    [InlineData(34570)] // 大掃除
    [InlineData(23288)] // 鬼宿脚
    public void Combined_IsEmpty_WhenNotSimultaneous(uint id) => Assert.Empty(Resolve(id).Combined);

    [Theory]
    [InlineData(3639, 6, 300)] // ソルトアース
    [InlineData(18880, 7, 560)] // 土遁の術
    [InlineData(7418, 11, 1320)] // フレイムスロアー
    public void PublishedTicks_AreMarked(uint id, int ticks, int potency)
    {
        var s = Assert.Single(Resolve(id).Sustained);

        Assert.Equal((ticks, ValueBasis.PublicSource), (s.Ticks!.Value.Maximum, s.Ticks.Basis));
        Assert.Equal(new PotencyTotal(potency, potency, ValueBasis.PublicSource), s.BaseTotal);
    }

    [Fact]
    public void Seraphism_KeepsTheRangeOfTicks()
    {
        var s = Assert.Single(Resolve(37014).Sustained);

        Assert.Equal((700m, 800m), (s.BaseTotal!.Minimum, s.BaseTotal.Maximum));
        Assert.Equal(EffectActor.Unknown, s.Actor.Value);
        Assert.Contains("700〜800", Format(37014, TooltipDisplayMode.Normal)[0]);
    }

    /// <summary>6回の後に 600 を足した値にはしない。</summary>
    [Fact]
    public void PhantomFlurry_KeepsExclusiveUsesApart()
    {
        var s = Assert.Single(Resolve(23288).Sustained);
        var use = Assert.Single(s.ExclusiveUses);

        Assert.Equal((1200m, 1600m), (s.BaseTotal!.Maximum, use.Total.Maximum));
        Assert.DoesNotContain(Format(23288, TooltipDisplayMode.Developer), l => l.Contains("1800"));
    }

    /// <summary>時間・間隔・終わりが分からない技では、回数も合計も作らない。</summary>
    [Theory]
    [InlineData(7437, "終了時間が決まらない")] // エーテルパクト
    [InlineData(7438, "終了時間が決まらない")] // フェイユニオン
    [InlineData(34579, "終了時間が決まらない")] // 必滅の炎
    [InlineData(11388, "継続時間が不明")] // 臭い息
    [InlineData(16014, "発生間隔が不明")] // インプロビゼーション
    [InlineData(34581, "発生間隔が不明")] // アポカリュプシス
    public void UnknownValues_AreNotFilledIn(uint id, string reason)
    {
        var timeline = Resolve(id);
        var s = Assert.Single(timeline.Sustained);

        Assert.Null(s.Ticks);
        Assert.Null(s.BaseTotal);
        Assert.Empty(timeline.Combined);
        Assert.Null(Assert.Single(timeline.Parts, p => p.Role == PartRole.PeriodicTick).Count);
        Assert.Contains(reason, Assert.Single(Format(id, TooltipDisplayMode.Normal)));
    }

    /// <summary>継続時間の行が離れている技も、時間は説明文から読む。</summary>
    [Theory]
    [InlineData(188, 15)] // 野戦治療の陣
    [InlineData(36962, 9)] // 天眼通
    [InlineData(37014, 20)] // セラフィズム
    public void Duration_ComesFromTheDescription(uint id, int seconds)
    {
        var duration = Assert.Single(Resolve(id).Sustained).DurationSeconds!;

        Assert.Equal((seconds, ValueBasis.Description), (duration.Value, duration.Basis));
    }

    [Fact]
    public void GroundEffect_WithoutData_LeavesTheInitialTickUnknown()
    {
        var s = Assert.Single(Resolve(25837).Sustained); // スリップストリーム

        Assert.Equal((TickDelivery.Ground, (int?)null, ValueBasis.Assumed), (s.Delivery, s.Ticks!.Value.Initial, s.Ticks.Basis));
        Assert.Contains(Format(25837, TooltipDisplayMode.Detailed), l => l.Contains("設置時tickの有無は不明(合計外)"));
    }

    /// <summary>パッチで継続時間が変わったら、以前に確かめた回数を使わない。</summary>
    [Fact]
    public void StaleData_IsNotUsed()
    {
        var facts = new WhiteMageCatalog().Find(137)!;
        var changed = PotencyParser.Parse(137, facts.EnglishDescription.Replace("18s", "21s"), WhiteMageCatalog.Job, 100);
        var timeline = new SustainedResolver(Data).Resolve(changed);

        Assert.Equal(21, changed.Components[0].DurationSeconds);
        Assert.Null(Assert.Single(timeline.Sustained).Ticks);
        Assert.Contains("前提と違う", Assert.Single(timeline.Issues));
    }

    /// <summary>自身の補正が乗るか分からないときは、合計に含めず、そう書く。</summary>
    [Fact]
    public void UnknownModifier_IsNotApplied()
    {
        var timeline = ResolveText(
            "Gradually restores own HP and the HP of all nearby party members.\nCure Potency: 100\nDuration: 15s\n"
            + "Additional Effect: Increases healing magic potency by 20%\nDuration: 20s");
        var s = Assert.Single(timeline.Sustained);

        Assert.Equal((SelfModifierKind.HealingDone, 20), (s.Modifiers[0].Kind, s.Modifiers[0].Percent));
        Assert.Null(s.ModifiedTotal);
        Assert.Contains(
            "自己補正: 回復量+20%の適用は不明(合計外)",
            new SustainedTooltipFormatter(ResxLocalizer.Japanese).Format(TooltipDisplayMode.Detailed, timeline));
    }

    [Theory]
    [InlineData(16543, EffectActor.Faerie)] // フェイブレッシング
    [InlineData(16546, EffectActor.Seraph)] // コンソレイション
    [InlineData(803, EffectActor.Faerie)] // 光の囁き
    [InlineData(16537, EffectActor.FaerieOrSeraph)]
    [InlineData(16550, EffectActor.Seraph)] // 光輝の囁き
    [InlineData(188, EffectActor.Player)]
    public void Actor_IsSeparateFromThePotency(uint id, EffectActor actor) =>
        Assert.All(Resolve(id).Parts, p => Assert.Equal(actor, p.Actor.Value));

    /// <summary>HP換算の入力は、実行主体・補正・tick の種別・乱数の規則を別々に持ち、威力は原文のまま。</summary>
    [Fact]
    public void Parts_KeepTheInputsIndependent()
    {
        var parts = Resolve(3569).Parts;

        Assert.Equal([(PartRole.InitialTick, 1), (PartRole.PeriodicTick, 8)], parts.Select(p => (p.Role, p.Count!.Maximum)));
        Assert.All(parts, p => Assert.Equal((100, VarianceRule.GroundHeal, true), (p.Potency, p.Variance, p.ScalesWithSpeed)));
        Assert.All(parts, p => Assert.Single(p.Modifiers));

        var medica = Resolve(37010).Parts;
        Assert.Equal([VarianceRule.DirectHeal, VarianceRule.AttachedHeal], medica.Select(p => p.Variance));
        Assert.Equal([false, true], medica.Select(p => p.ScalesWithSpeed));
    }

    /// <summary>乱数の幅は、確定した値として扱わない。</summary>
    [Fact]
    public void Variance_IsNeverConfirmed() =>
        Assert.All(Enum.GetValues<VarianceRule>(), r =>
            Assert.True(VarianceRules.HalfWidthPercent(r) is null or { Basis: ValueBasis.Assumed or ValueBasis.PublicSource }));

    /// <summary>妖精の固定係数を、例外データに書けないこと。</summary>
    [Theory]
    [InlineData("\"petFactor\": 0.93")]
    [InlineData("\"multiplier\": 0.96")]
    public void Data_RejectsFixedFactors(string property)
    {
        var set = SustainedEffectSet.Parse(Json($$"""{ {{property}} }"""));

        Assert.Empty(set.Actions);
        Assert.NotEmpty(set.Issues);
    }

    [Theory]
    [InlineData("""{"ticks":{"initial":0,"minimum":5,"maximum":5,"expectedDurationSeconds":15,"source":"x"}}""")] // 根拠がない
    [InlineData("""{"ticks":{"initial":0,"minimum":5,"maximum":4,"expectedDurationSeconds":15,"basis":"measured","source":"x"}}""")]
    [InlineData("""{"ticks":{"initial":0,"minimum":5,"maximum":5,"expectedDurationSeconds":15,"basis":"measured","source":""}}""")]
    [InlineData("""{"intervalSeconds":{"value":0,"basis":"assumed","source":"x"}}""")]
    public void Data_RejectsInvalidEntries(string effect) => Assert.NotEmpty(SustainedEffectSet.Parse(Json(effect)).Issues);

    [Fact]
    public void Normal_IsOneLineWithTheBasis()
    {
        Assert.Equal(["合計回復力: 1125(着弾250+継続175×5回)〔仮定〕"], Format(37010, TooltipDisplayMode.Normal));
        Assert.Equal(["合計回復力: 990(設置時110+継続110×8回)〔実測〕"], Format(3569, TooltipDisplayMode.Normal));
        Assert.Equal(["合計回復力(バリア終了時): 1000(継続200×5回)〔仮定〕"], Format(37011, TooltipDisplayMode.Normal));
        Assert.Equal(["合計威力: 300(設置時50+継続50×5回)〔資料〕"], Format(3639, TooltipDisplayMode.Normal));
        Assert.Equal(
            ["Total cure potency: 990 (110 on placement + 110 ×8 over time) [measured]"],
            Format(3569, TooltipDisplayMode.Normal, loc: ResxLocalizer.English));
    }

    /// <summary>着弾または設置時、継続、合計、発生、補足の順。同じ計算を繰り返さない。</summary>
    [Theory]
    [InlineData(37010, "直接回復力: 250|継続回復力: 175×5=875|合計回復力: 1125〔仮定〕|発生: 対象付与・15秒・3秒間隔")] // メディガ
    [InlineData(3569, "設置時回復力: 110|継続回復力: 110×8=880|合計回復力: 990〔実測〕|発生: 設置24秒・3秒間隔|自己補正: 被回復+10%を全tickに適用")]
    [InlineData(137, "継続回復力: 250×6=1500〔実測〕|発生: 対象付与・18秒・3秒間隔")] // 継続だけなら合計の行を出さない
    [InlineData(24302, "継続回復力: 130×5=650〔実測〕|発生: 対象付与・15秒・3秒間隔|自己補正: 被回復+10%はこの継続効果に適用外")]
    [InlineData(16537, "継続回復力: 80×7=560〔実測〕|発生: 対象付与・21秒・3秒間隔|実行: フェアリーまたはセラフィム(本人と別の能力値)")]
    [InlineData(37014, "継続回復力: 100×7〜8=700〜800〔資料〕|発生: 対象付与・20秒・3秒間隔〔仮定〕")]
    [InlineData(7418, "発動時威力: 120|継続威力: 120×10=1200|合計威力: 1320〔資料〕|発生: 構え中・最大10秒・1秒間隔|途中終了: 移動・他アクション(以降は発生なし)")]
    [InlineData(23288, "継続威力: 200×6=1200〔資料〕|発生: 構え中・最大5秒・1秒間隔|途中終了: 移動・他アクション(以降は発生なし)|終了前の再使用: 200×5+600=1600〔資料〕(上の合計と排他)")]
    [InlineData(25837, "着弾威力: 520|継続威力: 30×5=150|合計威力: 670(主対象)〔仮定〕|発生: 設置15秒・3秒間隔・設置時tickの有無は不明(合計外)")]
    [InlineData(88, "着弾威力: 220(コンボ)、260(コンボかつ方向指定)|継続威力(コンボ成立時): 40×8=320|合計威力: 540(コンボ)、580(コンボかつ方向指定)〔仮定〕|発生: 対象付与・24秒・3秒間隔")]
    [InlineData(34570, "継続回復力(スタック数で増加・下限): 50×5=250〔仮定〕|継続回復力(スタック数で増加・上限): 300×5=1500〔仮定〕|発生: 対象付与・15秒・3秒間隔")]
    [InlineData(7438, "継続回復力: 1回300(終了時間が決まらないため合計なし)|発生: 対象付与・3秒間隔〔仮定〕|実行: フェアリー(本人と別の能力値)")]
    public void Detailed_ListsEachValueOnce(uint id, string expected) =>
        Assert.Equal(expected.Split('|'), Format(id, TooltipDisplayMode.Detailed));

    /// <summary>着弾と合わせる技では、着弾に乗るか分からない自己補正を、どの値にも含めない。</summary>
    [Fact]
    public void Modifier_IsNotMixedIntoACombinedTotal()
    {
        var applies = new Sourced<bool>(true, ValueBasis.Measured, "x");
        var timeline = Resolve(37010);
        var s = timeline.Sustained[0] with
        {
            Modifiers = [new(SelfModifierKind.HealingReceived, 10, 15, "x", null, null, applies)],
            ModifiedTotal = new(962.5m, 962.5m, ValueBasis.Assumed),
            ModifiedTicks = new(192.5m, 192.5m),
        };
        var changed = timeline with { Sustained = [s], Combined = [timeline.Combined[0] with { Sustained = s }] };
        var formatter = new SustainedTooltipFormatter(ResxLocalizer.Japanese);

        Assert.Equal(["合計回復力: 1125(着弾250+継続175×5回)〔仮定〕"], formatter.Format(TooltipDisplayMode.Normal, changed));
        var detailed = formatter.Format(TooltipDisplayMode.Detailed, changed);
        Assert.Contains("継続回復力: 175×5=875", detailed);
        Assert.Contains("自己補正: 被回復+10%の適用は不明(合計外)", detailed);
    }

    /// <summary>補正前の値と、値ごとの根拠は、開発者表示に残す。</summary>
    [Fact]
    public void Developer_KeepsTheValuesBeforeTheModifier()
    {
        var lines = Format(3569, TooltipDisplayMode.Developer);

        Assert.Contains("補正前の値: tick=100、total=900〔実測〕、modified tick=110/110、modified total=990〔実測〕", lines);
        Assert.Contains(lines, l => l.StartsWith("継続効果の根拠: duration=24 [説明文") && l.Contains("interval=3 [実測") && l.Contains("+10% periodic=True [実測"));
    }

    /// <summary>通常・詳細・開発者表示のどこでも、仮定や資料の値を印なしで合計しない。</summary>
    [Fact]
    public void EveryTotal_HasABasisMark() =>
        Assert.All(AllIds, id =>
        {
            foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed })
            {
                Assert.All(
                    Format(id, mode).Where(l => l.StartsWith("合計威力") || l.StartsWith("合計回復力")),
                    l => Assert.Contains('〔', l));
                Assert.Equal(Resolve(id).Sustained.Any(s => s.BaseTotal != null), Format(id, mode).Any(l => l.Contains('〔') && !l.StartsWith("発生")));
                Assert.All(Format(id, mode, loc: ResxLocalizer.English), l => Assert.DoesNotContain("Sustained.", l));
            }

            Assert.All(Format(id, TooltipDisplayMode.Developer), l => Assert.False(string.IsNullOrWhiteSpace(l)));
        });

    [Fact]
    public void ResourceKeys_ArePresent() =>
        Assert.All(SustainedTooltipFormatter.RequiredKeys, key =>
        {
            Assert.NotEmpty(ResxLocalizer.Japanese.Get(key));
            Assert.NotEmpty(ResxLocalizer.English.Get(key));
        });

    [Fact]
    public void Json_CarriesTheBasisOfEachValue()
    {
        var json = JsonSerializer.SerializeToElement(TimelineDiagnostic.From(Resolve(24302)), ActionDiagnostics.JsonOptions);
        var s = json.GetProperty("sustained")[0];

        Assert.Equal("measured", s.GetProperty("ticks").GetProperty("basis").GetString());
        Assert.Equal("description", s.GetProperty("durationSeconds").GetProperty("basis").GetString());
        Assert.False(s.GetProperty("modifiers")[0].GetProperty("periodicTick").GetProperty("value").GetBoolean());
        Assert.Equal("assumed", json.GetProperty("variances")[0].GetProperty("halfWidthPercent").GetProperty("basis").GetString());
    }

    private static string Json(string effect) =>
        $$"""{"schemaVersion":1,"actions":[{"actionId":1,"nameJa":"a","nameEn":"a","gameVersion":"x","effects":[{{effect}}]}]}""";
}
