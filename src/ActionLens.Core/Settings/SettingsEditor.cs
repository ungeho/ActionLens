// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Settings;

/// <summary>
/// 設定画面からの変更の唯一の入り口。必ず、新しい値を設定に入れてから、保存と再描画を求める。
/// </summary>
/// <remarks>
/// 画面が設定への代入と保存を別々に行うと、変更前の値を保存する誤りが起きる(v0.2.0 までのチェックボックス)。
/// 画面には設定の本体も保存の処理も渡さず、この型だけを渡す。
/// </remarks>
/// <param name="read">今の設定を読む。</param>
/// <param name="write">設定に入れる。</param>
/// <param name="saveAndRefresh">保存と再描画。新しい値が入った後に、変更1回につき1回呼ぶ。</param>
public sealed class SettingsEditor(Func<SettingsSnapshot> read, Action<SettingsSnapshot> write, Action saveAndRefresh)
{
    /// <summary>今の設定。</summary>
    public SettingsSnapshot Current => read();

    /// <summary>設定を入れ替え、保存と再描画を求める。</summary>
    public void Apply(SettingsSnapshot settings)
    {
        write(settings);
        saveAndRefresh();
    }

    /// <summary>1つの設定を変え、保存と再描画を求める。</summary>
    public void Set(SettingField field, object value) => Apply(field.Set(Current, value));
}
