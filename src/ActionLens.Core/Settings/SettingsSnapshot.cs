// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Localization;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Settings;

/// <summary>設定画面のどこにある設定か。初期化の単位になる。</summary>
public enum SettingsSection
{
    /// <summary>最上部(補足情報の有効化、表示モード、表示言語)。</summary>
    General,

    /// <summary>表示内容タブ。</summary>
    Content,

    /// <summary>詳細表示タブ。</summary>
    Detailed,
}

/// <summary>
/// 利用者が設定画面で変えられる表示の設定。コピー・読み込み・初期化の対象で、初期値の唯一の定義。
/// </summary>
/// <remarks>計測データ、ログ、個人情報は持たない(プラグインの設定にもない)。</remarks>
public sealed record SettingsSnapshot
{
    /// <summary>初期値。</summary>
    public static SettingsSnapshot Default { get; } = new();

    public bool ShowTooltipInfo { get; init; } = true;

    public TooltipDisplayMode DisplayMode { get; init; } = TooltipDisplayMode.Normal;

    public DisplayLanguage Language { get; init; } = DisplayLanguage.Auto;

    public bool ShowAreaFigure { get; init; } = true;

    public bool ShowHpEstimate { get; init; } = true;

    public bool ShowSpeedAdjusted { get; init; } = true;

    public DelayDisplayScope ApplicationDelayDisplay { get; init; } = DelayDisplayScope.Important;

    public bool ShowCountdownAim { get; init; } = true;

    public bool ShowMovementTiming { get; init; } = true;

    public bool AlignTooltipRows { get; init; } = true;

    public bool ShowInfoEvidence { get; init; } = true;

    public bool ShowInfoConditions { get; init; } = true;

    public bool ShowInfoSupplements { get; init; } = true;

    public bool ShowInfoGlossary { get; init; } = true;

    /// <summary>この場所の設定だけを初期値に戻したもの。</summary>
    public SettingsSnapshot Reset(SettingsSection section) =>
        SettingField.All.Where(f => f.Section == section).Aggregate(this, (s, f) => f.Set(s, f.Get(Default)));

    /// <summary>値が違う設定(表示の順)。</summary>
    public IReadOnlyList<SettingField> Differences(SettingsSnapshot other) =>
        [.. SettingField.All.Where(f => !Equals(f.Get(this), f.Get(other)))];
}

/// <summary>1つの設定。JSON の名前、画面の場所、ラベルの翻訳キーを持つ。</summary>
public sealed record SettingField(
    string Key, SettingsSection Section, string LabelKey, Type ValueType, Func<SettingsSnapshot, object> Get, Func<SettingsSnapshot, object, SettingsSnapshot> Set)
{
    /// <summary>すべての設定。設定画面の順。</summary>
    public static IReadOnlyList<SettingField> All { get; } =
    [
        Bool("showTooltipInfo", SettingsSection.General, "Config.ShowTooltipInfo", s => s.ShowTooltipInfo, (s, v) => s with { ShowTooltipInfo = v }),
        Enum("displayMode", SettingsSection.General, "Config.DisplayMode", s => s.DisplayMode, (s, v) => s with { DisplayMode = v }),
        Enum("language", SettingsSection.General, "Config.Language", s => s.Language, (s, v) => s with { Language = v }),
        Bool("showAreaFigure", SettingsSection.Content, "Config.ShowAreaFigure", s => s.ShowAreaFigure, (s, v) => s with { ShowAreaFigure = v }),
        Bool("showHpEstimate", SettingsSection.Content, "Config.ShowHpEstimate", s => s.ShowHpEstimate, (s, v) => s with { ShowHpEstimate = v }),
        Bool("showSpeedAdjusted", SettingsSection.Content, "Config.ShowSpeedAdjusted", s => s.ShowSpeedAdjusted, (s, v) => s with { ShowSpeedAdjusted = v }),
        Enum("applicationDelayDisplay", SettingsSection.Content, "Config.DelayDisplay", s => s.ApplicationDelayDisplay, (s, v) => s with { ApplicationDelayDisplay = v }),
        Bool("showCountdownAim", SettingsSection.Content, "Config.ShowCountdownAim", s => s.ShowCountdownAim, (s, v) => s with { ShowCountdownAim = v }),
        Bool("showMovementTiming", SettingsSection.Content, "Config.ShowMovementTiming", s => s.ShowMovementTiming, (s, v) => s with { ShowMovementTiming = v }),
        Bool("alignTooltipRows", SettingsSection.Detailed, "Config.AlignTooltipRows", s => s.AlignTooltipRows, (s, v) => s with { AlignTooltipRows = v }),
        Bool("showInfoEvidence", SettingsSection.Detailed, "Config.ShowEvidence", s => s.ShowInfoEvidence, (s, v) => s with { ShowInfoEvidence = v }),
        Bool("showInfoConditions", SettingsSection.Detailed, "Config.ShowConditions", s => s.ShowInfoConditions, (s, v) => s with { ShowInfoConditions = v }),
        Bool("showInfoSupplements", SettingsSection.Detailed, "Config.ShowSupplements", s => s.ShowInfoSupplements, (s, v) => s with { ShowInfoSupplements = v }),
        Bool("showInfoGlossary", SettingsSection.Detailed, "Config.ShowGlossary", s => s.ShowInfoGlossary, (s, v) => s with { ShowInfoGlossary = v }),
    ];

    /// <summary>画面のラベルの翻訳キーから設定を引く。ないキーは実装の誤りなので例外にする。</summary>
    public static SettingField ByLabel(string labelKey) => All.First(f => f.LabelKey == labelKey);

    private static SettingField Bool(string key, SettingsSection section, string label, Func<SettingsSnapshot, bool> get, Func<SettingsSnapshot, bool, SettingsSnapshot> set) =>
        new(key, section, label, typeof(bool), s => get(s), (s, v) => set(s, (bool)v));

    private static SettingField Enum<T>(string key, SettingsSection section, string label, Func<SettingsSnapshot, T> get, Func<SettingsSnapshot, T, SettingsSnapshot> set)
        where T : struct, System.Enum =>
        new(key, section, label, typeof(T), s => get(s), (s, v) => set(s, (T)v));
}
