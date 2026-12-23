// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Localization;

/// <summary>表示文言を取り出す。計算処理と表示文言を分離するためのインターフェース。</summary>
public interface ILocalizer
{
    /// <summary>キーに対応する文言を返す。見つからない場合はキーそのものを返す。</summary>
    string Get(string key);
}
