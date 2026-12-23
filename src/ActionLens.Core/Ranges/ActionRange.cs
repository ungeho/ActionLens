// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;

namespace ActionLens.Core.Ranges;

/// <summary>射程の計算に使ったアクションIDを、どこから取ったか。</summary>
public enum RangeIdSource
{
    None,
    AgentActionId,
    AgentAdjustedId,
}

/// <summary>射程のIDと、名前の照合で特定した表示中のIDとの関係。</summary>
public enum RangeIdStatus
{
    Unresolved,
    MatchesDisplayed,

    /// <summary>射程と名前で、ゲームが別のアクションを使っている。誤りとは限らない(魔獣使いの「はなつ」など)。</summary>
    DiffersFromDisplayed,
}

public enum RangeStatus
{
    Resolved,

    /// <summary>0 を取得したが、正当な 0 か、主武器などを読めなかった結果かを区別できない。</summary>
    AmbiguousZero,

    Unavailable,
}

public enum RangeFailure
{
    None,
    ActionIdUnresolved,
    ActionNotFound,
    NotMainThread,
    PlayerNotLoaded,
    CallFailed,
    InvalidValue,
}

/// <summary>解決値の根拠。</summary>
public enum RangeBasis
{
    Unknown,

    /// <summary>Action.Range の値。</summary>
    SheetValue,

    /// <summary>装備中の主武器のデータ(Action.Range が -1)。AA の射程を意味しない。</summary>
    MainHandWeapon,

    /// <summary>生の値や既知の状態からは説明できない、ゲームの計算結果。</summary>
    GameValue,
}

/// <summary>標準 Tooltip の「距離」との照合結果。</summary>
public enum RangeTooltipMatch
{
    NotCompared,
    TextUnreadable,
    Matches,
    Differs,
}

/// <param name="ActionId">射程の計算に使うID。特定できなければ 0。</param>
public readonly record struct RangeActionId(uint ActionId, RangeIdSource Source, RangeIdStatus Status);

/// <summary>ActionManager.GetActionRange の呼び出し結果。</summary>
public readonly record struct RangeReading(float? Value, RangeFailure Failure);

/// <summary>アクションの射程。効果範囲、移動距離、AA の射程、ヒットボックスを含む実際の使用可能距離のいずれでもない。</summary>
/// <param name="RawRange"><paramref name="ActionId"/> の Action.Range の生の値。行がなければ null。</param>
/// <param name="ResolvedRange">ゲームが返した値。状態が確定でなくても、取得した値は残す。</param>
/// <param name="ReductionStacks">射程を短くする状態(水鏡)のスタック数。読めなければ null。</param>
/// <param name="TooltipText">標準 Tooltip の「距離」の文字列。</param>
/// <param name="TooltipRange">その文字列から読み取った値。</param>
public sealed record ActionRangeInfo(
    uint ActionId,
    RangeIdSource IdSource,
    RangeIdStatus IdStatus,
    int? RawRange,
    float? ResolvedRange,
    RangeStatus Status,
    RangeFailure Failure,
    RangeBasis Basis,
    int? ReductionStacks,
    string? TooltipText,
    int? TooltipRange,
    RangeTooltipMatch TooltipMatch);

/// <summary>ゲームから読んだ値を、状態と根拠の分かる射程にまとめる。</summary>
public static partial class ActionRangeResolver
{
    /// <summary>主武器の射程を使うことを表す Action.Range の値。</summary>
    public const int MainHandRange = -1;

    /// <summary>射程を短くする状態「水鏡」の Status ID。1スタックにつき 1/16 短くなる。</summary>
    public const uint ReductionStatusId = 433;

    private const int ReductionDenominator = 16;

    /// <summary>標準 Tooltip が距離の計算に使うIDを決める。</summary>
    /// <remarks>
    /// ゲームは ActionId を使い、AdjustedId を設定したときだけ、距離を AdjustedId で計算する(2026.11.25 の実行ファイルの解析)。
    /// 名前は使わない。同じ名前で射程の違うアクション(エンリポスト 7527 と 45960 など)があるため。
    /// </remarks>
    public static RangeActionId SelectId(uint displayedId, uint agentActionId, uint agentAdjustedId)
    {
        var (id, source) = agentAdjustedId != 0 ? (agentAdjustedId, RangeIdSource.AgentAdjustedId)
            : agentActionId != 0 ? (agentActionId, RangeIdSource.AgentActionId)
            : (0u, RangeIdSource.None);
        return new(id, source,
            id == 0 ? RangeIdStatus.Unresolved
            : id == displayedId ? RangeIdStatus.MatchesDisplayed
            : RangeIdStatus.DiffersFromDisplayed);
    }

    /// <param name="tooltipText">標準 Tooltip の「距離」。照合の対象外なら null。</param>
    public static ActionRangeInfo Resolve(
        RangeActionId id, int? rawRange, RangeReading reading, int? reductionStacks, string? tooltipText)
    {
        // NaN と無限大は JSON に書けず、値としても使えない。
        var value = reading.Value is { } v && float.IsFinite(v) ? v : (float?)null;
        var failure = id.ActionId == 0 ? RangeFailure.ActionIdUnresolved
            : rawRange == null ? RangeFailure.ActionNotFound
            : reading.Failure != RangeFailure.None ? reading.Failure
            : value is null or < 0 ? RangeFailure.InvalidValue
            : RangeFailure.None;

        var status = failure != RangeFailure.None ? RangeStatus.Unavailable
            : value == 0 && rawRange != 0 && !(reductionStacks >= ReductionDenominator) ? RangeStatus.AmbiguousZero
            : RangeStatus.Resolved;
        var basis = status == RangeStatus.Unavailable ? RangeBasis.Unknown : GetBasis(rawRange!.Value, value!.Value, reductionStacks);

        var tooltipRange = ParseTooltip(tooltipText);
        var match = tooltipText == null || status == RangeStatus.Unavailable ? RangeTooltipMatch.NotCompared
            : tooltipRange == null ? RangeTooltipMatch.TextUnreadable
            : tooltipRange == RoundForTooltip(value!.Value) ? RangeTooltipMatch.Matches
            : RangeTooltipMatch.Differs;

        return new(
            id.ActionId, id.Source, id.Status, rawRange, value, status, failure, basis,
            reductionStacks, tooltipText, tooltipRange, match);
    }

    /// <summary>標準 Tooltip と同じ丸め方(0.5 を足して切り捨て)。</summary>
    public static int RoundForTooltip(float value) => (int)(value + 0.5f);

    /// <summary>「3m」「3y」のような文字列から数値を取り出す。数値が1つだけでなければ null。</summary>
    public static int? ParseTooltip(string? text) =>
        text != null && SingleNumber().Match(text) is { Success: true } m
        && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static RangeBasis GetBasis(int raw, float value, int? stacks)
    {
        if (raw == MainHandRange)
        {
            return RangeBasis.MainHandWeapon;
        }

        var expected = raw * (1 - Math.Clamp(stacks ?? 0, 0, ReductionDenominator) / (float)ReductionDenominator);
        return MathF.Abs(value - expected) < 0.01f ? RangeBasis.SheetValue : RangeBasis.GameValue;
    }

    [GeneratedRegex("^[^0-9.]*([0-9]+)[^0-9.]*$")]
    private static partial Regex SingleNumber();
}
