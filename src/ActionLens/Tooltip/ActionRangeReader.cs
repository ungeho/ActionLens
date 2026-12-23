// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Ranges;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace ActionLens.Tooltip;

/// <summary>ゲームが解決したアクションの射程を読む。</summary>
/// <remarks>現在の主武器と状態で変わる値なので、結果を保存せず、必要になるたびに読む。</remarks>
public sealed class ActionRangeReader(IPlayerState playerState, IObjectTable objectTable, IPluginLog log)
{
    private bool loggedError;

    /// <summary>射程と、射程を短くする状態のスタック数を読む。例外は投げない。</summary>
    public (RangeReading Reading, int? ReductionStacks) Read(uint actionId)
    {
        // プレイヤーの装備と状態を参照するので、メインスレッドで、プレイヤーがいるときだけ呼ぶ。
        if (!ThreadSafety.IsMainThread)
        {
            return (new(null, RangeFailure.NotMainThread), null);
        }

        if (!playerState.IsLoaded || objectTable.LocalPlayer is not { } player)
        {
            return (new(null, RangeFailure.PlayerNotLoaded), null);
        }

        try
        {
            var stacks = 0;
            foreach (var status in player.StatusList)
            {
                if (status.StatusId == ActionRangeResolver.ReductionStatusId)
                {
                    stacks = status.Param;
                    break;
                }
            }

            return (new(ActionManager.GetActionRange(actionId), RangeFailure.None), stacks);
        }
        catch (Exception ex)
        {
            // ゲームの更新で関数が見つからない場合など。Tooltip のほかの表示は続ける。
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, $"射程を取得できませんでした: Action {actionId}");
            }

            return (new(null, RangeFailure.CallFailed), null);
        }
    }
}
