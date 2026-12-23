// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Comparison;

/// <summary>アップグレードの系列。1手ずつの比較とコンボの比較で共通に使う。</summary>
public static class ActionSeries
{
    /// <summary>系列のうち、現在のレベルと習得状態で使うアクションを選ぶ。</summary>
    public static (ActionFacts? Action, ReasonEntry? Problem) Select(IActionCatalog catalog, IReadOnlyList<uint> series, ComparisonContext context)
    {
        ReasonEntry? problem = null;
        foreach (var id in series.Reverse())
        {
            if (catalog.Find(id) is not { } facts)
            {
                return (null, new(ComparisonReason.ActionNotFound, id));
            }

            if (facts.RequiredLevel > context.Level)
            {
                problem ??= new(ComparisonReason.NotLearnedAtLevel, id);
                continue;
            }

            // 習得済みかを判定できない場合は、レベルの条件だけで選ぶ。
            if (facts.UnlockLink != 0 && context.IsUnlocked(id) == false)
            {
                problem = new(ComparisonReason.NotUnlocked, id);
                continue;
            }

            return (facts, null);
        }

        return (null, problem);
    }
}
