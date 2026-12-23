// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tests;

public class PotencyParserTests
{
    private static PotencyProfile Parse(string text) => PotencyParser.Parse(1, text.Replace("\n", "<br>"), 24, 100);

    [Theory]
    [InlineData("50% less for all remaining enemies", FalloffForm.ReducedBy, 50, 0.5)]
    [InlineData("30% less for all remaining enemies", FalloffForm.ReducedBy, 30, 0.7)]
    [InlineData("potency is reduced to 70% for all remaining enemies", FalloffForm.ReducedTo, 70, 0.7)]
    [InlineData("potency is reduced by 70% for all remaining enemies", FalloffForm.ReducedBy, 70, 0.3)]
    [InlineData("2体目以降の対象への威力は70％減少する。", FalloffForm.ReducedBy, 70, 0.3)]
    [InlineData("2体目以降の対象への威力は70%減衰", FalloffForm.ReducedBy, 70, 0.3)]
    [InlineData("2体目以降の対象への威力は70%に減衰", FalloffForm.ReducedTo, 70, 0.7)]
    public void Falloff_DistinguishesReducedByAndReducedTo(string text, FalloffForm form, int percent, double remaining)
    {
        var falloff = FalloffParser.Parse(text);

        Assert.NotNull(falloff);
        Assert.Equal((form, percent, (decimal)remaining), (falloff.Form, falloff.Percent, falloff.RemainingRatio));
        Assert.Contains(falloff.OriginalText, text); // 元の表現を、書き換えずに残す
    }

    [Theory]
    [InlineData("Reduces damage taken by 10%")]
    [InlineData("被ダメージを10％軽減する")]
    [InlineData("150% less for all remaining enemies")]
    public void Falloff_IgnoresOtherPercentages(string text) => Assert.Null(FalloffParser.Parse(text));

    /// <summary>減衰があると書いてあるのに割合を1つに読み取れない行は、均一威力として補わず、値も採用しない。</summary>
    [Theory]
    [InlineData("Hits an area with a potency of 600 for the first enemy, and an unknown amount less for all remaining enemies.")]
    [InlineData("Hits an area with a potency of 600 for the first enemy, and 25% more for all remaining enemies.")]
    [InlineData("Hits an area with a potency of 600 for the first enemy, and half for all others.")]
    [InlineData("Hits an area with a potency of 600 for the first foe, and 150% less for all remaining enemies.")]
    [InlineData("Hits an area with a potency of 600 for the first enemy, 25% less for the second enemy, and 50% less for all remaining enemies.")]
    [InlineData("Hits an area with a potency of 600, reduced for each additional enemy hit.")]
    [InlineData("Hits an area with a potency of 600 to the primary target.")]
    [InlineData("Shadowbringer Potency: 600 for the first enemy, and less for all remaining enemies")]
    public void Falloff_MentionedButUnreadable_IsUnsupported(string text)
    {
        var profile = Parse(text);
        Assert.Equal(PotencyStatus.Unsupported, profile.Status);
        Assert.Empty(profile.Components);
        Assert.Equal(UnsupportedReason.UnparsedFalloff, Assert.Single(profile.Unsupported).Reason);
    }

    /// <summary>減衰が威力と別の行にあり、結び付けられない場合も、解析済みとはしない。</summary>
    [Theory]
    [InlineData("Damage dealt to all remaining enemies is halved.")]
    [InlineData("Damage is reduced by 50% for all remaining enemies.")]
    public void Falloff_OnASeparateLine_IsPartial(string line)
    {
        var profile = Parse("Hits an area with a potency of 600.\n" + line);
        Assert.Equal(PotencyStatus.Partial, profile.Status);
        Assert.Equal(UnsupportedReason.UnparsedFalloff, Assert.Single(profile.Unsupported).Reason);
    }

    /// <summary>今のゲームデータにある書き方は、これまでどおり読める。減衰のない範囲攻撃は均一威力のまま。</summary>
    [Theory]
    [InlineData("Hits with a potency of 660 to the first foe, and 25% less for all remaining enemies.", 0.75)]
    [InlineData("Hits an area with a potency of 1,200 for the first foe and 50% less for all remaining enemies.", 0.5)]
    [InlineData("Shadowbringer Potency: 600 for the first enemy, and 25% less for all remaining enemies", 0.75)]
    [InlineData("Hits with a potency of 130 to all enemies in front.", null)]
    [InlineData("Deals unaspected damage with a potency of 150 to target and all enemies nearby it.", null)]
    [InlineData("Delivers an attack with a potency of 300.", null)]
    public void Falloff_SupportedForms_StayParsed(string text, double? remaining)
    {
        var profile = Parse(text);
        Assert.Equal(PotencyStatus.Parsed, profile.Status);
        Assert.Equal((decimal?)remaining, Assert.Single(profile.Components).Falloff?.RemainingRatio);
    }

    [Fact]
    public void Conditions_AreSeparated_AndComboInheritsFalloff()
    {
        var profile = Parse(
            "Hits with a potency of 1,200 for the first foe, and 60% less for all remaining enemies.\n" +
            "280 when executed from a target's rear.\nCombo Action: Gust Slash\nCombo Potency: 1,400\nRear Combo Potency: 460\nDivine Might Potency: 500");

        Assert.Equal(PotencyStatus.Parsed, profile.Status);
        Assert.Equal(
            [(1200, null), (280, PotencyConditionKind.Positional), (1400, PotencyConditionKind.Combo), (460, PotencyConditionKind.ComboPositional), (500, PotencyConditionKind.State)],
            profile.Components.Select(c => (c.Value, c.Condition?.Kind)));
        Assert.Equal(1200, profile.FindPrimary(PotencyKind.Damage)!.Value);
        Assert.All(profile.Components, c => Assert.Equal(0.4m, c.Falloff!.RemainingRatio));
        Assert.False(profile.Components[0].FalloffInherited);
        Assert.True(profile.Components[2].FalloffInherited);
    }

    [Theory]
    [InlineData("Increases healing magic potency by 20%.")]
    [InlineData("Reduces damage taken by 10%.\nDuration: 10s")]
    [InlineData("Hindstung Venom Effect: Increases potency of Hindsting Strike by 100")]
    [InlineData("Gradually restores own MP.\nPotency: 55\nDuration: 21s")]
    [InlineData("Additional Effect: 35% chance of granting Hawk's Eye\nDuration: 30s")]
    public void OtherNumbers_AreNotPotency(string text)
    {
        var profile = Parse(text);

        Assert.Equal(PotencyStatus.NoPotency, profile.Status);
        Assert.Empty(profile.Components);
    }

    [Theory]
    [InlineData("Potency: 100", UnsupportedReason.ValueWithoutContext)]
    [InlineData("Delivers a threefold attack with a potency of 540.", UnsupportedReason.AmbiguousHitCount)]
    [InlineData("Additional Effect: 20% chance potency will double", UnsupportedReason.Probabilistic)]
    [InlineData("Potencies are increased by 100 while under the effect of Kazematoi.", UnsupportedReason.AdditiveBonus)]
    [InlineData("Potency is increased by 240 for each of your own weaponskills.", UnsupportedReason.PerStackFormula)]
    [InlineData("Restores own HP.\nCure Potency: 200 for every remaining stack of Liturgy of the Bell", UnsupportedReason.PerStackFormula)]
    [InlineData("A brand new potency sentence from a future patch.", UnsupportedReason.UnrecognizedPotencyText)]
    public void UnknownText_IsReported_NotGuessed(string text, UnsupportedReason reason)
    {
        var profile = Parse(text);

        Assert.Equal(PotencyStatus.Unsupported, profile.Status);
        Assert.Empty(profile.Components);
        Assert.Equal(reason, Assert.Single(profile.Unsupported).Reason);
    }

    [Fact]
    public void BasePotency_IsKept_WhenPerStackBonusFollows()
    {
        var profile = Parse("Hits with a potency of 780. Potency increases by 80 for each Chakra open.");

        Assert.Equal(PotencyStatus.Partial, profile.Status);
        Assert.Equal(780, profile.FindPrimary(PotencyKind.Damage)!.Value);
    }

    [Fact]
    public void SeveralUnconditionalValues_HaveNoPrimary()
    {
        var profile = Parse("Delivers an attack with a potency of 100.\nDelivers an attack with a potency of 200.");

        Assert.Null(profile.FindPrimary(PotencyKind.Damage));
    }

    [Fact]
    public void ScalingAndBonusConditions_KeepTheirMeaning()
    {
        var scaling = Parse("Delivers an attack with a potency of 140.\nPotency increases up to 700 as Soul Voice Gauge exceeds minimum cost.");
        var bonus = Parse("Deals unaspected damage with a potency of 700.\nMeisui Bonus: Potency is increased to 850");
        var trigger = Parse("Additional Effect: Restores HP with each weaponskill successfully delivered\nCure Potency: 400");

        Assert.Equal(PotencyConditionKind.ScalingMaximum, scaling.Components[1].Condition!.Kind);
        Assert.Equal(new PotencyCondition(PotencyConditionKind.State, "Meisui Bonus"), bonus.Components[1].Condition);
        Assert.Equal(PotencyConditionKind.Triggered, Assert.Single(trigger.Components).Condition!.Kind);
    }

    [Fact]
    public void Hits_AreMultiplied_WhenPotencyIsPerHit()
    {
        var component = Assert.Single(Parse("Delivers a threefold attack, each hit with a potency of 180.").Components);

        Assert.Equal(3, component.Hits);
        Assert.Equal(540, PotencyCalculator.MainTarget(component));
    }

    [Fact]
    public void UnknownMacro_IsUnsupported() =>
        Assert.Equal(UnsupportedReason.UnknownMacro, PotencyParser.Parse(1, "<num(gnum110)>", 24, 100).Unsupported.First().Reason);

    [Fact]
    public void EmptyDescription_IsDistinguished() => Assert.Equal(PotencyStatus.NoDescription, Parse(string.Empty).Status);

    /// <summary>ディア、リジェネ、メディカラ、メディガで、即時と継続が分かれ、レベルで値が変わること。</summary>
    [Theory]
    [InlineData(16532, 80, PotencyKind.Damage, 65, PotencyKind.DamageOverTime, 65, 30)]
    [InlineData(16532, 100, PotencyKind.Damage, 85, PotencyKind.DamageOverTime, 85, 30)]
    [InlineData(133, 80, PotencyKind.Heal, 200, PotencyKind.HealOverTime, 100, 15)]
    [InlineData(133, 85, PotencyKind.Heal, 250, PotencyKind.HealOverTime, 150, 15)]
    [InlineData(37010, 100, PotencyKind.Heal, 250, PotencyKind.HealOverTime, 175, 15)]
    [InlineData(137, 80, PotencyKind.Heal, null, PotencyKind.HealOverTime, 200, 18)]
    [InlineData(137, 85, PotencyKind.Heal, null, PotencyKind.HealOverTime, 250, 18)]
    public void WhiteMage_SeparatesImmediateAndPeriodic(
        uint id, int level, PotencyKind direct, int? directValue, PotencyKind periodic, int perTick, int duration)
    {
        var profile = WhiteMageCatalog.Parse(id, level);

        Assert.Equal(PotencyStatus.Parsed, profile.Status);
        Assert.Equal(directValue, profile.FindPrimary(direct)?.Value);
        var component = Assert.Single(profile.Components, c => c.Kind == periodic);
        Assert.Equal((perTick, duration), (component.Value, component.DurationSeconds));
    }

    [Fact]
    public void WhiteMage_Assize_SeparatesDamageAndHealing()
    {
        var profile = WhiteMageCatalog.Parse(3571, 100);

        Assert.Equal(400, profile.FindPrimary(PotencyKind.Damage)!.Value);
        Assert.Equal(400, profile.FindPrimary(PotencyKind.Heal)!.Value);
    }

    [Fact]
    public void WhiteMage_Barriers_AreNotHealing()
    {
        var benison = Assert.Single(WhiteMageCatalog.Parse(7432, 100).Components);

        Assert.Equal((PotencyKind.Barrier, 500, BarrierBasis.EquivalentPotency), (benison.Kind, benison.Value, benison.BarrierBasis));
    }

    [Fact]
    public void Temperance_Indulgentia_BonusIsTriggered_AndMitigationIsNotPotency()
    {
        var component = Assert.Single(WhiteMageCatalog.Parse(7433, 100).Components);

        Assert.Equal((PotencyKind.Heal, 200, PotencyConditionKind.Triggered), (component.Kind, component.Value, component.Condition!.Kind));
    }

    /// <summary>日英で書き方が違っても、全レベルで同じ数値になること。</summary>
    [Fact]
    public void WhiteMage_EnglishResult_MatchesJapaneseText_AtEveryLevel() =>
        Assert.All(WhiteMageCatalog.Ids, id =>
        {
            foreach (var level in Enumerable.Range(1, 100))
            {
                var profile = WhiteMageCatalog.Parse(id, level);
                if (profile.Status is PotencyStatus.Parsed or PotencyStatus.NoPotency)
                {
                    Assert.Empty(CrossLanguageCheck.Compare(profile, WhiteMageCatalog.DescriptionJa(id)));
                }
            }
        });

    [Fact]
    public void CrossLanguageCheck_DetectsDifferentNumbers()
    {
        var profile = Parse("Hits an area with a potency of 100 for the first foe, and 50% less for all remaining enemies.");

        Assert.Empty(CrossLanguageCheck.Compare(profile, "範囲魔法攻撃。　威力：100<br>2体目以降の対象への威力は50％減少する。"));
        Assert.Equal(2, CrossLanguageCheck.Compare(profile, "範囲魔法攻撃。　威力：110<br>2体目以降の対象への威力は40％減少する。").Count);
    }

    /// <summary>全戦闘ジョブの集計で、日英が食い違うのは、解釈できない行を残したものだけであること。</summary>
    [Fact]
    public void AllJobs_MismatchesAreOnlyInIncompleteProfiles()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AreaTestData.Root, "docs", "data", "action_potency_2026.11.25.json")));
        var actions = document.RootElement.GetProperty("actions").EnumerateArray().ToList();

        Assert.Equal(AreaTestData.Dataset.Count, actions.Count);
        Assert.All(actions.Where(a => a.GetProperty("crossLanguageMismatches").GetArrayLength() > 0), a =>
        {
            Assert.Contains(a.GetProperty("status").GetString(), new[] { "partial", "unsupported" });
            Assert.NotEqual(0, a.GetProperty("unsupported").GetArrayLength());
        });
    }
}
