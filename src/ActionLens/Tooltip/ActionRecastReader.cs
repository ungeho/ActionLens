// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace ActionLens.Tooltip;

/// <summary>特性、スキルスピード、状態を反映した、現在のリキャストを読む。</summary>
/// <remarks>
/// 標準の Tooltip の「リキャスト」も、ゲーム内部でこの関数の値を使う。
/// 装備と状態で変わるので、結果を保存せず、必要になるたびに読む。
/// </remarks>
public sealed class ActionRecastReader(IPlayerState playerState, IObjectTable objectTable, IPluginLog log)
{
    private bool loggedError;

    /// <summary>ミリ秒。読めなければ null。例外は投げない。</summary>
    public int? Read(uint actionId)
    {
        if (!ThreadSafety.IsMainThread || !playerState.IsLoaded || objectTable.LocalPlayer == null)
        {
            return null;
        }

        try
        {
            return ActionManager.GetAdjustedRecastTime(ActionType.Action, actionId, true) is > 0 and var value ? value : null;
        }
        catch (Exception ex)
        {
            // ゲームの更新で関数が見つからない場合など。秒数を書かないだけで、比較は続ける。
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, $"リキャストを取得できませんでした: Action {actionId}");
            }

            return null;
        }
    }
}
