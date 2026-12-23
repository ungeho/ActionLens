// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Localization;

/// <summary>表示言語の設定。プラグインの設定には数値で保存する(値を変えない)。</summary>
public enum DisplayLanguage
{
    /// <summary>ゲームのクライアント言語に合わせる(日本語以外は英語)。</summary>
    Auto = 0,
    Japanese = 1,
    English = 2,
}
