// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;

namespace ActionLens.Core.Profiles;

/// <summary>IL の上限そのものの確かさ(保存した値)。</summary>
public enum CapCertainty
{
    Certain,
    Uncertain,

    /// <summary>この項目を追加する前に保存したプロファイル(null)。確定とも不確かとも扱わない。</summary>
    NotRecorded,
}

/// <summary>表示の文言のキーと、埋め込む値。</summary>
public sealed record TextPart(string Key, params object[] Args);

/// <summary>
/// キャプチャ条件のうち、シンクにかかわる表示を決める(シミュレーションの画面)。
/// コンテンツの実効の IL の上限、上限の根拠と確かさ、武器そのものの IL、武器の基本性能への補正とその確かさを、別々に示す。
/// 保存した値は書き換えない。
/// </summary>
public static class CaptureSyncDisplay
{
    /// <summary>根拠そのものが「不確か」を表すもの(古い保存でも根拠は記録されている)。</summary>
    private static readonly HashSet<ItemLevelCapSource> UncertainSources =
    [
        ItemLevelCapSource.MinimumItemLevelUnknown,
        ItemLevelCapSource.MinimumItemLevelWithContentSync,
        ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync,
    ];

    /// <summary>上限の確かさの記録。null(古い保存)は未記録で、根拠から補わない。</summary>
    public static CapCertainty Certainty(CaptureConditions c) => c.ItemLevelCapUncertain switch
    {
        true => CapCertainty.Uncertain,
        false => CapCertainty.Certain,
        null => CapCertainty.NotRecorded,
    };

    /// <summary>
    /// 要約で「未確定」と示すか。確かさの記録が不確か、または記録した根拠が不確かを表すとき。
    /// 確かさが未記録なだけ(古い保存)では示さない(詳細で「未記録」と示す)。
    /// </summary>
    public static bool SummaryUncertain(CaptureConditions c) =>
        c.ItemLevelCapUncertain == true || c.ItemLevelCapSource is { } s && UncertainSources.Contains(s);

    /// <summary>要約のシンクの部分。上限が不確かなら <paramref name="uncertain"/> を true にする(「未確定」を添える)。</summary>
    public static TextPart Summary(CaptureConditions c, out bool uncertain)
    {
        uncertain = SummaryUncertain(c);
        if (c.ItemLevelCap is { } cap)
        {
            return c.LevelSynced ? new("SummaryLevelSyncCap", cap) : new("SummaryItemLevelCap", cap);
        }

        if (uncertain)
        {
            // 上限があるかどうかも確定できない(例: 制限解除でレベルシンクなし、下限アイテムレベルの設定あり)。
            uncertain = false;
            return new(c.LevelSynced ? "SummaryLevelSyncCapUnknown" : "SummaryItemLevelCapUnknown");
        }

        if (!c.LevelSynced && OldWithoutCap(c))
        {
            return new("SummaryItemLevelCapNotRecorded");
        }

        return new(c.LevelSynced ? "SummaryLevelSync" : "SummaryNoSync");
    }

    /// <summary>
    /// 確かさを記録していない古い保存で、上限が null だが上限が働いていたかもしれない(コンテンツの中か、レベルシンク中)。
    /// その版は、武器が下がらないとき上限を保存していなかった。
    /// </summary>
    private static bool OldWithoutCap(CaptureConditions c) =>
        c.ItemLevelCap == null && c.ItemLevelCapUncertain == null && (c.ContentFinderConditionId != 0 || c.LevelSynced);

    /// <summary>
    /// コンテンツの実効の IL の上限。上限がなければ「なし」。
    /// 確かさを記録していない古い保存で上限が null のときは、武器に当てはめた上限だけを保存していた版なので「記録なし」。
    /// </summary>
    public static TextPart ItemLevelCap(CaptureConditions c) => c.ItemLevelCap switch
    {
        { } cap => new("ItemLevelValue", cap),
        null when SummaryUncertain(c) => new("ItemLevelCapUnknown"),
        null when OldWithoutCap(c) => new("ItemLevelCapNotRecorded"),
        null => new("NoSync"),
    };

    public static TextPart CapCertaintyText(CaptureConditions c) => new($"CapCertainty.{Certainty(c)}");

    /// <summary>武器そのものの IL(上限を当てはめる前)。装備していなかった、または読めなかったときは「—」。</summary>
    public static TextPart WeaponItemLevel(CapturedWeapon w) =>
        w.ItemLevel > 0 ? new("WeaponItemLevelValue", w.ItemLevel, w.EquipLevel) : new("NoValue");

    /// <summary>武器の基本性能を上限で下げたか、と確かさ。</summary>
    public static TextPart WeaponSync(CapturedWeapon w) => new(
        "WeaponSyncValue",
        w.MagicSynced || w.PhysicalSynced ? "WeaponReduced" : "WeaponNotReduced",
        w.SyncUncertain ? "WeaponSyncUncertain" : "WeaponSyncCertain");

    /// <summary>表示の文言のキー(<see cref="SimulationText.RequiredKeys"/> に含める)。</summary>
    public static IReadOnlyList<string> Keys { get; } =
    [
        "SummaryLevelSyncCapUnknown", "SummaryItemLevelCapUnknown", "SummaryItemLevelCapNotRecorded", "SummaryUncertain", "ItemLevelValue", "ItemLevelCapNotRecorded", "ItemLevelCapUnknown",
        "WeaponItemLevelValue", "NoValue", "WeaponSyncValue", "WeaponReduced", "WeaponNotReduced", "WeaponSyncUncertain", "WeaponSyncCertain",
        "Field.ItemLevelCap", "Field.CapCertainty", "Field.WeaponItemLevel", "Field.WeaponSync",
        .. Enum.GetNames<CapCertainty>().Select(n => $"CapCertainty.{n}"),
    ];
}
