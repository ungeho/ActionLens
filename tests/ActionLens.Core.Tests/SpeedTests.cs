// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>継続効果の速度補正(倍率の式、どちらの速度を使うか、相当威力、表示)。</summary>
public class SpeedTests
{
    private static readonly HealModelSet Models = HealModelSet.LoadEmbedded();

    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_2026.11.25.json")).RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .ToDictionary(f => f.Id);

    /// <summary>Lv100、スペルスピード1160(×1.034)、スキルスピード 700(×1.013)。2つの速度を取り違えると値が変わる。</summary>
    private static CharacterStats Stats(int job, MainStatKind kind, int skill = 700, int spell = 1160) =>
        new(job, 100, kind, 6516, 115, 2807, 3276, 420, spell, 158, false, false, 158, kind == MainStatKind.Mind ? 30 : 0, 3, 200000, 1, false, false) { SkillSpeed = skill };

    private static readonly CharacterStats WhiteMage = Stats(24, MainStatKind.Mind);

    private static ActionFacts Facts(string text, ActionKind action, int job) => new(
        999999, "Test Action", text, 1, 0, 25, ActionFacts.GlobalCooldownGroup, 0, new(999999, 1, 25, 0, 0, false, false, false, true, false))
    {
        Kind = action, UsableJobs = new HashSet<int> { job },
    };

    private static ActionFacts Sample(uint id, ActionKind action, int job) => Samples[id] with { Kind = action, UsableJobs = new HashSet<int> { job } };

    private static (PotencyTimeline Timeline, IReadOnlyList<SpeedAdjustedEffect> Speed) Adjust(ActionFacts facts, CharacterStats? stats, int job = 24, int level = 100)
    {
        var profile = PotencyParser.Parse(facts.Id, facts.EnglishDescription, job, level);
        var timeline = new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile);
        return (timeline, new SpeedAdjuster(Models).Adjust(facts, timeline, stats == null ? null : StatsApplicability.Mark(facts, profile, stats)));
    }

    private static IReadOnlyList<string> Format(ActionFacts facts, CharacterStats? stats, TooltipDisplayMode mode, bool english = false, int job = 24)
    {
        var (timeline, speed) = Adjust(facts, stats, job);
        return new SustainedTooltipFormatter(english ? ResxLocalizer.English : ResxLocalizer.Japanese).Format(mode, timeline, speed);
    }

    private const string Mixed = "Deals unaspected damage with a potency of 100.\nAdditional Effect: Unaspected damage over time\nPotency: 60\nDuration: 30s";

    // ---- 式 ----

    /// <summary>基準値以下は補正なし。0.1%増えるのは、130 × 差 ÷ 除数 が次の整数になったとき。</summary>
    [Theory]
    [InlineData(0, 420, 2780, 1.000)]
    [InlineData(419, 420, 2780, 1.000)]
    [InlineData(420, 420, 2780, 1.000)]
    [InlineData(441, 420, 2780, 1.000)] // 130×21/2780 = 0.98
    [InlineData(442, 420, 2780, 1.001)] // 130×22/2780 = 1.03
    [InlineData(1160, 420, 2780, 1.034)]
    [InlineData(1168, 420, 2780, 1.034)]
    [InlineData(1169, 420, 2780, 1.035)]
    [InlineData(1160, 400, 1900, 1.052)] // 同じ速度でも、レベルで倍率が違う
    [InlineData(1160, 372, 1140, 1.089)]
    public void Multiplier_StepsAtTheBoundary(int speed, int sub, int divisor, double expected) =>
        Assert.Equal((decimal)expected, SpeedRules.Multiplier(speed, sub, divisor));

    /// <summary>HP回復量の推定と同じ倍率になる(式は1か所だけ)。</summary>
    [Theory]
    [InlineData(76)]
    [InlineData(90)]
    [InlineData(100)]
    public void HealEstimate_UsesTheSameMultiplier(int level)
    {
        var data = Models.FindLevel(level)!;
        foreach (var speed in new[] { data.Sub, data.Sub + 21, 1160, 2500 })
        {
            var stats = new CharacterStats(24, level, MainStatKind.Mind, 3000, 115, 1500, 1500, data.Sub, speed, 130, false, false, 130, 30, 3, 100000, 1, false, false);
            Assert.Equal(
                SpeedRules.Multiplier(speed, data.Sub, data.Divisor),
                new HealEstimator(Models).BuildModel(stats, EffectActor.Player).Model!.Speed);
        }
    }

    // ---- どちらの速度を使うか ----

    [Theory]
    [InlineData(PotencyKind.DamageOverTime, ActionKind.Weaponskill, MainStatKind.Strength, SpeedStat.SkillSpeed)]
    [InlineData(PotencyKind.DamageOverTime, ActionKind.Weaponskill, MainStatKind.Dexterity, SpeedStat.SkillSpeed)]
    [InlineData(PotencyKind.DamageOverTime, ActionKind.Spell, MainStatKind.Mind, SpeedStat.SpellSpeed)]
    [InlineData(PotencyKind.DamageOverTime, ActionKind.Spell, MainStatKind.Strength, SpeedStat.SpellSpeed)]
    [InlineData(PotencyKind.DamageOverTime, ActionKind.Ability, MainStatKind.Mind, SpeedStat.SpellSpeed)]
    [InlineData(PotencyKind.HealOverTime, ActionKind.Ability, MainStatKind.Mind, SpeedStat.SpellSpeed)]
    [InlineData(PotencyKind.HealOverTime, ActionKind.Ability, MainStatKind.Strength, SpeedStat.SpellSpeed)]
    [InlineData(PotencyKind.HealOverTime, ActionKind.Unknown, MainStatKind.Mind, SpeedStat.SpellSpeed)]
    public void Stat_FollowsTheOfficialText(PotencyKind kind, ActionKind action, MainStatKind main, SpeedStat expected) =>
        Assert.Equal(expected, SpeedRules.Resolve(kind, action, main, EffectOrigin.AttachedTick, null, 100).Stat);

    /// <summary>根拠が食い違う・ない組み合わせには、補正を適用しない。物理職の継続回復は、未検証として区別する。</summary>
    [Fact]
    public void UnsupportedCases_AreNotAdjusted()
    {
        SpeedUnavailableReason? Reason(PotencyKind kind, ActionKind action, MainStatKind main, EffectOrigin origin) => SpeedRules.Resolve(kind, action, main, origin, null, 100).Reason;

        Assert.Equal(SpeedUnavailableReason.AbilityDamage, Reason(PotencyKind.DamageOverTime, ActionKind.Ability, MainStatKind.Strength, EffectOrigin.AttachedTick));
        Assert.Equal(SpeedUnavailableReason.AbilityDamage, Reason(PotencyKind.DamageOverTime, ActionKind.Ability, MainStatKind.Dexterity, EffectOrigin.GroundTick));
        Assert.Equal(SpeedUnavailableReason.Channeled, Reason(PotencyKind.HealOverTime, ActionKind.Ability, MainStatKind.Mind, EffectOrigin.ChanneledTick));
        Assert.Equal(SpeedUnavailableReason.UnknownKind, Reason(PotencyKind.DamageOverTime, ActionKind.Unknown, MainStatKind.Mind, EffectOrigin.AttachedTick));
        Assert.Equal(ValueBasis.Assumed, SpeedRules.Resolve(PotencyKind.HealOverTime, ActionKind.Ability, MainStatKind.Strength, EffectOrigin.AttachedTick, null, 100).Basis);
        Assert.Equal(ValueBasis.PublicSource, SpeedRules.Resolve(PotencyKind.HealOverTime, ActionKind.Ability, MainStatKind.Mind, EffectOrigin.AttachedTick, null, 100).Basis);
    }

    // ---- 相当威力 ----

    /// <summary>着弾100+継続60×10回。継続だけに 1.034 を掛け、基礎の値は変えない。</summary>
    [Fact]
    public void Mixed_AdjustsOnlyThePeriodicPart()
    {
        var (timeline, speed) = Adjust(Facts(Mixed, ActionKind.Spell, 24), WhiteMage);
        var x = Assert.Single(speed);

        Assert.Equal((700m, 700m), (timeline.Combined[0].Total.Minimum, timeline.Combined[0].Total.Maximum));
        Assert.Equal((60, 600m), (timeline.Sustained[0].Component.Value, timeline.Sustained[0].BaseTotal!.Maximum));
        Assert.Equal((1160, 1.034m, 62.04m), (x.Speed, x.Multiplier, x.Ticks!.Periodic));
        Assert.Equal((720.4m, 720.4m), (x.Totals[0].Total.Minimum, x.Totals[0].Total.Maximum));

        // ウェポンスキルなら、同じ能力値でもスキルスピードの倍率になる。
        Assert.Equal((700, 1.013m), Assert.Single(Adjust(Facts(Mixed, ActionKind.Weaponskill, 24), WhiteMage).Speed) is { } w ? (w.Speed, w.Multiplier) : default);
    }

    /// <summary>設置時の tick も継続の分。自己補正(+10%)が乗ると分かっていれば、両方を1回ずつ掛ける。</summary>
    [Fact]
    public void Ground_AdjustsThePlacementTick_AndKeepsTheOwnModifier()
    {
        var (timeline, speed) = Adjust(Sample(3569, ActionKind.Ability, 24), WhiteMage);
        var x = Assert.Single(speed);

        Assert.Equal((900m, 990m), (timeline.Sustained[0].BaseTotal!.Maximum, timeline.Sustained[0].ModifiedTotal!.Maximum));
        Assert.Equal((113.74m, 113.74m), (x.Ticks!.Initial, x.Ticks.Periodic)); // 100 × 1.1 × 1.034
        Assert.Equal(990m * 1.034m, x.Totals[0].Total.Maximum);
        Assert.Equal(ValueBasis.Measured, x.Reference.Basis);
    }

    /// <summary>tick 数が範囲なら、相当威力も範囲のまま。</summary>
    [Fact]
    public void TickRange_IsKept()
    {
        var facts = Facts(Mixed, ActionKind.Spell, 24);
        var profile = PotencyParser.Parse(facts.Id, Mixed, 24, 100);
        var timeline = new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile);
        var s = timeline.Sustained[0] with { Ticks = new(new TickCount(0, 9, 10), ValueBasis.Assumed, "x"), BaseTotal = new(540, 600, ValueBasis.Assumed) };
        var changed = timeline with { Sustained = [s], Combined = [timeline.Combined[0] with { Sustained = s, Total = new(640, 700, ValueBasis.Assumed) }] };
        var speed = new SpeedAdjuster(Models).Adjust(facts, changed, WhiteMage);

        Assert.Equal(new PotencyTotal(658.36m, 720.4m, ValueBasis.Assumed), speed[0].Totals[0].Total);
        var lines = new SustainedTooltipFormatter(ResxLocalizer.Japanese).Format(TooltipDisplayMode.Detailed, changed, speed);
        Assert.Contains("速度補正後の相当威力: 658.36〜720.4〔仮定〕", lines);
        Assert.Contains("補正後の継続威力: 62.04×9〜10回", lines);
    }

    /// <summary>レベルごとの基準値と除数を使う。レベルシンク中は、ゲームが示すシンク後の能力値とレベルで計算する。</summary>
    [Fact]
    public void LevelSync_UsesTheEffectiveLevel()
    {
        var x = Assert.Single(Adjust(Facts(Mixed, ActionKind.Spell, 24), WhiteMage with { Level = 90 }, level: 90).Speed);
        Assert.Equal(1.052m, x.Multiplier);
    }

    public static TheoryData<string> Unusable() => ["none", "zero", "job", "level", "limited"];

    /// <summary>無関係な能力値は使わない。</summary>
    [Theory]
    [MemberData(nameof(Unusable))]
    public void IrrelevantStats_AreNotUsed(string condition)
    {
        var facts = Facts(Mixed, ActionKind.Spell, 24);
        var (expected, f, stats, job) = condition switch
        {
            "none" => (SpeedUnavailableReason.StatsUnavailable, facts, null, 24),
            "zero" => (SpeedUnavailableReason.StatsUnavailable, facts, WhiteMage with { Speed = 0 }, 24),
            "job" => (SpeedUnavailableReason.OtherJob, facts, Stats(25, MainStatKind.Intelligence), 25),
            "level" => (SpeedUnavailableReason.AboveLevel, facts with { RequiredLevel = 101 }, WhiteMage, 24),
            _ => (SpeedUnavailableReason.LimitedJob, facts, WhiteMage with { IsLimitedJob = true }, 24),
        };
        var x = Assert.Single(Adjust(f, stats, job).Speed);

        Assert.Equal((expected, null, null), (x.Reference.Reason!.Value, x.Multiplier, x.Ticks));
        Assert.Empty(x.Totals);

        // 条件で対象外なだけなので、通常表示では何も足さない。詳細表示では、保留と区別して理由を書く。
        Assert.Equal(SpeedStatus.NotEvaluated, x.Reference.Status);
        Assert.Equal(["合計威力: 700(着弾100+継続60×10回)〔仮定〕"], Format(f, stats, TooltipDisplayMode.Normal, job: job));
        Assert.Contains(Format(f, stats, TooltipDisplayMode.Detailed, job: job), l => l.StartsWith("速度補正: 計算の対象外(", StringComparison.Ordinal));
    }

    /// <summary>フェアリーの継続回復は本人のスペルスピードで補正し、ほかのペットと、実行主体の分からない技は補正しない。</summary>
    [Theory]
    [InlineData(803, 28, MainStatKind.Mind, null)] // 光の囁き
    [InlineData(16537, 28, MainStatKind.Mind, null)] // 光の囁き(セラフィム時も実行する)
    [InlineData(16550, 28, MainStatKind.Mind, SpeedUnavailableReason.PetModel)] // 光輝の囁き
    [InlineData(25830, 27, MainStatKind.Intelligence, SpeedUnavailableReason.UnknownActor)] // 再生の炎
    public void Pets_DependOnTheActor(uint id, int job, MainStatKind kind, SpeedUnavailableReason? reason)
    {
        var x = Assert.Single(Adjust(Sample(id, ActionKind.Ability, job), Stats(job, kind), job).Speed);
        Assert.Equal((reason, reason == null ? 1.034m : null), (x.Reference.Reason, x.Multiplier));
    }

    [Fact]
    public void FaerieOrSeraph_IsMarkedAsFaerieOnly()
    {
        var facts = Sample(16537, ActionKind.Ability, 28);
        Assert.Contains(Format(facts, Stats(28, MainStatKind.Mind), TooltipDisplayMode.Normal, job: 28), l => l.EndsWith("〔フェアリー時。セラフィム時は未検証〕", StringComparison.Ordinal));
        Assert.DoesNotContain(Format(Sample(803, ActionKind.Ability, 28), Stats(28, MainStatKind.Mind), TooltipDisplayMode.Detailed, job: 28), l => l.Contains("セラフィム時"));
    }

    // ---- 表示 ----

    [Fact]
    public void Display_ShowsBaseAndAdjustedValues()
    {
        var facts = Facts(Mixed, ActionKind.Spell, 24);
        Assert.Equal(
            ["合計威力: 700(着弾100+継続60×10回)〔仮定〕", "速度補正後の相当威力: 720.4〔仮定〕", "スペルスピード補正 +3.4%"],
            Format(facts, WhiteMage, TooltipDisplayMode.Normal));

        var detailed = Format(facts, WhiteMage, TooltipDisplayMode.Detailed);
        var at = detailed.ToList().IndexOf("速度補正後の相当威力: 720.4〔仮定〕");
        Assert.True(at > 0);
        Assert.Equal(["補正後の継続威力: 62.04×10回", "スペルスピード: 1160(×1.034)"], detailed.Skip(at + 1).Take(2));

        var english = Format(facts, WhiteMage, TooltipDisplayMode.Normal, english: true);
        Assert.Equal(["Speed-adjusted potency: 720.4 [assumed]", "Spell Speed adjustment +3.4%"], english.Skip(1));
        Assert.Contains("Spell Speed: 1160 (×1.034)", Format(facts, WhiteMage, TooltipDisplayMode.Detailed, english: true));

        Assert.Contains(Format(facts, WhiteMage, TooltipDisplayMode.Developer), l => l.Contains("AttachedTick <適用>: SpellSpeed=1160 ×1.034 [資料: ", StringComparison.Ordinal));
        Assert.Contains(Format(facts, WhiteMage, TooltipDisplayMode.Developer), l => l.StartsWith("速度補正の根拠: Direct <なし>: [資料: ", StringComparison.Ordinal));
    }

    /// <summary>倍率が1なら、通常表示には書かない。詳細表示では、増えないことを書く。</summary>
    [Fact]
    public void Display_WithoutIncrease()
    {
        var facts = Facts(Mixed, ActionKind.Spell, 24);
        var stats = WhiteMage with { Speed = 420 };
        Assert.Single(Format(facts, stats, TooltipDisplayMode.Normal));
        Assert.Contains("速度補正: 増加なし(スペルスピード420)", Format(facts, stats, TooltipDisplayMode.Detailed));
    }

    /// <summary>物理職の継続回復は、暫定と示す。倍率が1でも、補正がないと決まったようには見せない。</summary>
    [Fact]
    public void PhysicalJobHealing_IsMarkedAsUnverified()
    {
        var facts = Sample(16151, ActionKind.Ability, 37); // オーロラ
        var stats = Stats(37, MainStatKind.Strength);
        Assert.Contains("スペルスピード補正 +3.4%〔暫定。物理職の継続回復に効く能力値は未検証〕", Format(facts, stats, TooltipDisplayMode.Normal, job: 37));
        Assert.Contains("スペルスピード: 1160(×1.034)〔暫定。物理職の継続回復に効く能力値は未検証〕", Format(facts, stats, TooltipDisplayMode.Detailed, job: 37));

        var usual = Stats(37, MainStatKind.Strength, spell: 420);
        Assert.Contains("速度補正: 暫定で増加なし(効く能力値は未検証)", Format(facts, usual, TooltipDisplayMode.Normal, job: 37));
        Assert.Contains("速度補正: 増加なし(スペルスピード420)〔暫定。物理職の継続回復に効く能力値は未検証〕", Format(facts, usual, TooltipDisplayMode.Detailed, job: 37));
    }

    /// <summary>未検証の保留は、補正がないことや対象外とは別の文言で、通常表示にも出す。候補の倍率は開発者表示だけに出し、値は作らない。</summary>
    [Fact]
    public void Pending_IsShownAsOnHold()
    {
        var facts = Sample(3639, ActionKind.Ability, 32); // ソルトアース
        var stats = Stats(32, MainStatKind.Strength, spell: 420);
        Assert.Contains("速度補正: 未検証のため計算保留", Format(facts, stats, TooltipDisplayMode.Normal, job: 32));
        Assert.Contains("Speed adjustment: on hold, unverified", Format(facts, stats, TooltipDisplayMode.Normal, english: true, job: 32));
        Assert.Contains("速度補正: 未検証のため計算保留(物理職のアビリティに効く能力値が未確定)", Format(facts, stats, TooltipDisplayMode.Detailed, job: 32));
        Assert.DoesNotContain(Format(facts, stats, TooltipDisplayMode.Detailed, job: 32), l => l.Contains("相当威力") || l.Contains("×1.0"));

        var line = Assert.Single(Format(facts, stats, TooltipDisplayMode.Developer, job: 32), l => l.StartsWith("ありうる速度補正(未確定): ", StringComparison.Ordinal));
        Assert.Contains("スキルスピード700 ×1.013", line);
        Assert.Contains("スペルスピード420 ×1.000 ", line);
        Assert.Contains("どちらも効かない ×1.000 ", line);
    }

    /// <summary>着弾に速度が効かないことは、保留とは別の行で、根拠の強さとともに書く。この技で測定していなければ、実測とはしない。</summary>
    [Fact]
    public void DirectPart_IsShownAsNotAffected()
    {
        var lines = Format(Sample(23, ActionKind.Ability, 19), Stats(19, MainStatKind.Strength), TooltipDisplayMode.Detailed, job: 19); // サークル・オブ・ドゥーム
        Assert.Contains("着弾の速度補正: なし〔資料〕", lines);
        Assert.Contains(lines, l => l.StartsWith("速度補正: 未検証のため計算保留(", StringComparison.Ordinal));

        SpeedResult Judge(uint id, int level) => new SpeedEvaluator(Models).Evaluate(
            id, ActionKind.Spell, Adjust(Samples[id], WhiteMage).Timeline.Parts.First(p => p.Role == PartRole.Immediate), WhiteMage with { Level = level });
        Assert.Equal((SpeedStatus.NotAffected, ValueBasis.Measured), (Judge(120, 100).Reference.Status, Judge(120, 100).Reference.Basis!.Value)); // ケアル
        Assert.Equal((SpeedStatus.NotAffected, ValueBasis.PublicSource), (Judge(120, 90).Reference.Status, Judge(120, 90).Reference.Basis!.Value));
    }

    /// <summary>「効かない」とするのは着弾だけ。分からない理由は、すべて保留にする。</summary>
    [Fact]
    public void Status_SeparatesNoEffectFromUndetermined()
    {
        Assert.Equal([SpeedUnavailableReason.Direct], Enum.GetValues<SpeedUnavailableReason>().Where(r => SpeedRules.StatusOf(r) == SpeedStatus.NotAffected));
        Assert.Equal(
            [
                SpeedUnavailableReason.PetModel, SpeedUnavailableReason.UnknownActor, SpeedUnavailableReason.AbilityDamage, SpeedUnavailableReason.Channeled,
                SpeedUnavailableReason.PlacementTick, SpeedUnavailableReason.UnknownKind,
            ],
            Enum.GetValues<SpeedUnavailableReason>().Where(r => SpeedRules.StatusOf(r) == SpeedStatus.Pending).Order());
    }

    /// <summary>設定を切ると、速度の行だけが消える。強調の印は、補正後の値の行だけに付き、テスト・診断用の形には残らない。</summary>
    [Fact]
    public void Setting_OnlyRemovesTheSpeedLines_AndHealingIsUnchanged()
    {
        var catalog = new OneAction(Sample(3569, ActionKind.Ability, 24));
        var repository = new PotencyRepository(catalog);
        var sustained = new SustainedResolver(SustainedEffectSet.LoadEmbedded());
        var engine = new WhiteMageCatalog().Engine();
        var stats = WhiteMage;
        var context = new ComparisonContext(24, 100, _ => true);
        var info = new PerformanceAnalyzer(repository, engine, sustained, new HealEstimator(Models), speed: new SpeedAdjuster(Models)).Analyze(3569, context, stats)!;
        var without = new PerformanceAnalyzer(repository, engine, sustained, new HealEstimator(Models)).Analyze(3569, context, stats)!;

        // 回復量の推定は、相当回復力を計算してもしなくても同じ(二重に掛からない)。
        Assert.Equal(JsonSerializer.Serialize(without.Healing, ActionDiagnostics.JsonOptions), JsonSerializer.Serialize(info.Healing, ActionDiagnostics.JsonOptions));
        Assert.Equal(1.034m, info.Healing!.Models[0].Speed);

        var formatter = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, WhiteMageCatalog.NameJa);
        foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
        {
            var off = formatter.Format(mode, 3569, info, showHpEstimate: true);
            var on = formatter.Format(mode, 3569, info, showHpEstimate: true, showSpeedAdjusted: true);
            Assert.Equal(formatter.Format(mode, 3569, without, showHpEstimate: true), off);
            var added = on.ToList();
            Assert.All(off, l => Assert.True(added.Remove(l), l));
            Assert.Equal(mode switch { TooltipDisplayMode.Normal => 2, TooltipDisplayMode.Detailed => 3, _ => 4 }, added.Count);

            var composed = TooltipBlocks.Compose(mode, formatter.Lines(mode, 3569, info, true, true), TooltipInfoSettings.All, ResxLocalizer.Japanese);
            var marked = Assert.Single(composed, l => l.Contains(TooltipRow.Emphasized));
            Assert.StartsWith(TooltipRow.Emphasized + "速度補正後の相当回復力: 1023.66", marked);
            Assert.DoesNotContain(TooltipRow.ToPlain(composed), l => l.Contains(TooltipRow.Emphasized));
        }

        var json = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions).GetProperty("speed")[0];
        Assert.Equal(("spellSpeed", 1160, 1.034m), (json.GetProperty("reference").GetProperty("stat").GetString()!, json.GetProperty("speed").GetInt32(), json.GetProperty("multiplier").GetDecimal()));
    }

    private sealed class OneAction(ActionFacts facts) : IActionCatalog
    {
        public ActionFacts? Find(uint actionId) => actionId == facts.Id ? facts : null;
    }
}
