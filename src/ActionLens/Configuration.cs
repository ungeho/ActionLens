// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Localization;
using ActionLens.Core.Settings;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;
using Dalamud.Configuration;

namespace ActionLens;

/// <summary>プラグイン設定。Dalamud が JSON として保存する。</summary>
/// <remarks>
/// 初期値は <see cref="SettingsSnapshot.Default"/> にそろえる(コピー・読み込み・初期化と同じ定義)。
/// 表示の設定だけを持ち、計測データ、ログ、個人情報は持たない。
/// </remarks>
[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>アクション Tooltip に補足情報を表示する。</summary>
    public bool ShowTooltipInfo { get; set; } = SettingsSnapshot.Default.ShowTooltipInfo;

    /// <summary>アクション Tooltip の右上に範囲の図形を表示する。補足情報の表示とは独立に切り替える。</summary>
    public bool ShowAreaFigure { get; set; } = SettingsSnapshot.Default.ShowAreaFigure;

    /// <summary>詳細表示の箇条書きの項目を、まとまりごとに、ゲーム内で測った文字幅に合わせてそろえる。以前の設定にはないので、そろえる。</summary>
    public bool AlignTooltipRows { get; set; } = SettingsSnapshot.Default.AlignTooltipRows;

    /// <summary>HP回復量とバリア量の推定を表示する。以前の設定にはないので、表示になる。</summary>
    public bool ShowHpEstimate { get; set; } = SettingsSnapshot.Default.ShowHpEstimate;

    /// <summary>継続効果の、現在の速度を反映した相当威力・相当回復力を表示する。以前の設定にはないので、表示になる。</summary>
    public bool ShowSpeedAdjusted { get; set; } = SettingsSnapshot.Default.ShowSpeedAdjusted;

    /// <summary>効果適用遅延を表示する技。バージョン2までの設定では、<see cref="ShowApplicationDelay"/> から決める。</summary>
    public DelayDisplayScope ApplicationDelayDisplay { get; set; } = SettingsSnapshot.Default.ApplicationDelayDisplay;

    /// <summary>バージョン2までの「効果適用遅延を表示する」。読み込みだけに使い、保存しない。</summary>
    public bool? ShowApplicationDelay { get; set; }

    /// <summary>
    /// カウントダウン0秒に着弾させる目安を表示する。以前の設定にはないので、表示になる。
    /// 効果適用遅延に続く情報なので、<see cref="ApplicationDelayDisplay"/> が非表示なら、この値に関係なく出さない。
    /// </summary>
    public bool ShowCountdownAim { get; set; } = SettingsSnapshot.Default.ShowCountdownAim;

    /// <summary>移動スキルの移動の時刻と停止位置を表示する。以前の設定にはないので、表示になる。</summary>
    public bool ShowMovementTiming { get; set; } = SettingsSnapshot.Default.ShowMovementTiming;

    // 詳細表示などで、選択できる4種類の情報を出すか。以前の設定にはないので、すべて表示(従来の表示)になる。
    // 必須情報と開発者表示には影響しない。保存形式を単純に保つため、Core の型を入れ子にせず、真偽値のまま保存する
    // (Dalamud は型名付きの Json.NET で保存するので、別のアセンブリの型を入れ子にすると、読み込みが型の解決に左右される)。

    /// <summary>計算・測定の根拠を表示する。</summary>
    public bool ShowInfoEvidence { get; set; } = SettingsSnapshot.Default.ShowInfoEvidence;

    /// <summary>詳しい条件を表示する。</summary>
    public bool ShowInfoConditions { get; set; } = SettingsSnapshot.Default.ShowInfoConditions;

    /// <summary>補足説明を表示する。</summary>
    public bool ShowInfoSupplements { get; set; } = SettingsSnapshot.Default.ShowInfoSupplements;

    /// <summary>用語解説を表示する。</summary>
    public bool ShowInfoGlossary { get; set; } = SettingsSnapshot.Default.ShowInfoGlossary;

    /// <summary>上の4つの設定。保存しない。</summary>
    public TooltipInfoSettings InfoBlocks => new()
    {
        ShowEvidence = ShowInfoEvidence, ShowConditions = ShowInfoConditions, ShowSupplements = ShowInfoSupplements, ShowGlossary = ShowInfoGlossary,
    };

    /// <summary>JSON の保存で、<see cref="InfoBlocks"/> を書き出さないための規約(Json.NET)。</summary>
    public bool ShouldSerializeInfoBlocks() => false;

    /// <summary>補足の表示モード。バージョン1の設定にはないので、通常表示になる。</summary>
    public TooltipDisplayMode DisplayMode { get; set; } = SettingsSnapshot.Default.DisplayMode;

    /// <summary>補足情報と設定画面の表示言語。</summary>
    public DisplayLanguage Language { get; set; } = SettingsSnapshot.Default.Language;

    /// <summary>JSON の保存で、<see cref="ShowApplicationDelay"/> を書き出さないための規約(Json.NET)。</summary>
    public bool ShouldSerializeShowApplicationDelay() => false;

    /// <summary>利用者が変えられる設定の写し(コピー・初期化の比較用)。</summary>
    public SettingsSnapshot ToSnapshot() => new()
    {
        ShowTooltipInfo = ShowTooltipInfo, DisplayMode = DisplayMode, Language = Language,
        ShowAreaFigure = ShowAreaFigure, ShowHpEstimate = ShowHpEstimate, ShowSpeedAdjusted = ShowSpeedAdjusted, ApplicationDelayDisplay = ApplicationDelayDisplay,
        ShowCountdownAim = ShowCountdownAim, ShowMovementTiming = ShowMovementTiming,
        AlignTooltipRows = AlignTooltipRows, ShowInfoEvidence = ShowInfoEvidence, ShowInfoConditions = ShowInfoConditions,
        ShowInfoSupplements = ShowInfoSupplements, ShowInfoGlossary = ShowInfoGlossary,
    };

    /// <summary>写しの値を設定に入れる(読み込み・初期化を確認した後に使う)。保存は呼び出し側が行う。</summary>
    public void Apply(SettingsSnapshot settings)
    {
        ShowTooltipInfo = settings.ShowTooltipInfo;
        DisplayMode = settings.DisplayMode;
        Language = settings.Language;
        ShowAreaFigure = settings.ShowAreaFigure;
        ShowHpEstimate = settings.ShowHpEstimate;
        ShowSpeedAdjusted = settings.ShowSpeedAdjusted;
        ApplicationDelayDisplay = settings.ApplicationDelayDisplay;
        ShowCountdownAim = settings.ShowCountdownAim;
        ShowMovementTiming = settings.ShowMovementTiming;
        AlignTooltipRows = settings.AlignTooltipRows;
        ShowInfoEvidence = settings.ShowInfoEvidence;
        ShowInfoConditions = settings.ShowInfoConditions;
        ShowInfoSupplements = settings.ShowInfoSupplements;
        ShowInfoGlossary = settings.ShowInfoGlossary;
    }

    /// <summary>以前のバージョンの設定を、今の形にする。</summary>
    public void Migrate()
    {
        ApplicationDelayDisplay = DelayDisplayScopes.Migrate(Version, ShowApplicationDelay, ApplicationDelayDisplay);
        ShowApplicationDelay = null;
        Version = CurrentVersion;
    }
}
