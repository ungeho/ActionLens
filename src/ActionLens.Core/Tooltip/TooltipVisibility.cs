// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>補足を表示する対象かを決める。ActionLens は PvE の戦闘アクションを対象とする。</summary>
public static class TooltipVisibility
{
    /// <param name="isPvpAction">Action.IsPvP。</param>
    /// <param name="isInPvp">PvP コンテンツの中か(ウルヴズジェイル係船場は含めない)。</param>
    public static bool ShouldShow(bool isPvpAction, bool isInPvp) => !isPvpAction && !isInPvp;

    /// <summary>採集職・製作職のアクションか(ClassJob 8〜18)。範囲の概念がないので、開発者表示だけで扱う。</summary>
    public static bool IsCrafterOrGatherer(uint classJobId) => classJobId is >= 8 and <= 18;
}
