// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>
/// Tooltip に表示する補足情報(B-1 の技術検証用)。
/// </summary>
/// <param name="DisplayedActionId">Tooltip が表示しているアクション(名前の照合で特定したID)。</param>
/// <param name="AgentActionId">AgentActionDetail.ActionId。</param>
/// <param name="AgentOriginalId">AgentActionDetail.OriginalId(アップグレード前のID)。</param>
/// <param name="AgentAdjustedId">AgentActionDetail.AdjustedId(アップグレード後のID)。</param>
/// <param name="ManagerAdjustedId">ActionManager.GetAdjustedActionId(OriginalId) の結果。取得できない場合は null。</param>
/// <param name="EffectiveLevel">現在の有効レベル(レベルシンク後)。取得できない場合は null。</param>
/// <param name="IsLevelSynced">レベルシンク中か。</param>
/// <param name="CastType">Action.CastType。</param>
/// <param name="Range">Action.Range。</param>
/// <param name="EffectRange">Action.EffectRange。</param>
/// <param name="XAxisModifier">Action.XAxisModifier。</param>
public sealed record ActionTooltipInfo(
    uint DisplayedActionId,
    uint AgentActionId,
    uint AgentOriginalId,
    uint AgentAdjustedId,
    uint? ManagerAdjustedId,
    int? EffectiveLevel,
    bool IsLevelSynced,
    byte CastType,
    sbyte Range,
    byte EffectRange,
    byte XAxisModifier);
