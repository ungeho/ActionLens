// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Profiles;

/// <summary>2つのプロファイルを比べられるか(第一段階は同じジョブ・同じ実効レベルだけ)。</summary>
public enum ComparisonCompatibility
{
    Comparable,
    DifferentJob,
    DifferentLevel,
}

/// <summary>装備以外で、A と B の計算条件が違う点(両方に記録がある条件だけ)。1つでもあれば、差を装備だけによるものと断定しない。</summary>
public enum ProfileConditionDifference
{
    /// <summary>食事(状態 48)の有無。</summary>
    Food,

    /// <summary>薬(状態 49)の有無。</summary>
    Medicine,

    /// <summary>食事・薬の有無(どちらかの記録で、食事と薬を分けられないとき)。</summary>
    FoodOrMedicine,

    /// <summary>レベルシンクの有無。</summary>
    LevelSync,

    /// <summary>コンテンツの実効 IL 上限。</summary>
    ItemLevelCap,

    /// <summary>上限の根拠か確かさ(両方に記録があるときだけ比べる)。</summary>
    ItemLevelCapBasis,

    /// <summary>キャプチャした場所。</summary>
    Content,

    /// <summary>コンテンツファインダーの入場の設定(両方に記録があるときだけ比べる)。</summary>
    DutyEntry,

    /// <summary>計算に使ったロールボーナスの率、または原本か暫定値か。</summary>
    RoleBonus,

    /// <summary>食事・薬以外の、自分に付いていた状態。</summary>
    Statuses,

    /// <summary>種族(主能力値の種族補正)。</summary>
    Tribe,

    /// <summary>キャプチャしたゲームの版。</summary>
    GameVersion,
}

/// <summary>
/// 記録がないため、A と B で同じとも違うとも言えない条件。一致したとは扱わない。
/// </summary>
public enum ProfileConditionUnrecorded
{
    /// <summary>食事の種類(両方に食事があっても、種類は記録していない)。</summary>
    FoodKind,

    /// <summary>薬の種類(両方に薬があっても、種類は記録していない)。</summary>
    MedicineKind,

    /// <summary>食事と薬の区別(状態の記録と食事・薬の有無が合わない)。</summary>
    FoodOrMedicineSplit,

    /// <summary>IL の上限の根拠か確かさ(古い版の保存値)。</summary>
    ItemLevelCapBasis,

    /// <summary>入場の設定(読めなかったか、古い版の保存値)。</summary>
    DutyEntry,

    /// <summary>キャプチャ時のロールボーナス(不明)。</summary>
    RoleBonus,
}

/// <summary>能力値の値を比べられるか。</summary>
public enum AttributeValueStatus
{
    Available,

    /// <summary>推定できない(ロールボーナスを変えたときの最大HP。換算を確かめていない)。</summary>
    NotEstimable,

    /// <summary>プロファイルに値がない。</summary>
    Missing,
}

/// <summary>能力値1つの比較(計算に使う値。ロールボーナスを変えたときは暫定値)。差は両方の値を使えるときだけ。</summary>
public sealed record AttributeDifference(string Key, int? A, int? B, AttributeValueStatus StatusA = AttributeValueStatus.Available, AttributeValueStatus StatusB = AttributeValueStatus.Available)
{
    public int? Difference => StatusA == AttributeValueStatus.Available && StatusB == AttributeValueStatus.Available && A is { } a && B is { } b ? b - a : null;

    /// <summary>どちらかが推定できない(差がない、とは区別する)。</summary>
    public bool NotEstimable => StatusA == AttributeValueStatus.NotEstimable || StatusB == AttributeValueStatus.NotEstimable;
}

/// <summary>プロファイルどうしの比較(条件と能力値)。元のプロファイルは変えない。</summary>
public sealed record ProfileComparisonSummary(
    ComparisonCompatibility Compatibility,
    IReadOnlyList<ProfileConditionDifference> Differences,
    IReadOnlyList<AttributeDifference> Attributes,
    IReadOnlyList<ProfileConditionUnrecorded> Unrecorded)
{
    /// <summary>
    /// 両方に記録がある装備以外の条件に違いがないか。記録がない条件(<see cref="Unrecorded"/>)は一致したとは扱わない。
    /// 違いがなくても、差が装備だけによると確かめたわけではない。
    /// </summary>
    public bool SameRecordedConditions => Differences.Count == 0;
}

/// <summary>比較する値の1つ。回復量の計算モデルの数値と、効果の種類・発動条件から作る(整形した文字列は使わない)。</summary>
/// <param name="Key">A と B を対応付けるキー。種類、同じ種類の中の順、発動条件、回復力、発動のタイミング、実行主体から作る。</param>
/// <param name="Normal">通常時(クリティカルなし)の範囲。換算できなければ null。</param>
public sealed record HealValue(
    string Key,
    HealSummaryKind Kind,
    HealSummaryColumn Column,
    PotencyConditionKind? Condition,
    int Potency,
    SustainedActivation? Activation,
    EffectActor? Actor,
    MaximumHpOwner? HpOwner,
    HpRange? Normal,
    IReadOnlyList<UnverifiedCondition> Unverified,
    HpUnsupportedReason? Unsupported);

/// <summary>差を出せたか。</summary>
public enum HealDeltaStatus
{
    /// <summary>差と変化率を出した。</summary>
    Computed,

    /// <summary>A の中心値が 0 なので、差だけを出し、変化率は出さない。</summary>
    BaseZero,

    /// <summary>A か B が換算できない。差も変化率も出さない。</summary>
    NotComputable,

    /// <summary>片方にしかない値(対応付けられない)。</summary>
    Unmatched,
}

/// <summary>1つの値の比較。差は通常時の推定回復量(推定バリア量)の中心値で求める。期待値や実測の平均ではない。</summary>
/// <param name="Difference">B − A の中心値。</param>
/// <param name="Ratio">A を基準にした変化率(0.0513 = +5.13%)。A が 0 か計算できなければ null。</param>
public sealed record HealDelta(HealValue? A, HealValue? B, decimal? Difference, decimal? Ratio, HealDeltaStatus Status)
{
    public HealValue Shape => A ?? B!;

    /// <summary>A・B のどちらかに未検証の条件がある。</summary>
    public bool HasUnverified => (A?.Unverified.Count ?? 0) > 0 || (B?.Unverified.Count ?? 0) > 0;
}

public static class ProfileComparison
{
    /// <summary>比べられるか。</summary>
    public static ComparisonCompatibility Compatibility(StatsProfile a, StatsProfile b) =>
        a.Conditions.ClassJobId != b.Conditions.ClassJobId ? ComparisonCompatibility.DifferentJob
        : a.Conditions.Level != b.Conditions.Level ? ComparisonCompatibility.DifferentLevel
        : ComparisonCompatibility.Comparable;

    /// <summary>条件の違いと能力値の差。能力値は、それぞれの計算に使う値(<see cref="SimulatedAttributes.Values"/>)。</summary>
    public static ProfileComparisonSummary Compare(
        StatsProfile a, SimulatedAttributes simulatedA, StatsProfile b, SimulatedAttributes simulatedB, IEnumerable<string> attributeKeys)
    {
        var ca = a.Conditions;
        var cb = b.Conditions;
        var differences = new List<ProfileConditionDifference>();
        void Check(bool different, ProfileConditionDifference d)
        {
            if (different)
            {
                differences.Add(d);
            }
        }

        var unrecorded = new List<ProfileConditionUnrecorded>();
        void Unknown(bool condition, ProfileConditionUnrecorded u)
        {
            if (condition)
            {
                unrecorded.Add(u);
            }
        }

        // 食事と薬: 状態の記録(48・49)と有無が合えば別々に比べる。合わなければ有無だけを比べ、区別は記録なしとする。種類は記録していない。
        if (FoodSplitKnown(ca) && FoodSplitKnown(cb))
        {
            Check(HasFood(ca) != HasFood(cb), ProfileConditionDifference.Food);
            Check(HasMedicine(ca) != HasMedicine(cb), ProfileConditionDifference.Medicine);
            Unknown(HasFood(ca) && HasFood(cb), ProfileConditionUnrecorded.FoodKind);
            Unknown(HasMedicine(ca) && HasMedicine(cb), ProfileConditionUnrecorded.MedicineKind);
        }
        else
        {
            Check(ca.HasFoodOrMedicine != cb.HasFoodOrMedicine, ProfileConditionDifference.FoodOrMedicine);
            Unknown(true, ProfileConditionUnrecorded.FoodOrMedicineSplit);
        }

        Check(ca.LevelSynced != cb.LevelSynced, ProfileConditionDifference.LevelSync);
        Check(ca.ItemLevelCap != cb.ItemLevelCap, ProfileConditionDifference.ItemLevelCap);

        // 上限の根拠・確かさ: 上限がある側に記録がなければ、比べられない。
        var basisNeededA = ca.ItemLevelCap != null || ca.LevelSynced || ca.ContentFinderConditionId != 0;
        var basisNeededB = cb.ItemLevelCap != null || cb.LevelSynced || cb.ContentFinderConditionId != 0;
        var basisMissing = (basisNeededA && (ca.ItemLevelCapSource == null || ca.ItemLevelCapUncertain == null))
            || (basisNeededB && (cb.ItemLevelCapSource == null || cb.ItemLevelCapUncertain == null));
        if (basisMissing)
        {
            Unknown(true, ProfileConditionUnrecorded.ItemLevelCapBasis);
        }
        else
        {
            Check(ca.ItemLevelCapSource != cb.ItemLevelCapSource || ca.ItemLevelCapUncertain != cb.ItemLevelCapUncertain, ProfileConditionDifference.ItemLevelCapBasis);
        }

        Check(ca.ContentFinderConditionId != cb.ContentFinderConditionId, ProfileConditionDifference.Content);

        // 入場の設定: コンテンツの中でキャプチャした側に記録がなければ、比べられない。
        var entryMissing = (ca.ContentFinderConditionId != 0 && ca.DutyEntry == null) || (cb.ContentFinderConditionId != 0 && cb.DutyEntry == null);
        if (entryMissing)
        {
            Unknown(true, ProfileConditionUnrecorded.DutyEntry);
        }
        else
        {
            Check(ca.DutyEntry != cb.DutyEntry, ProfileConditionDifference.DutyEntry);
        }

        // ロールボーナス: 計算に使う率が両方分かるときだけ比べる(暫定値かどうかも条件)。
        if (simulatedA.AppliedPercent == null || simulatedB.AppliedPercent == null)
        {
            Unknown(true, ProfileConditionUnrecorded.RoleBonus);
        }
        else
        {
            Check(
                simulatedA.AppliedPercent != simulatedB.AppliedPercent
                    || (simulatedA.Status == SimulationBonusStatus.Provisional) != (simulatedB.Status == SimulationBonusStatus.Provisional),
                ProfileConditionDifference.RoleBonus);
        }

        Check(!OtherStatuses(ca).SetEquals(OtherStatuses(cb)), ProfileConditionDifference.Statuses);
        Check(ca.TribeId != cb.TribeId, ProfileConditionDifference.Tribe);
        Check(ca.GameVersion != cb.GameVersion, ProfileConditionDifference.GameVersion);

        // 同じプロファイル: 保存した条件は同じもの(記録がない条件も同じ値)。違いうるのは、A・B で別に選んだロールボーナスだけ。
        if (a.Id == b.Id)
        {
            differences.Clear();
            unrecorded.Clear();
            Check(
                simulatedA.AppliedPercent != simulatedB.AppliedPercent
                    || (simulatedA.Status == SimulationBonusStatus.Provisional) != (simulatedB.Status == SimulationBonusStatus.Provisional),
                ProfileConditionDifference.RoleBonus);
        }

        var attributes = attributeKeys
            .Select(k =>
            {
                var (va, sa) = Value(simulatedA, k);
                var (vb, sb) = Value(simulatedB, k);
                return new AttributeDifference(k, va, vb, sa, sb);
            })
            .Where(d => d.StatusA != AttributeValueStatus.Missing || d.StatusB != AttributeValueStatus.Missing)
            .ToList();
        return new(Compatibility(a, b), differences, attributes, unrecorded);
    }

    /// <summary>計算に使う能力値。最大HP は、ロールボーナスを変えたとき推定できない(原本の値を、計算できる値として使わない)。</summary>
    private static (int? Value, AttributeValueStatus Status) Value(SimulatedAttributes s, string key) =>
        key == AttributeKeys.MaximumHp && !s.MaximumHpAvailable ? (null, AttributeValueStatus.NotEstimable)
        : s.Values.TryGetValue(key, out var v) ? (v, AttributeValueStatus.Available)
        : (null, AttributeValueStatus.Missing);

    private const uint FoodStatusId = 48;
    private const uint MedicineStatusId = 49;

    private static bool HasFood(CaptureConditions c) => c.StatusIds.Contains(FoodStatusId);

    private static bool HasMedicine(CaptureConditions c) => c.StatusIds.Contains(MedicineStatusId);

    /// <summary>状態の記録から、食事と薬を分けられるか(食事・薬の有無と合うか)。</summary>
    private static bool FoodSplitKnown(CaptureConditions c) => c.HasFoodOrMedicine == (HasFood(c) || HasMedicine(c));

    /// <summary>食事(48)・薬(49)以外の状態。</summary>
    private static HashSet<uint> OtherStatuses(CaptureConditions c) => [.. c.StatusIds.Where(id => id is not (FoodStatusId or MedicineStatusId))];

    /// <summary>
    /// 1つのアクションの比較する値。直接回復(条件付きを含む)、スタックの回復、継続回復、バリア(条件付きを含む)を、種類と発動条件で分けて並べる。
    /// 回復力(HP の量でないもの)は含めない。
    /// </summary>
    public static IReadOnlyList<HealValue> Values(HealEstimate e)
    {
        var values = new List<HealValue>();
        var ordinals = new Dictionary<HealSummaryKind, int>();
        void Add(HealSummaryKind kind, HealSummaryColumn column, PotencyConditionKind? condition, int potency, SustainedActivation? activation, EffectActor? actor,
            MaximumHpOwner? owner, HpRange? normal, IReadOnlyList<UnverifiedCondition> unverified, HpUnsupportedReason? reason, string extra = "")
        {
            var n = ordinals.TryGetValue(kind, out var i) ? i : 0;
            ordinals[kind] = n + 1;
            var key = string.Join(':', kind, n, condition?.ToString() ?? "-", potency.ToString(CultureInfo.InvariantCulture), activation?.ToString() ?? "-", actor?.ToString() ?? "-", extra);
            values.Add(new(key, kind, column, condition, potency, activation, actor, owner, normal, unverified, normal == null ? reason ?? HpUnsupportedReason.StatsUnavailable : null));
        }

        foreach (var p in e.Immediates.Where(p => !e.Sustained.Any(s => ReferenceEquals(s.Immediate, p))))
        {
            Add(HealSummaryKind.Direct, HealSummaryColumn.Heal, p.Condition?.Kind, p.Potency, null, p.Actor, null, p.Normal, p.Unverified, p.Unsupported);
        }

        if (e.Stacked is { } st)
        {
            Add(HealSummaryKind.StackTriggered, HealSummaryColumn.Heal, null, st.Triggered.Potency, null, st.Triggered.Actor, null, st.Triggered.Normal, st.Unverified, st.Triggered.Unsupported);
            Add(HealSummaryKind.StackRemaining, HealSummaryColumn.Heal, null, st.PotencyPerRemainingStack, null, st.Triggered.Actor, null, st.PerStackNormal, st.Unverified, st.Triggered.Unsupported);
        }

        foreach (var s in e.Sustained)
        {
            var kind = s.Total == null ? HealSummaryKind.SustainedPerTick
                : s.Immediate != null ? HealSummaryKind.DirectAndSustainedTotal
                : s.Initial != null ? HealSummaryKind.PlacementAndSustainedTotal
                : HealSummaryKind.SustainedTotal;
            Add(kind, HealSummaryColumn.Heal, s.Periodic.Condition?.Kind, s.Periodic.Potency, s.Activation, s.Periodic.Actor, null,
                s.Total ?? s.Periodic.Normal, s.Unverified, s.Periodic.Unsupported ?? s.Immediate?.Unsupported);
        }

        foreach (var b in e.Barriers)
        {
            Add(HealSummaryKind.Barrier, HealSummaryColumn.Barrier, b.Condition?.Kind, b.Value, null, null, b.HpOwner, b.Normal, b.Unverified, b.Unsupported, b.Basis.ToString());
        }

        return values;
    }

    /// <summary>
    /// A と B の値を、キーで対応付けて比べる。並びは A の順、A にないものは後ろ。
    /// 差は通常時の中心値の B − A。A の中心値が 0 なら変化率を出さない。片方でも換算できなければ、差も出さない。
    /// </summary>
    public static IReadOnlyList<HealDelta> Compare(HealEstimate? a, HealEstimate? b)
    {
        var va = a == null ? [] : Values(a);
        var vb = b == null ? [] : Values(b);
        var byKey = vb.ToDictionary(v => v.Key);
        var result = new List<HealDelta>();
        foreach (var x in va)
        {
            result.Add(Delta(x, byKey.GetValueOrDefault(x.Key)));
        }

        var seen = va.Select(v => v.Key).ToHashSet();
        result.AddRange(vb.Where(v => !seen.Contains(v.Key)).Select(v => Delta(null, v)));
        return result;
    }

    private static HealDelta Delta(HealValue? a, HealValue? b)
    {
        if (a == null || b == null)
        {
            return new(a, b, null, null, HealDeltaStatus.Unmatched);
        }

        if (a.Normal is not { } ra || b.Normal is not { } rb)
        {
            return new(a, b, null, null, HealDeltaStatus.NotComputable);
        }

        var difference = rb.Mid - ra.Mid;
        return ra.Mid == 0
            ? new(a, b, difference, null, HealDeltaStatus.BaseZero)
            : new(a, b, difference, difference / ra.Mid, HealDeltaStatus.Computed);
    }

    /// <summary>中心値の表示(Tooltip と同じ丸め: 1000 以上は「38.96k」)。</summary>
    public static string FormatAmount(decimal value)
    {
        var abs = Math.Abs(value);
        var sign = value < 0 ? "-" : string.Empty;
        return abs >= 1000
            ? sign + (abs / 1000).ToString("0.00", CultureInfo.InvariantCulture) + "k"
            : sign + decimal.Round(abs, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
    }

    /// <summary>差の表示(符号付き)。</summary>
    public static string FormatDifference(decimal value) =>
        value > 0 ? "+" + FormatAmount(value) : value < 0 ? FormatAmount(value) : "±0";

    /// <summary>変化率の表示(「+5.13%」)。</summary>
    public static string FormatRatio(decimal ratio)
    {
        var percent = decimal.Round(ratio * 100, 2, MidpointRounding.AwayFromZero);
        return percent > 0 ? $"+{percent.ToString("0.00", CultureInfo.InvariantCulture)}%"
            : percent < 0 ? $"{percent.ToString("0.00", CultureInfo.InvariantCulture)}%"
            : "±0.00%";
    }
}
