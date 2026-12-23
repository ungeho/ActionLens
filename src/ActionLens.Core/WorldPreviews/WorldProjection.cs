// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.WorldPreviews;

/// <summary>ワールド座標から画面の座標への変換と、カメラの後ろ・画面の外の切り取り。</summary>
/// <remarks>
/// 頂点ごとに変換するだけでは、図形の一部がカメラの後ろにあると、裏返った位置に線が伸びる。
/// 割り算の前の座標(クリップ空間)で図形を切ってから変換する。
/// </remarks>
/// <param name="matrix">ビュー行列と射影行列の積(行ベクトル)。</param>
/// <param name="origin">ゲーム画面の左上。</param>
/// <param name="size">ゲーム画面の大きさ。</param>
public readonly struct WorldProjection(Matrix4x4 matrix, Vector2 origin, Vector2 size)
{
    /// <summary>これより手前(m)は描かない。0 に近いと座標が極端に大きくなる。</summary>
    public const float Near = 0.1f;

    // 画面の外へ、画面の大きさの 1/8 だけ余分に描く。切り口の輪郭が画面に出ないようにする。
    private const float Margin = 1.25f;
    private const int PlaneCount = 5;

    /// <summary>頂点が n 個の凸多角形を切ったときの、頂点の最大数との差。</summary>
    public const int ExtraVertices = PlaneCount;

    public Vector2 Origin { get; } = origin;

    public Vector2 Size { get; } = size;

    /// <summary>行列と画面の大きさが使える値か。読み込み中などの 0 や非数を弾く。</summary>
    public bool IsUsable
    {
        get
        {
            var sum = 0f;
            for (var row = 0; row < 4; row++)
            {
                for (var column = 0; column < 4; column++)
                {
                    sum += MathF.Abs(matrix[row, column]);
                }
            }

            return float.IsFinite(sum) && sum > 0 && matrix.GetDeterminant() != 0 && Size.X >= 1 && Size.Y >= 1 && float.IsFinite(Size.X + Size.Y + Origin.X + Origin.Y);
        }
    }

    public Vector4 ToClip(Vector3 world) => Vector4.Transform(new Vector4(world, 1), matrix);

    /// <summary>カメラの前にあれば、画面の座標にする。画面の外の座標にもなる。</summary>
    public bool TryProject(Vector3 world, out Vector2 screen)
    {
        var clip = ToClip(world);
        if (!(clip.W >= Near))
        {
            screen = default;
            return false;
        }

        screen = ToScreen(clip);
        return true;
    }

    public bool Contains(Vector2 screen) =>
        screen.X >= Origin.X && screen.Y >= Origin.Y && screen.X <= Origin.X + Size.X && screen.Y <= Origin.Y + Size.Y;

    public Vector2 ToScreen(Vector4 clip) =>
        Origin + new Vector2(0.5f * Size.X * ((clip.X / clip.W) + 1), 0.5f * Size.Y * (1 - (clip.Y / clip.W)));

    /// <summary>線分のうち、描ける部分。なければ false。</summary>
    public static bool ClipLine(ref Vector4 a, ref Vector4 b, out bool startCut, out bool endCut)
    {
        float from = 0, to = 1;
        startCut = endCut = false;
        for (var plane = 0; plane < PlaneCount; plane++)
        {
            float da = Distance(a, plane), db = Distance(b, plane);
            if (!(da >= 0) && !(db >= 0))
            {
                return false;
            }

            if (da < 0)
            {
                from = MathF.Max(from, da / (da - db));
                startCut = true;
            }
            else if (db < 0)
            {
                to = MathF.Min(to, da / (da - db));
                endCut = true;
            }
        }

        if (from >= to)
        {
            return false;
        }

        var (start, end) = (a, b);
        a = startCut ? Vector4.Lerp(start, end, from) : start;
        b = endCut ? Vector4.Lerp(start, end, to) : end;
        return true;
    }

    /// <summary>凸多角形のうち、描ける部分。</summary>
    /// <param name="polygon">先頭の <paramref name="count"/> 個が頂点。<paramref name="scratch"/> と入れ替わることがある。</param>
    /// <returns>残った頂点の数。0 なら描かない。</returns>
    public static int ClipPolygon(ref Span<Vector4> polygon, ref Span<Vector4> scratch, int count)
    {
        for (var plane = 0; plane < PlaneCount && count > 0; plane++)
        {
            var written = 0;
            for (var i = 0; i < count; i++)
            {
                Vector4 a = polygon[i], b = polygon[i + 1 == count ? 0 : i + 1];
                float da = Distance(a, plane), db = Distance(b, plane);
                if (da >= 0)
                {
                    scratch[written++] = a;
                }

                if (da >= 0 != db >= 0)
                {
                    // 隣り合う図形が同じ辺を逆向きに切っても、同じ点になるようにする。
                    scratch[written++] = da >= 0 ? Vector4.Lerp(a, b, da / (da - db)) : Vector4.Lerp(b, a, db / (db - da));
                }
            }

            var swap = polygon;
            polygon = scratch;
            scratch = swap;
            count = written >= 3 ? written : 0;
        }

        return count;
    }

    private static float Distance(Vector4 clip, int plane) => plane switch
    {
        0 => clip.W - Near,
        1 => (clip.W * Margin) - clip.X,
        2 => (clip.W * Margin) + clip.X,
        3 => (clip.W * Margin) - clip.Y,
        _ => (clip.W * Margin) + clip.Y,
    };
}
