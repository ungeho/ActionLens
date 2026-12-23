// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Settings;

/// <summary>
/// 設定画面の文字色を、利用者のテーマ(ImGui の配色)から決める。補足説明は本文より控えめにしつつ、
/// 背景とのコントラスト比を一定以上に保つ。無効な項目の色(TextDisabled)とは別の色にして、区別できるようにする。
/// </summary>
public static class ReadableColors
{
    /// <summary>補足説明の、背景とのコントラスト比の下限(WCAG の AAA 相当の 7:1)。</summary>
    public const float HelpContrast = 7f;

    /// <summary>補足説明を本文の色からどれだけ背景へ寄せるか(0 で本文と同じ)。</summary>
    private const float HelpDim = 0.28f;

    /// <summary>
    /// 補足説明の色。本文の色を少し背景へ寄せ、コントラスト比が下限を下回るなら本文の色へ戻す(本文の色が下限に届かないなら本文の色)。
    /// </summary>
    public static Vector4 Help(Vector4 text, Vector4 background)
    {
        for (var dim = HelpDim; dim > 0.001f; dim -= 0.02f)
        {
            var color = Mix(text, background, dim);
            if (Contrast(color, background) >= HelpContrast)
            {
                return color;
            }
        }

        return text with { W = 1 };
    }

    /// <summary>押せる文字にマウスを合わせたときの色。明るい青と暗い青のうち、背景と区別しやすい方。</summary>
    public static Vector4 Link(Vector4 background)
    {
        Vector4 light = new(0.45f, 0.80f, 1, 1), dark = new(0, 0.30f, 0.62f, 1);
        return Contrast(light, background) >= Contrast(dark, background) ? light : dark;
    }

    /// <summary>WCAG 2 のコントラスト比(1〜21)。不透明として計算する。</summary>
    public static float Contrast(Vector4 a, Vector4 b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (MathF.Max(la, lb) + 0.05f) / (MathF.Min(la, lb) + 0.05f);
    }

    /// <summary>WCAG 2 の相対輝度。</summary>
    public static float Luminance(Vector4 c)
    {
        static float Channel(float v) => v <= 0.03928f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        return (0.2126f * Channel(Math.Clamp(c.X, 0, 1))) + (0.7152f * Channel(Math.Clamp(c.Y, 0, 1))) + (0.0722f * Channel(Math.Clamp(c.Z, 0, 1)));
    }

    /// <summary>半透明の色を、背景の上に重ねたときの色にする。</summary>
    public static Vector4 Over(Vector4 color, Vector4 background) =>
        new(Lerp(background.X, color.X, color.W), Lerp(background.Y, color.Y, color.W), Lerp(background.Z, color.Z, color.W), 1);

    private static Vector4 Mix(Vector4 from, Vector4 to, float t) =>
        new(Lerp(from.X, to.X, t), Lerp(from.Y, to.Y, t), Lerp(from.Z, to.Z, t), 1);

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
