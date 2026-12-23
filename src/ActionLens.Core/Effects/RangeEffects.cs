// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Effects;

/// <summary>範囲と効果の対応を、何から決めたか。</summary>
public enum RangeEffectBasis
{
    /// <summary>対応データ(range-effects.json)による。</summary>
    Mapped,

    /// <summary>範囲が1つだけなので、説明文の効果のうち、その範囲に及ぶと分かるものを割り当てた。</summary>
    SingleRange,

    /// <summary>条件付きの効果しかないので、それを割り当てた。</summary>
    ConditionalOnly,

    /// <summary>このアクション自身の範囲に及ぶ効果はない。性質は <see cref="ActionEffects.FollowUp"/> が示す。</summary>
    FollowUp,

    /// <summary>性質は分かっているが、意図して専用の表示を付けない。効果が見つからない場合とは区別する。</summary>
    IntentionallyPlain,

    /// <summary>範囲が複数あるのに対応データがない。推測しない。</summary>
    Unmapped,

    /// <summary>説明文から、この範囲に及ぶ効果が見つからない。</summary>
    NoEffect,

    /// <summary>有効レベルが分からないなど、説明文を解析できない。</summary>
    NoDescription,
}

/// <summary>見つけた効果を、範囲に割り当てなかった理由。</summary>
public enum ExclusionReason
{
    /// <summary>コンボ、確率、被弾など、条件を満たしたときだけ発生する。</summary>
    Conditional,

    /// <summary>自分だけ、特定の味方だけなど、範囲の対象とは違う相手に及ぶ。</summary>
    OtherRecipient,

    /// <summary>説明文に、違う半径が書かれている。</summary>
    DifferentRadius,

    /// <summary>同じ範囲に及ぶと言える根拠がない。</summary>
    UnclearRange,
}

/// <param name="IsRadiusUnverified">説明文に半径の記載がなく、範囲の半径と同じかどうかを確かめられていない。</param>
/// <param name="Trigger">いつ出るか。即時でない効果を、即時と同じ記号にしないために使う。</param>
public sealed record AssignedEffect(
    EffectKind Kind, EffectRecipient Recipient, bool IsRadiusUnverified = false, EffectTrigger Trigger = EffectTrigger.OnUse);

/// <summary>主な範囲には割り当てなかった、HP や MP の回復、バリア。どの範囲に及ぶかは示さない。</summary>
/// <param name="Recipient">説明文に相手の記載がなければ、攻撃なら自分、それ以外は主な範囲の相手とする。</param>
public sealed record SupplementalEffect(EffectKind Kind, EffectRecipient Recipient, EffectTrigger Trigger);

public sealed record ExcludedEffect(EffectKind Kind, ExclusionReason Reason);

/// <summary>1つの範囲(<see cref="AreaEffect.Key"/>)の効果。</summary>
/// <param name="Effects">この範囲に及ぶ効果。本文の効果が先で、追加効果が後。</param>
public sealed record RangeEffect(
    string Key, IReadOnlyList<AssignedEffect> Effects, RangeEffectBasis Basis, IReadOnlyList<ExcludedEffect> Excluded)
{
    /// <summary>重複のない分類。1つ以上あり、分からなければ <see cref="EffectCategory.Unknown"/> だけになる。</summary>
    public IReadOnlyList<EffectCategory> Categories { get; } = EffectCategories.Of(Effects.Select(e => e.Kind));

    /// <summary>この分類の効果が、どれも範囲の半径と同じだと確かめられていないか。</summary>
    public bool IsRadiusUnverified(EffectCategory category)
    {
        var effects = Effects.Where(e => EffectCategories.Of(e.Kind) == category).ToList();
        return effects.Count > 0 && effects.All(e => e.IsRadiusUnverified);
    }

    public bool Affects(EffectRecipient recipient) => Effects.Any(e => e.Recipient == recipient);
}

/// <summary>後続または変化先のアクションの性質。範囲は含まない。</summary>
/// <param name="ActionIds">このレベルの説明文に根拠があるもの。</param>
/// <param name="Kinds">後続の効果。</param>
/// <param name="ConditionalKinds">後続の命中時などに出る、このアクション自身の条件付きの効果。後続の効果とは分けて持つ。</param>
public sealed record FollowUpEffects(FollowUpRelation Relation, 
    IReadOnlyList<uint> ActionIds, IReadOnlyList<EffectKind> Kinds, IReadOnlyList<EffectKind> ConditionalKinds)
{
    public IReadOnlyList<EffectCategory> Categories { get; } = EffectCategories.Of(Kinds.Concat(ConditionalKinds));
}

/// <param name="Detected">アクション全体で見つけた効果。範囲との対応は <paramref name="Ranges"/> だけが示す。</param>
/// <param name="FollowUp">別のアクションを通じて効果が出る場合の、その性質。自身の直接の効果は <paramref name="Ranges"/> が示す。</param>
/// <param name="Movement">移動。範囲には含めない。</param>
/// <param name="Supplements">主な範囲の色にも形にも含めない付随効果。</param>
public sealed record ActionEffects(
    IReadOnlyList<DetectedEffect> Detected, IReadOnlyList<RangeEffect> Ranges, FollowUpEffects? FollowUp = null,
    MovementEffect? Movement = null, IReadOnlyList<SupplementalEffect>? Supplements = null)
{
    public RangeEffect? Find(string key) => Ranges.FirstOrDefault(r => r.Key == key);
}

/// <summary>範囲ごとに、及ぶ効果を決める。</summary>
/// <param name="map">対応データ。</param>
/// <param name="areas">後続アクションの範囲を調べるために使う。</param>
/// <param name="potencies">後続アクションの説明文を調べるために使う。</param>
public sealed partial class RangeEffectResolver(RangeEffectMap map, AreaResolver areas, PotencyRepository potencies)
{
    /// <param name="area">範囲の解析結果。</param>
    /// <param name="profile">同じアクションの威力解析の結果。なければ、すべて不明にする。</param>
    public ActionEffects Resolve(ActionAreaInfo area, PotencyProfile? profile)
    {
        if (profile == null || profile.RawDescription.Length == 0)
        {
            return new([], area.Effects.Select(e => Empty(e.Key, RangeEffectBasis.NoDescription)).ToList());
        }

        var effects = ResolveDirect(area, profile);
        if (map.IsIntentionallyPlain(area.Raw.ActionId))
        {
            return effects with { Ranges = area.Effects.Select(e => Empty(e.Key, RangeEffectBasis.IntentionallyPlain)).ToList(), Supplements = [] };
        }

        var own = effects.Ranges.Where(r => r.Basis == RangeEffectBasis.ConditionalOnly).SelectMany(r => r.Effects).Select(e => e.Kind);
        if (ResolveFollowUp(profile, own) is not { } followUp)
        {
            return effects;
        }

        // 使った時点で出る効果もあれば(原初の解放の行動妨害の無効など)、後続の性質とは分けて残す。
        // 自身が別のアクションになるものの説明は、変化先の効果なので残さない。
        var hasDirect = followUp.Relation == FollowUpRelation.Enables && effects.Ranges.Any(r => r.Basis != RangeEffectBasis.ConditionalOnly && r.Categories[0] != EffectCategory.Unknown);
        return effects with
        {
            Ranges = hasDirect ? effects.Ranges : area.Effects.Select(e => Empty(e.Key, RangeEffectBasis.FollowUp)).ToList(),
            FollowUp = followUp,
            Supplements = [],
        };
    }

    /// <summary>文言があるか。「Eukrasian Prognosis」を「Eukrasian Prognosis II」の一部と取り違えない。</summary>
    public static bool MentionsEvidence(PotencyProfile profile, string evidence) =>
        profile.Lines.Any(l => Regex.IsMatch(l.Text, $@"(?<!\w){Regex.Escape(evidence)}(?!\w| [IVX]+\b)"));

    private ActionEffects ResolveDirect(ActionAreaInfo area, PotencyProfile profile)
    {
        var detected = EffectClassifier.Detect(profile);
        var mapping = map.Find(area.Raw.ActionId);
        var ranges = area.Effects.Select(e => ResolveRange(e, area, detected, mapping)).ToList();
        return new(
            detected,
            ranges,
            Movement: map.IsPetMovement(area.Raw.ActionId) ? null : MovementDetector.Detect(profile, detected),
            Supplements: FindSupplements(area, detected, ranges));
    }

    private static List<SupplementalEffect> FindSupplements(
        ActionAreaInfo area, IReadOnlyList<DetectedEffect> detected, IReadOnlyList<RangeEffect> ranges)
    {
        // 範囲との対応が分からないアクションでは、主な効果と付随効果も区別できない。
        if (ranges.Any(r => r.Basis == RangeEffectBasis.Unmapped))
        {
            return [];
        }

        var targetsEnemy = detected.Any(d => d is { Tier: EffectTier.Main, IsConditional: false, Recipient: EffectRecipient.Enemy });
        return detected.Where(d => EffectCategories.IsSustain(d.Kind))
            .Select(d => new SupplementalEffect(d.Kind, SupplementRecipient(d, area, targetsEnemy), d.Trigger))
            // 味方に自分が含まれていても、自分だけへの別の回復(クレメンシー)は残す。
            .Where(s => !ranges.Any(r => r.Effects.Any(e => e.Kind == s.Kind && e.Recipient == s.Recipient)))

            // 離れた味方を中心とする範囲で、既に示している(癒やしのワルツ)。
            .Where(s => s.Recipient != EffectRecipient.SpecificAlly || area.Effects.All(e => e.Origin != EffectOrigin.LinkedAlly))
            .GroupBy(s => (s.Kind, s.Recipient))
            .Select(g => g.FirstOrDefault(s => s.Trigger == EffectTrigger.OnUse) ?? g.First())
            .ToList();
    }

    private FollowUpEffects? ResolveFollowUp(PotencyProfile profile, IEnumerable<EffectKind> own, bool nested = false)
    {
        if (map.FindFollowUp(profile.ActionId) is not { } mapping)
        {
            return null;
        }

        List<uint> ids = [];
        List<EffectKind> kinds = [];
        foreach (var target in mapping.Targets)
        {
            // レベルによって後続アクションが変わるので、今の説明文にあるものだけを使う。
            if (!MentionsEvidence(profile, target.Evidence)
                || potencies.Catalog.Find(target.ActionId) is not { } facts
                || potencies.Get(target.ActionId, profile.ClassJobId, profile.Level) is not { } followUp)
            {
                continue;
            }

            var found = ResolveDirect(areas.Resolve(facts.Area, profile.Level), followUp).Ranges.SelectMany(r => r.Effects).Select(e => e.Kind)
                .Where(k => EffectCategories.Of(k) != EffectCategory.Unknown).ToList();
            if (found.Count == 0 && !nested)
            {
                // 変化先も準備アクションなら、その後続まで1段だけたどる(イマジンウェポン → イマジンハンマー → ハンマースタンプ)。
                found = ResolveFollowUp(followUp, [], nested: true)?.Kinds.ToList() ?? [];
            }

            if (found.Count > 0)
            {
                ids.Add(target.ActionId);
                kinds.AddRange(found);
            }
        }

        return ids.Count > 0 ? new(mapping.Relation, ids, kinds.Distinct().ToList(), own.Distinct().ToList()) : null;
    }

    private static RangeEffect ResolveRange(
        AreaEffect range, ActionAreaInfo area, IReadOnlyList<DetectedEffect> detected, RangeEffectMapping? mapping)
    {
        // 説明文が変わって根拠がなくなった対応は使わない。
        if (mapping?.Ranges.FirstOrDefault(r => r.Key == range.Key) is { } mapped
            && (mapping.RelatedActionId != null || mapped.Kinds.All(k => detected.Any(d => d.Kind == k))))
        {
            return new(
                range.Key,
                mapped.Kinds.Select(k => new AssignedEffect(k, MappedRecipient(k, range, detected), Trigger: MappedTrigger(k, detected))).ToList(),
                RangeEffectBasis.Mapped,
                []);
        }

        if (area.Effects.Count > 1)
        {
            return Empty(range.Key, RangeEffectBasis.Unmapped);
        }

        var targetsEnemy = detected.Any(d => d is { Tier: EffectTier.Main, IsConditional: false, Recipient: EffectRecipient.Enemy });
        var judged = detected.OrderBy(d => d.Tier).Select(d => (Effect: d, Reason: Judge(d, range, area.Raw, targetsEnemy))).ToList();
        var assigned = judged.Where(j => j.Reason == null && !j.Effect.IsConditional).ToList();
        var basis = RangeEffectBasis.SingleRange;
        if (assigned.All(j => EffectCategories.Of(j.Effect.Kind) == EffectCategory.Unknown))
        {
            // 分類できる効果が条件付きのものしかなければ、それを使う。
            var conditional = judged.Where(j => j.Reason == null && j.Effect.IsConditional).ToList();
            if (conditional.Any(j => EffectCategories.Of(j.Effect.Kind) != EffectCategory.Unknown))
            {
                assigned = conditional;
                basis = RangeEffectBasis.ConditionalOnly;
            }
            else if (assigned.Count == 0)
            {
                basis = RangeEffectBasis.NoEffect;
            }
        }

        return new(
            range.Key,
            assigned.Select(j => new AssignedEffect(
                j.Effect.Kind, Recipient(j.Effect.Recipient, range), IsRadiusUnverified(j.Effect, targetsEnemy), j.Effect.Trigger))
                .GroupBy(e => (e.Kind, e.Recipient, e.IsRadiusUnverified))
                .Select(g => g.FirstOrDefault(e => e.Trigger == EffectTrigger.OnUse) ?? g.First()).ToList(),
            basis,
            judged.Except(assigned).Select(j => new ExcludedEffect(j.Effect.Kind, j.Reason ?? ExclusionReason.Conditional)).Distinct().ToList());
    }

    /// <summary>効果がこの範囲に及ぶと言えなければ、その理由を返す。条件の有無は、ここでは見ない。</summary>
    private static ExclusionReason? Judge(DetectedEffect effect, AreaEffect range, RawActionData raw, bool targetsEnemy)
    {
        var isArea = range.Shape != AreaShape.SingleTarget;
        if (effect.Recipient == EffectRecipient.SpecificAlly)
        {
            return ExclusionReason.OtherRecipient;
        }

        if (effect.Tier == EffectTier.Additional && RadiusRegex().Match(effect.SourceText) is { Success: true } radius
            && range.Radius != float.Parse(radius.Groups[1].Value, CultureInfo.InvariantCulture))
        {
            return ExclusionReason.DifferentRadius;
        }

        if (effect.Recipient == EffectRecipient.Enemy)
        {
            // 攻撃の追加効果は、攻撃が当たった敵に付く。敵だけを対象に選ぶものは、その敵に付く。
            // 味方への効果に付く場合は、周囲の敵と書かれているときだけ認める。
            return effect.Tier == EffectTier.Main || targetsEnemy
                || raw is { CanTargetHostile: true, CanTargetSelf: false, CanTargetParty: false }
                || (isArea && effect.SourceText.Contains("nearby enemies", StringComparison.Ordinal))
                ? null
                : ExclusionReason.OtherRecipient;
        }

        if (targetsEnemy)
        {
            if (effect.Recipient != EffectRecipient.Ally)
            {
                return ExclusionReason.OtherRecipient;
            }

            // 攻撃と一緒に味方も回復するものなど。攻撃の範囲と中心が同じだと分かる円だけに認める。
            var sameCircle = range.Shape == AreaShape.Circle
                && range.Origin is EffectOrigin.Self or EffectOrigin.Ground or EffectOrigin.PetOrObject;
            return sameCircle && effect.SourceText.Contains("nearby party members", StringComparison.Ordinal)
                ? null
                : ExclusionReason.UnclearRange;
        }

        // 味方への効果に付く「自分だけ」の追加効果は、範囲や対象の相手には及ばない。
        return effect is { Tier: EffectTier.Additional, Recipient: EffectRecipient.Self } && (isArea || range.Origin != EffectOrigin.Self)
            ? ExclusionReason.OtherRecipient
            : null;
    }

    /// <summary>攻撃と一緒に味方へ及ぶ効果で、半径が書かれていない。対象が違うので、攻撃と同じ半径とは限らない。</summary>
    private static bool IsRadiusUnverified(DetectedEffect effect, bool targetsEnemy) =>
        targetsEnemy && effect.Recipient == EffectRecipient.Ally && !RadiusRegex().IsMatch(effect.SourceText);

    private static EffectRecipient MappedRecipient(EffectKind kind, AreaEffect range, IReadOnlyList<DetectedEffect> detected) =>
        EffectCategories.AffectsEnemy(kind) ? EffectRecipient.Enemy
        : range is { Shape: AreaShape.SingleTarget, Origin: EffectOrigin.Self } ? EffectRecipient.Self
        : detected.Any(d => d.Kind == kind && d.Recipient == EffectRecipient.SpecificAlly)
            && !detected.Any(d => d.Kind == kind && d.Recipient == EffectRecipient.Ally) ? EffectRecipient.SpecificAlly
        : EffectRecipient.Ally;

    private static EffectRecipient SupplementRecipient(DetectedEffect effect, ActionAreaInfo area, bool targetsEnemy) =>
        effect.Recipient != EffectRecipient.Unspecified ? effect.Recipient

        // 後で別のアクションを使った相手に付くので、ここでは決まらない(ニュートラルセクト)。
        : effect.SourceText.Contains("When casting ", StringComparison.Ordinal) ? EffectRecipient.Unspecified
        : targetsEnemy ? EffectRecipient.Self
        : Recipient(effect.Recipient, area.Primary);

    private static EffectTrigger MappedTrigger(EffectKind kind, IReadOnlyList<DetectedEffect> detected)
    {
        var triggers = detected.Where(d => d.Kind == kind).Select(d => d.Trigger).ToList();
        return triggers.Contains(EffectTrigger.OnUse) ? EffectTrigger.OnUse : triggers.FirstOrDefault();
    }

    /// <summary>相手の記載がなければ、自分への単体効果なら自分、それ以外は味方とする。</summary>
    private static EffectRecipient Recipient(EffectRecipient recipient, AreaEffect range) =>
        recipient != EffectRecipient.Unspecified ? recipient
        : range is { Shape: AreaShape.SingleTarget, Origin: EffectOrigin.Self } ? EffectRecipient.Self
        : EffectRecipient.Ally;

    private static RangeEffect Empty(string key, RangeEffectBasis basis) => new(key, [], basis, []);

    [GeneratedRegex(@"within (?:a radius of )?(\d+) yalms")]
    private static partial Regex RadiusRegex();
}
