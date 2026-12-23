// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Potency;

/// <summary>減衰で端数が出たときの扱い。</summary>
public enum PotencyRounding
{
    /// <summary>端数を残したまま合計する(既定)。説明文の数値だけから求まる理論値。</summary>
    Exact,

    /// <summary>対象ごとに切り捨ててから合計する。ゲーム内の処理がこうだと確認したわけではない。</summary>
    FloorPerTarget,
}

/// <summary>直接効果の、対象数ごとの合計。継続効果は <see cref="Sustained.SustainedResolver"/> が扱う。</summary>
public static class PotencyCalculator
{
    /// <summary>主対象に与える値。</summary>
    public static decimal MainTarget(PotencyComponent component) => RequireDirect(component).Value * component.Hits;

    /// <summary>追加対象1体に与える値。減衰の記載がなければ主対象と同じ。</summary>
    public static decimal AdditionalTarget(PotencyComponent component, PotencyRounding rounding = PotencyRounding.Exact)
    {
        var perHit = RequireDirect(component).Value * (component.Falloff?.RemainingRatio ?? 1m);
        return (rounding == PotencyRounding.FloorPerTarget ? decimal.Floor(perHit) : perHit) * component.Hits;
    }

    /// <summary>対象数 <paramref name="targets"/> のときの合計。</summary>
    /// <param name="hitsMultipleTargets">範囲効果か。false なら、対象が増えても主対象の分だけ。</param>
    public static decimal Total(
        PotencyComponent component, int targets, bool hitsMultipleTargets, PotencyRounding rounding = PotencyRounding.Exact)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(targets, 1);
        var main = MainTarget(component);
        return hitsMultipleTargets ? main + (AdditionalTarget(component, rounding) * (targets - 1)) : main;
    }

    private static PotencyComponent RequireDirect(PotencyComponent component) =>
        component.Kind is PotencyKind.Damage or PotencyKind.Heal
            ? component
            : throw new ArgumentException($"{component.Kind} は対象数の計算に使えない", nameof(component));
}
