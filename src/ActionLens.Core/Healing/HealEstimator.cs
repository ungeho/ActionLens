// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Healing;

/// <summary>威力・継続効果のモデルを、現在の能力値でHPに換算する。</summary>
/// <remarks>
/// <para>
/// 回復量 = 回復力 ÷ 100 × 主能力値の項 × 武器の項 × 意志力 × 不屈 × 特性(× 速度)(× 自身の補正)。
/// 式と係数の根拠、検証した範囲は docs/継続効果の検証記録.md の第10〜17章にある。
/// </para>
/// <para>
/// 計算順と途中の丸め方は確定していない。下限は毎回切り捨て、上限は丸めずに求めて、どちらの場合も範囲に入るようにする。
/// 違いは数HPなので、能力値が低いときだけ目に見える。
/// </para>
/// </remarks>
public sealed partial class HealEstimator(HealModelSet data)
{
    /// <summary>妖精のジョブ係数。主能力値の基準と武器の項の両方に使う。</summary>
    private const int PetJobModifier = 100;

    private readonly SpeedEvaluator speed = new(data);

    /// <summary>回復・バリアのないアクションでは null。</summary>
    public HealEstimate? Estimate(PotencyProfile profile, PotencyTimeline timeline, CharacterStats? stats)
    {
        if (!profile.Components.Any(c => c.Kind is PotencyKind.Heal or PotencyKind.HealOverTime or PotencyKind.Barrier))
        {
            return null;
        }

        var models = new Dictionary<EffectActor, HpModel>();
        var parts = timeline.Parts.Where(p => p.Kind is PotencyKind.Heal or PotencyKind.HealOverTime)
            .Select(p => EstimatePart(profile.ActionId, p, timeline, stats, models)).ToList();
        var immediates = parts.Where(p => p.Role == PartRole.Immediate).ToList();
        var sustained = timeline.Sustained.Where(s => s.Component.Kind == PotencyKind.HealOverTime)
            .SelectMany(s => Combine(s, timeline, parts)).ToList();
        var barriers = profile.Components.Where(c => c.Kind == PotencyKind.Barrier)
            .Select(c => EstimateBarrier(profile, c, immediates, stats, models)).ToList();
        var stacked = EstimateStacked(profile, immediates, models);
        if (stacked != null)
        {
            immediates.Remove(stacked.Triggered);
        }

        return new(stats, [.. models.Values], immediates, sustained, barriers,
            profile.Components.Any(c => c is { Kind: PotencyKind.Damage or PotencyKind.DamageOverTime, Condition: null }), stacked);
    }

    /// <summary>1つの実行主体の倍率を求める。求められなければ理由を返す。</summary>
    public (HpModel? Model, HpUnsupportedReason? Reason) BuildModel(CharacterStats? stats, EffectActor actor)
    {
        if (stats is not { WeaponDamage: > 0, MainStat: > 0 })
        {
            return (null, HpUnsupportedReason.StatsUnavailable);
        }

        if (NotApplicable(stats) is { } mismatch)
        {
            return (null, mismatch);
        }

        if (stats.IsLimitedJob)
        {
            return (null, HpUnsupportedReason.LimitedJob);
        }

        if (actor is EffectActor.Seraph or EffectActor.OtherPet)
        {
            return (null, HpUnsupportedReason.PetModel);
        }

        if (actor == EffectActor.Unknown)
        {
            return (null, HpUnsupportedReason.UnknownActor);
        }

        if (data.FindLevel(stats.Level) is not { } level)
        {
            return (null, HpUnsupportedReason.LevelCoefficient);
        }

        // 妖精の主能力値は、本体からジョブ係数と種族の分を除いた値。ほかの能力値と特性は本体のものを使う。
        var isPet = actor != EffectActor.Player;
        var main = isPet
            ? stats.MainStat - ((level.Main * stats.JobModifier / 100) - (level.Main * PetJobModifier / 100)) - stats.TribeMainStatBonus
            : stats.MainStat;
        var modifier = isPet ? PetJobModifier : stats.JobModifier;

        // 主能力値の項(Calculate と同じ式)が1未満なら、回復量が0以下・負になる。計算式の適用範囲の外として推定しない(通常の能力値の結果は変わらない)。
        if (decimal.Floor(100 + (level.Coefficient * (main - level.Main) / level.Main)) < 1)
        {
            return (null, HpUnsupportedReason.MainStatTooLow);
        }

        // 各能力値の倍率は、0.1%単位で切り捨てる。
        decimal Step(decimal weight, int value, int basis) =>
            1 + (decimal.Floor(weight * Math.Max(0, value - basis) / level.Divisor) / 1000);
        return (
            new(
                actor, level, main, modifier, stats.WeaponDamage + (level.Main * modifier / 1000),
                Step(140, stats.Determination, level.Main), Step(112, stats.Tenacity, level.Sub), 1 + (stats.HealingTraitPercent / 100m),
                SpeedRules.Multiplier(stats.Speed, stats.Level)!.Value, 0.4m + Step(200, stats.CriticalHit, level.Sub),
                data.FindVerified(stats.ClassJobId, stats.Level, Measured(actor))),
            null);
    }

    private static HpUnsupportedReason? NotApplicable(CharacterStats stats) => stats.NotApplicable switch
    {
        StatsMismatch.OtherJob => HpUnsupportedReason.OtherJob,
        StatsMismatch.AboveLevel => HpUnsupportedReason.AboveLevel,
        _ => null,
    };

    /// <summary>回復力1回分の範囲。</summary>
    /// <param name="speedFactor">速度の倍率。直接回復では 1。</param>
    public static HpRange Calculate(HpModel model, int potency, decimal speedFactor, decimal modifierFactor, decimal variancePercent, bool critical)
    {
        var level = model.LevelModel;
        var main = 100 + (level.Coefficient * (model.MainStat - level.Main) / level.Main);
        decimal[] factors =
        [
            model.WeaponTerm / 100m, model.Determination, model.Tenacity, model.Trait,
            speedFactor, modifierFactor, critical ? model.Critical : 1,
        ];
        var low = factors.Aggregate(decimal.Floor(potency * decimal.Floor(main) / 100), (v, f) => decimal.Floor(v * f));
        var high = factors.Aggregate(potency * main / 100, (v, f) => v * f);
        var variance = variancePercent / 100;
        return new(decimal.Floor(low * (1 - variance)), decimal.Round(high * (1 + variance), MidpointRounding.AwayFromZero));
    }

    private HpEstimate EstimatePart(
        uint actionId, ValuePart part, PotencyTimeline timeline, CharacterStats? stats, Dictionary<EffectActor, HpModel> models)
    {
        var actor = data.ActorOf(actionId, part.Actor.Value);
        var variance = VarianceRules.HalfWidthPercent(part.Variance);
        var hits = part.Role == PartRole.Immediate ? part.Count!.Maximum : 1;
        var (factor, unknownModifier) = ModifierOf(part, timeline);
        var (model, reason) = GetModel(stats, actor, models);
        if (reason == null && variance == null)
        {
            reason = HpUnsupportedReason.VarianceUnknown;
        }

        // 相当回復力の表示と同じ判定。倍率は丸めた表示の値ではなく、能力値から求めたものを使う。
        var judged = part.Role == PartRole.Immediate ? null : speed.Evaluate(actionId, ActionKind.Unknown, part, stats);
        var speedFactor = judged == null ? 1 : judged.Multiplier;
        if (reason == null && speedFactor == null)
        {
            reason = HpUnsupportedReason.SpeedUnknown;
        }

        var unverified = new List<UnverifiedCondition>();
        HpRange? normal = null, critical = null;
        if (reason == null)
        {
            unverified.AddRange(FindUnverified(stats!, actor, part.Variance));
            if (judged?.Reference.Status == SpeedStatus.Provisional)
            {
                unverified.Add(UnverifiedCondition.SpeedStat);
            }

            if (unknownModifier)
            {
                unverified.Add(UnverifiedCondition.SelfModifier);
            }

            HpRange Range(bool crit) =>
                Calculate(model!, part.Potency, speedFactor!.Value, factor, variance!.Value, crit).Times(hits, hits);
            normal = Range(false);
            critical = Range(true);
        }

        return new(
            part.Component, part.Role, part.Potency, hits, part.Condition, part.Role == PartRole.Immediate ? null : part.Count, actor, part.Variance, variance,
            factor, normal, critical, unverified, reason)
        {
            SpeedFactor = speedFactor ?? 1,
        };
    }

    /// <summary>
    /// スタック型の設置物。被弾時の回復(説明文の回復力)と、終了時の「回復力 × 残りスタック数」を、本人の能力値で計算する。
    /// 説明文の値がデータと一致しなければ、通常の条件付き回復として扱う。
    /// </summary>
    private HpStacked? EstimateStacked(PotencyProfile profile, List<HpEstimate> immediates, Dictionary<EffectActor, HpModel> models)
    {
        if (data.FindStacked(profile.ActionId) is not { } s)
        {
            return null;
        }

        var triggered = immediates.Where(p => p is { Condition.Kind: PotencyConditionKind.Triggered } && p.Potency == s.TriggeredPotency).ToList();
        var perStackLine = $"Cure Potency: {s.PotencyPerRemainingStack.ToString(CultureInfo.InvariantCulture)} for every remaining stack";
        if (triggered.Count != 1 || !profile.Unsupported.Any(l => l.Reason == UnsupportedReason.PerStackFormula && l.Text.StartsWith(perStackLine, StringComparison.Ordinal)))
        {
            return null;
        }

        var t = triggered[0];
        HpRange? Calc(int potency, bool critical) =>
            t.Normal == null ? null
            : potency == 0 ? new(0, 0)
            : Calculate(models[t.Actor], potency, 1, t.ModifierFactor, t.VariancePercent!.Value, critical);
        var outcomes = Enumerable.Range(0, s.Stacks + 1).Select(n =>
        {
            var remaining = s.Stacks - n;
            var potency = (s.TriggeredPotency * n) + (s.PotencyPerRemainingStack * remaining);
            var normal = t.Normal == null ? null : t.Normal.Times(n, n) + Calc(s.PotencyPerRemainingStack * remaining, false)!;
            return new HpStackOutcome(n, remaining, potency, normal);
        }).ToList();
        return new(
            t, s.Stacks, s.PotencyPerRemainingStack, Calc(s.PotencyPerRemainingStack, false), Calc(s.PotencyPerRemainingStack, true), outcomes,
            s.ObservedRatioMinimum, s.ObservedRatioMaximum,
            t.Normal == null ? t.Unverified : [.. t.Unverified, UnverifiedCondition.PlacedObjectModifier]);
    }

    /// <summary>乗ると分かっている自身の補正だけを掛ける。威力の表示と同じく、1つでも不明なら全体を含めない。</summary>
    private static (decimal Factor, bool Unknown) ModifierOf(ValuePart part, PotencyTimeline timeline)
    {
        if (part.Modifiers.Count == 0)
        {
            return (1, false);
        }

        // 着弾と合わせる技では、着弾と継続の両方で分かっているときだけ使う。
        var hasImmediate = timeline.Combined.Any(c => ReferenceEquals(c.Immediate, part.Component) || ReferenceEquals(c.Sustained.Component, part.Component));
        return part.Modifiers.Any(m => m.AppliesTo(part.Role) == null || (hasImmediate && m.Immediate == null))
            ? (1, true)
            : (part.Modifiers.Aggregate(1m, (f, m) => m.AppliesTo(part.Role)!.Value ? f * (1 + (m.Percent / 100m)) : f), false);
    }

    private static IEnumerable<HpSustained> Combine(SustainedEffect s, PotencyTimeline timeline, List<HpEstimate> parts)
    {
        var ticks = parts.Where(p => ReferenceEquals(p.Component, s.Component)).ToList();
        var initial = ticks.FirstOrDefault(p => p.Role == PartRole.InitialTick);
        var periodic = ticks.First(p => p.Role == PartRole.PeriodicTick);
        var periodicTotal = periodic is { Normal: { } each, Count: { } count } ? each.Times(count.Minimum, count.Maximum) : null;
        var immediates = timeline.Combined.Where(c => ReferenceEquals(c.Sustained, s))
            .Select(c => parts.FirstOrDefault(p => ReferenceEquals(p.Component, c.Immediate))).DefaultIfEmpty(null);
        foreach (var immediate in immediates)
        {
            var total = periodicTotal;
            foreach (var part in new[] { immediate, initial }.OfType<HpEstimate>())
            {
                total = total != null && part.Normal != null
                    ? total + (part.Role == PartRole.InitialTick ? part.Normal.Times(part.Count!.Minimum, part.Count.Maximum) : part.Normal)
                    : null;
            }

            var unverified = new[] { immediate, initial, periodic }.OfType<HpEstimate>().SelectMany(p => p.Unverified);
            yield return new(
                s.Activation, immediate, initial, periodic, periodicTotal, total,
                (s.Ticks is { Basis: ValueBasis.Assumed } && periodicTotal != null ? unverified.Append(UnverifiedCondition.TickCount) : unverified)
                    .Distinct().ToList());
        }
    }

    private HpBarrier EstimateBarrier(
        PotencyProfile profile, PotencyComponent c, List<HpEstimate> heals, CharacterStats? stats, Dictionary<EffectActor, HpModel> models)
    {
        // 「Additional Sect Effect」のように、見出しにだけ発生条件が書かれたものがある。
        var condition = c.Condition
            ?? (NamedEffectRegex().Match(c.SourceLine) is { Success: true } named ? new(PotencyConditionKind.State, named.Groups["name"].Value) : null);
        HpBarrier Unsupported(HpUnsupportedReason? reason) => new(c.BarrierBasis!.Value, c.Value, condition, null, null, null, null, [], reason);
        switch (c.BarrierBasis)
        {
            case BarrierBasis.PercentOfMaximumHp:
                if (stats != null && NotApplicable(stats) is { } mismatch)
                {
                    return Unsupported(mismatch);
                }

                if (stats?.MaximumHp is not > 0)
                {
                    return Unsupported(stats?.MaximumHpNotSimulated == true ? HpUnsupportedReason.MaximumHpNotSimulated : HpUnsupportedReason.StatsUnavailable);
                }

                var owner = c.SourceLine.Contains("target's maximum HP", StringComparison.Ordinal) ? MaximumHpOwner.Target
                    : c.SourceLine.Contains("your maximum HP", StringComparison.Ordinal) || !c.SourceLine.Contains("party member", StringComparison.Ordinal)
                        ? MaximumHpOwner.Self
                    : MaximumHpOwner.Unspecified;
                // 整数の掛け算で桁あふれしないよう、decimal で求める(結果は変わらない)。
                var amount = decimal.Floor((decimal)stats.MaximumHp.Value * c.Value / 100m);
                return new(
                    c.BarrierBasis.Value, c.Value, condition, new(amount, amount), null, null, owner,
                    owner == MaximumHpOwner.Self ? [] : [UnverifiedCondition.TargetMaximumHp], null);

            case BarrierBasis.PercentOfHealing:
                var sources = heals.Where(h => h.Condition == c.Condition).ToList();
                var source = sources.Count == 1 ? sources[0] : heals.Count == 1 && c.Condition == null ? heals[0] : null;
                if (source?.Normal == null)
                {
                    return Unsupported(source?.Unsupported ?? HpUnsupportedReason.BarrierBase);
                }

                var extra = CriticalExtraRegex().Match(c.SourceLine);
                return new(
                    c.BarrierBasis.Value, c.Value, condition ?? source.Condition, source.Normal.Percent(c.Value), source.Critical!.Percent(c.Value),
                    extra.Success ? source.Critical.Percent(int.Parse(extra.Groups["v"].Value, CultureInfo.InvariantCulture)) : null,
                    null, [.. source.Unverified, UnverifiedCondition.BarrierRatio], null);

            default:
                var actor = data.ActorOf(profile.ActionId, EffectActor.Player);
                var (model, reason) = GetModel(stats, actor, models);
                if (model == null)
                {
                    return Unsupported(reason);
                }

                // 回復力相当のバリアがクリティカルになるかは分からないので、通常の値だけを出す。
                var variance = VarianceRules.HalfWidthPercent(VarianceRule.DirectHeal)!.Value;
                return new(
                    BarrierBasis.EquivalentPotency, c.Value, condition, Calculate(model, c.Value, 1, 1, variance, false), null, null, null,
                    [.. FindUnverified(stats!, actor, VarianceRule.DirectHeal), UnverifiedCondition.BarrierModel], null);
        }
    }

    private (HpModel? Model, HpUnsupportedReason? Reason) GetModel(
        CharacterStats? stats, EffectActor actor, Dictionary<EffectActor, HpModel> models)
    {
        if (models.TryGetValue(actor, out var cached))
        {
            return (cached, null);
        }

        var (model, reason) = BuildModel(stats, actor);
        if (model != null)
        {
            models[actor] = model;
        }

        return (model, reason);
    }

    /// <summary>フェアリーかセラフィムが実行する技は、フェアリーとして計算する。</summary>
    private static EffectActor Measured(EffectActor actor) => actor == EffectActor.FaerieOrSeraph ? EffectActor.Faerie : actor;

    /// <summary>実測の条件と違う点。</summary>
    private IEnumerable<UnverifiedCondition> FindUnverified(CharacterStats stats, EffectActor actor, VarianceRule kind)
    {
        var measured = Measured(actor);
        var verified = data.FindVerified(stats.ClassJobId, stats.Level, measured);
        if (verified == null)
        {
            var knownJob = data.Verified.Any(v => v.ClassJobId == stats.ClassJobId && v.Actor == measured);
            var knownLevel = data.Verified.Any(v => v.Level == stats.Level && v.Actor == measured);
            if (!knownJob)
            {
                yield return UnverifiedCondition.Job;
            }

            if (!knownLevel || knownJob)
            {
                yield return UnverifiedCondition.Level;
            }
        }
        else if (!verified.Kinds.Contains(kind))
        {
            yield return UnverifiedCondition.EffectKind;
        }

        // Lv76・Lv90 の実測は、アイテムレベルのシンクも含む(Lv90 はレベルシンクの上限とコンテンツの上限の両方)。
        if (stats.WeaponSyncUncertain || (stats.WeaponSynced && verified is not { Level: < 100 }))
        {
            yield return UnverifiedCondition.ItemLevelSync;
        }

        if (stats.PartySize > 1)
        {
            yield return measured == EffectActor.Player ? UnverifiedCondition.RoleBonus : UnverifiedCondition.PetRoleBonus;
        }

        if (stats.HasFoodOrMedicine)
        {
            yield return UnverifiedCondition.FoodOrMedicine;
        }
    }

    [GeneratedRegex(@"^Additional (?<name>\w+ Effect):")]
    private static partial Regex NamedEffectRegex();

    [GeneratedRegex(@"When critical HP is restored, also grants .+, nullifying damage equaling (?<v>\d+)%")]
    private static partial Regex CriticalExtraRegex();
}
