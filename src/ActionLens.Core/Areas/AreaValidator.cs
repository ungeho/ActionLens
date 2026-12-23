// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Areas;

/// <summary>寸法の妥当性と、形状との矛盾を調べる。</summary>
public static class AreaValidator
{
    /// <summary>寸法の上限(m)。これを超える値は入力ミスとみなす。</summary>
    public const float MaxDistance = 100f;

    private static readonly AreaField[] Dimensions =
    [
        AreaField.Radius, AreaField.Length, AreaField.Width, AreaField.ConeAngle, AreaField.InnerRadius, AreaField.OuterRadius,
    ];

    /// <summary>単独の値の範囲を調べる。問題がなければ null。</summary>
    public static string? ValidateDimension(AreaField field, float value)
    {
        if (!float.IsFinite(value) || value <= 0)
        {
            return $"{field} は正の数でなければならない: {value}";
        }

        var max = field == AreaField.ConeAngle ? 360f : MaxDistance;
        return value > max ? $"{field} が上限 {max} を超えている: {value}" : null;
    }

    /// <summary>効果範囲全体を調べ、問題点を返す。値が不明なことは問題としない。</summary>
    public static IReadOnlyList<string> Validate(AreaEffect effect)
    {
        var errors = new List<string>();
        var allowed = AreaEffect.RequiredDimensions(effect.Shape);
        foreach (var field in Dimensions)
        {
            if (effect.GetDimension(field) is not { } value)
            {
                continue;
            }

            if (ValidateDimension(field, value) is { } error)
            {
                errors.Add(error);
            }

            if (!allowed.Contains(field))
            {
                errors.Add($"{effect.Shape} に {field} は指定できない");
            }
        }

        if (effect is { InnerRadius: { } inner, OuterRadius: { } outer } && inner >= outer)
        {
            errors.Add($"内側半径 {inner} が外側半径 {outer} 以上になっている");
        }

        if (effect.Note != AreaNote.None && effect.Shape != AreaShape.Special)
        {
            errors.Add($"{effect.Shape} に Note は指定できない");
        }

        return errors;
    }
}
