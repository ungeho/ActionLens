// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Sustained;

/// <summary>説明文の解析結果と例外データから、継続効果の回数と合計を求める。</summary>
public sealed partial class SustainedResolver(SustainedEffectSet data)
{
    /// <summary>通常の継続効果の間隔(秒)。説明文にはないので、測定や資料がない技では仮定になる。</summary>
    public const int DefaultIntervalSeconds = 3;

    private const string DefaultInterval = "通常の継続効果は3秒間隔とする。説明文に記載はない";
    private const string DefaultPlayer = "説明文にペットへの指示がないので、使用者本人とする";
    private const string FromDescription = "説明文";

    public PotencyTimeline Resolve(PotencyProfile profile)
    {
        var issues = new List<string>();
        var action = data.Find(profile.ActionId);
        var periodic = profile.Components.Where(c => c.IsPeriodic).ToList();
        if (action != null && periodic.Count > 0 && action.Effects.Count != periodic.Count)
        {
            issues.Add($"継続効果の数が例外データと違う(説明文 {periodic.Count}、例外データ {action.Effects.Count})");
            action = null;
        }

        var actor = FindActor(profile);
        var sustained = periodic.Select((c, i) => ResolveEffect(profile, c, action?.Effects[i] ?? new(), actor, issues)).ToList();
        var immediate = profile.Components
            .Where(c => c.Kind is PotencyKind.Damage or PotencyKind.Heal)
            .Select(c => new ValuePart(
                c, PartRole.Immediate, c.Kind, c.Value, c.Condition, new(null, c.Hits, c.Hits), null, actor,
                c.Kind == PotencyKind.Damage ? VarianceRule.DirectDamage : VarianceRule.DirectHeal,
                ScalesWithSpeed: false,
                sustained.SelectMany(s => s.Modifiers).Where(m => m.Affects(c.Kind)).Distinct().ToList()));
        return new(
            [.. immediate, .. sustained.SelectMany(TickParts)],
            sustained,
            sustained.SelectMany(s => Combine(profile, s)).ToList(),
            issues);
    }

    private static SustainedEffect ResolveEffect(
        PotencyProfile profile, PotencyComponent component, SustainedEffectData d, Sourced<EffectActor> actor, List<string> issues)
    {
        var delivery = d.Delivery
            ?? (profile.Lines.Any(l => ChanneledRegex().IsMatch(l.Text)) ? TickDelivery.Channeled
            : GroundRegex().IsMatch(component.SourceLine) || GroundRegex().IsMatch(HeaderOf(profile, component)) ? TickDelivery.Ground
            : TickDelivery.Attached);
        var termination = d.Termination
            ?? (delivery == TickDelivery.Channeled ? SustainedTermination.ActionOrMovement : SustainedTermination.Natural);

        var seconds = component.DurationSeconds;
        if (seconds == null && d.DurationAfterLine is { } anchor)
        {
            seconds = DurationAfter(profile, anchor);
            if (seconds == null)
            {
                issues.Add($"継続時間の行が見つからない: {anchor}");
            }
        }

        // 構え続ける効果は、対象の3秒周期とは別に発生するとみられる。根拠がなければ不明のままにする。
        var interval = d.IntervalSeconds
            ?? (delivery == TickDelivery.Channeled ? null : new(DefaultIntervalSeconds, ValueBasis.Assumed, DefaultInterval));
        var ticks = ResolveTicks(d, delivery, termination, seconds, interval, issues);
        var modifiers = FindModifiers(profile, d.Modifier).Where(m => m.Affects(component.Kind)).ToList();
        var modified = ticks == null ? null : ApplyModifiers(component.Value, ticks, modifiers);

        return new SustainedEffect
        {
            Component = component,
            Delivery = delivery,
            Activation = d.Activation ?? DefaultActivation(component.Condition),
            Termination = termination,
            IntervalSeconds = interval,
            DurationSeconds = seconds is { } s ? new(s, ValueBasis.Description, FromDescription) : null,
            Ticks = ticks,
            Actor = d.Actor ?? actor,
            Modifiers = modifiers,
            ExclusiveUses = ResolveExclusive(profile, component, d.ExclusiveUse, seconds, issues),
            BaseTotal = ticks == null
                ? null
                : new(component.Value * ticks.Value.Minimum, component.Value * ticks.Value.Maximum, ticks.Basis),
            ModifiedTotal = modified?.Total,
            ModifiedTicks = modified?.Ticks,
        };
    }

    private static Sourced<TickCount>? ResolveTicks(
        SustainedEffectData d, TickDelivery delivery, SustainedTermination termination, int? seconds, Sourced<decimal>? interval, List<string> issues)
    {
        if (termination == SustainedTermination.OpenEnded)
        {
            return null;
        }

        if (d.Ticks is { } t)
        {
            if (t.ExpectedDurationSeconds == seconds)
            {
                return new(new(t.Initial, t.Minimum, t.Maximum), t.Basis, t.Source);
            }

            // 継続時間が変わったのに、以前の回数を使わない。計算し直す根拠もない。
            issues.Add($"継続時間が例外データの前提と違う(説明文 {seconds?.ToString(CultureInfo.InvariantCulture) ?? "不明"}、前提 {t.ExpectedDurationSeconds})");
            return null;
        }

        if (seconds is not { } duration || interval == null)
        {
            return null;
        }

        var count = (int)(duration / interval.Value);
        return count < 1 ? null
            : delivery == TickDelivery.Ground
                ? new(new(null, count, count), ValueBasis.Assumed, "継続時間÷間隔。設置時の追加の有無は不明で、含めていない")
                : new(new(0, count, count), ValueBasis.Assumed, "継続時間÷間隔");
    }

    private static IReadOnlyList<ExclusiveUse> ResolveExclusive(
        PotencyProfile profile, PotencyComponent component, ExclusiveUseData? d, int? seconds, List<string> issues)
    {
        if (d == null)
        {
            return [];
        }

        var finishers = profile.Components
            .Where(c => c.Kind == DirectKind(component) && c.Condition?.Kind == PotencyConditionKind.Triggered).ToList();
        if (finishers.Count != 1 || d.ExpectedDurationSeconds != seconds)
        {
            issues.Add("再使用の効果が、例外データの前提と違う");
            return [];
        }

        var total = (component.Value * d.Ticks) + PotencyCalculator.MainTarget(finishers[0]);
        return [new(new(d.Ticks, d.Basis, d.Source), finishers[0], new(total, total, d.Basis))];
    }

    /// <summary>同時に起こる着弾だけを組にする。条件の違う着弾どうしは、別々の合計にする。</summary>
    private static IEnumerable<CombinedUse> Combine(PotencyProfile profile, SustainedEffect s)
    {
        if (s.BaseTotal is not { } total)
        {
            return [];
        }

        var kind = DirectKind(s.Component);
        IEnumerable<PotencyComponent> immediates = s.Activation switch
        {
            SustainedActivation.OnUse => profile.FindPrimary(kind) is { } primary ? [primary] : [],
            SustainedActivation.Combo => profile.Components.Where(c =>
                c.Kind == kind && c.Condition?.Kind is PotencyConditionKind.Combo or PotencyConditionKind.ComboPositional),
            _ => [],
        };
        return immediates.Select(c =>
        {
            var value = PotencyCalculator.MainTarget(c);
            return new CombinedUse(c, s, total with { Minimum = total.Minimum + value, Maximum = total.Maximum + value });
        });
    }

    /// <summary>補正を含めた合計と、1回あたりの値。どの tick にも乗らない場合と、乗るか不明な場合は null。</summary>
    private static (PotencyTotal Total, TickValues Ticks)? ApplyModifiers(int value, Sourced<TickCount> ticks, IReadOnlyList<SelfModifier> modifiers)
    {
        var initialCount = ticks.Value.Initial ?? 0;
        (decimal Value, ValueBasis Basis)? initialFactor =
            initialCount > 0 ? Factor(modifiers, PartRole.InitialTick) : (1m, ValueBasis.Description);
        if (Factor(modifiers, PartRole.PeriodicTick) is not { } periodic || initialFactor is not { } initial
            || (periodic.Value == 1 && initial.Value == 1))
        {
            return null;
        }

        var each = new TickValues(value * initial.Value, value * periodic.Value);
        decimal Total(int count) => (initialCount * each.Initial) + ((count - initialCount) * each.Periodic);
        return (
            new(Total(ticks.Value.Minimum), Total(ticks.Value.Maximum), Weakest(ticks.Basis, Weakest(periodic.Basis, initial.Basis))),
            each);
    }

    /// <summary>補正の倍率。乗るか不明なものがあれば null。</summary>
    private static (decimal Value, ValueBasis Basis)? Factor(IReadOnlyList<SelfModifier> modifiers, PartRole role)
    {
        var result = (Value: 1m, Basis: ValueBasis.Description);
        foreach (var m in modifiers)
        {
            if (m.AppliesTo(role) is not { } applies)
            {
                return null;
            }

            result = (applies.Value ? result.Value * (1 + (m.Percent / 100m)) : result.Value, Weakest(result.Basis, applies.Basis));
        }

        return result;
    }

    private static ValueBasis Weakest(ValueBasis a, ValueBasis b) => a > b ? a : b;

    private static PotencyKind DirectKind(PotencyComponent periodic) =>
        periodic.Kind == PotencyKind.DamageOverTime ? PotencyKind.Damage : PotencyKind.Heal;

    /// <summary>使用時の tick は、構え続けるもの以外では、周期の tick と同じ規則だと決めつけずに分ける。</summary>
    private static EffectOrigin OriginOf(SustainedEffect s, PartRole role) =>
        s.Delivery == TickDelivery.Channeled ? EffectOrigin.ChanneledTick
        : role == PartRole.InitialTick ? EffectOrigin.PlacementTick
        : s.Delivery == TickDelivery.Ground ? EffectOrigin.GroundTick
        : s.Termination == SustainedTermination.Renewed ? EffectOrigin.AreaGrantedTick
        : EffectOrigin.AttachedTick;

    private static IEnumerable<ValuePart> TickParts(SustainedEffect s)
    {
        var heal = s.Component.Kind == PotencyKind.HealOverTime;
        var variance = s.Delivery switch
        {
            TickDelivery.Attached => heal ? VarianceRule.AttachedHeal : VarianceRule.AttachedDamage,
            TickDelivery.Ground => heal ? VarianceRule.GroundHeal : VarianceRule.GroundDamage,
            _ => heal ? VarianceRule.ChanneledHeal : VarianceRule.ChanneledDamage,
        };
        ValuePart Part(PartRole role, TickCount? count) => new(
            s.Component, role, s.Component.Kind, s.Component.Value, s.Component.Condition, count, s.Delivery, s.Actor, variance, ScalesWithSpeed: true, s.Modifiers)
        {
            Origin = OriginOf(s, role),
        };

        if (s.Ticks?.Value is not { } ticks)
        {
            return [Part(PartRole.PeriodicTick, null)];
        }

        if (ticks.Initial is not (> 0 and var initial))
        {
            return [Part(PartRole.PeriodicTick, ticks)];
        }

        return
        [
            Part(PartRole.InitialTick, new(initial, initial, initial)),
            Part(PartRole.PeriodicTick, new(0, ticks.Minimum - initial, ticks.Maximum - initial)),
        ];
    }

    /// <summary>同じアクションの説明文にある、回復量・与ダメージの上昇を探す。</summary>
    private static IEnumerable<SelfModifier> FindModifiers(PotencyProfile profile, ModifierData? d)
    {
        for (var i = 0; i < profile.Lines.Count; i++)
        {
            var line = profile.Lines[i].Text;
            SelfModifierKind? kind = ReceivedRegex().IsMatch(line) ? SelfModifierKind.HealingReceived
                : HealingDoneRegex().IsMatch(line) ? SelfModifierKind.HealingDone
                : DamageDealtRegex().IsMatch(line) ? SelfModifierKind.DamageDealt
                : null;
            if (kind is { } k && PercentRegex().Match(line) is { Success: true } percent)
            {
                yield return new(
                    k, int.Parse(percent.Groups["v"].Value, CultureInfo.InvariantCulture), DurationAt(profile, i + 1), line,
                    d?.Immediate, d?.InitialTick, d?.PeriodicTick);
            }
        }
    }

    private static Sourced<EffectActor> FindActor(PotencyProfile profile)
    {
        var text = profile.EvaluatedDescription;
        var faerie = text.Contains("Orders faerie to execute", StringComparison.Ordinal);
        var seraph = text.Contains("Orders Seraph to execute", StringComparison.Ordinal)
            || text.Contains("If Seraph is summoned, orders her to execute", StringComparison.Ordinal);
        return faerie && seraph ? new(EffectActor.FaerieOrSeraph, ValueBasis.Description, FromDescription)
            : faerie ? new(EffectActor.Faerie, ValueBasis.Description, FromDescription)
            : seraph ? new(EffectActor.Seraph, ValueBasis.Description, FromDescription)
            : OtherPetRegex().IsMatch(text) ? new(EffectActor.OtherPet, ValueBasis.Description, FromDescription)
            : new(EffectActor.Player, ValueBasis.Assumed, DefaultPlayer);
    }

    private static SustainedActivation DefaultActivation(PotencyCondition? condition) => condition?.Kind switch
    {
        null => SustainedActivation.OnUse,
        PotencyConditionKind.Combo => SustainedActivation.Combo,
        PotencyConditionKind.ScalingMaximum => SustainedActivation.StackMaximum,
        _ => SustainedActivation.Unclassified,
    };

    /// <summary>値の行の直前にある、継続効果の見出し。</summary>
    private static string HeaderOf(PotencyProfile profile, PotencyComponent component)
    {
        for (var i = 1; i < profile.Lines.Count; i++)
        {
            if (profile.Lines[i].Text == component.SourceLine && profile.Lines[i - 1].Class == LineClass.Header)
            {
                return profile.Lines[i - 1].Text;
            }
        }

        return string.Empty;
    }

    private static int? DurationAfter(PotencyProfile profile, string prefix)
    {
        for (var i = 0; i < profile.Lines.Count; i++)
        {
            if (profile.Lines[i].Text.StartsWith(prefix, StringComparison.Ordinal))
            {
                return DurationAt(profile, i + 1);
            }
        }

        return null;
    }

    private static int? DurationAt(PotencyProfile profile, int index) =>
        index < profile.Lines.Count && DurationRegex().Match(profile.Lines[index].Text) is { Success: true } m
            ? int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture)
            : null;

    [GeneratedRegex(@"^Duration: (?<v>\d+)s$")]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"[Ee]ffect ends upon using (?:another action|an action other than)")]
    private static partial Regex ChanneledRegex();

    [GeneratedRegex("who enter|designated area")]
    private static partial Regex GroundRegex();

    [GeneratedRegex("Increases HP (?:recovery|recovered)")]
    private static partial Regex ReceivedRegex();

    [GeneratedRegex("[Ii]ncreas(?:es|ing) healing (?:magic )?potency by")]
    private static partial Regex HealingDoneRegex();

    [GeneratedRegex("[Ii]ncreas(?:es|ing) damage dealt by")]
    private static partial Regex DamageDealtRegex();

    [GeneratedRegex(@"by (?<v>\d+)%")]
    private static partial Regex PercentRegex();

    [GeneratedRegex("[Oo]rders (?:it|the (?:rook|Automaton)|your familiar|Carbuncle|Demi-|Solar)")]
    private static partial Regex OtherPetRegex();
}
