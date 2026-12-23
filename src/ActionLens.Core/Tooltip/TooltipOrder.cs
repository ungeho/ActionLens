// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>機能ごとの情報を、Tooltip に書く順に並べる。</summary>
public static class TooltipOrder
{
    /// <summary>
    /// 範囲、対象数の判断と威力・回復、時刻の順に並べる。威力の結論が、時刻の値とその定義の説明の後ろに埋もれないようにする。
    /// 防御効果の時刻(<paramref name="defensive"/>)は、その技の主な結果なので、威力・回復より前に書く。
    /// </summary>
    /// <param name="area">範囲と射程。</param>
    /// <param name="timing">効果適用遅延と、防御効果の時刻。</param>
    /// <param name="defensive"><paramref name="timing"/> に、防御効果の時刻があるか。</param>
    /// <param name="countdown">0秒着弾の目安。</param>
    /// <param name="movement">移動の時刻。</param>
    /// <param name="performance">対象数の判断、相対威力、減衰、継続効果、回復量。</param>
    public static IReadOnlyList<TooltipLine> Arrange(
        IReadOnlyList<TooltipLine> area, IReadOnlyList<TooltipLine> timing, bool defensive,
        IReadOnlyList<TooltipLine> countdown, IReadOnlyList<TooltipLine> movement, IReadOnlyList<TooltipLine> performance) =>
        defensive ? [.. area, .. timing, .. countdown, .. movement, .. performance] : [.. area, .. performance, .. timing, .. countdown, .. movement];
}
