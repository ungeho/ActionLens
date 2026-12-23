// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.WorldPreviews;

namespace WorldRenderReport;

public enum SceneKind
{
    Flat,
    Slope,
    Stairs,
    Wall,
    Character,
    Ledge,
}

public readonly record struct SceneTriangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Color)
{
    public Vector3 Normal => Vector3.Normalize(Vector3.Cross(B - A, C - A));
}

/// <summary>検証用の地形。ゲームの地形ではない。座標はワールド。</summary>
public sealed class SceneModel
{
    private readonly List<SceneTriangle> triangles = [];

    /// <summary>自分の位置と向き。エリアの端のような、大きな座標にする。</summary>
    public static readonly WorldPose Pose = new(new(812.3f, 41.7f, -655.1f), 0.7f);

    public IReadOnlyList<SceneTriangle> Triangles => triangles;

    public static SceneModel Create(SceneKind kind)
    {
        SceneModel scene = new();
        Vector3 ground = new(0.36f, 0.42f, 0.30f), stone = new(0.55f, 0.53f, 0.50f), body = new(0.62f, 0.45f, 0.38f);
        switch (kind)
        {
            case SceneKind.Slope:
                // 正面へ約22度で上がる坂。
                scene.Quad((-40, -16, -40), (40, -16, -40), (40, 16, 40), (-40, 16, 40), ground);
                break;

            case SceneKind.Stairs:
                scene.Quad((-40, 0, -40), (40, 0, -40), (40, 0, 2), (-40, 0, 2), ground);
                for (var i = 0; i < 20; i++)
                {
                    float y = i * 0.25f, z = 2 + (i * 0.5f);
                    scene.Quad((-40, y, z), (40, y, z), (40, y + 0.25f, z), (-40, y + 0.25f, z), stone * 0.7f);
                    scene.Quad((-40, y + 0.25f, z), (40, y + 0.25f, z), (40, y + 0.25f, z + 0.5f), (-40, y + 0.25f, z + 0.5f), stone);
                }

                break;

            case SceneKind.Wall:
                scene.Flat(ground);
                scene.Box(new(-6, 0, 3), new(-1, 4, 3.6f), stone);
                break;

            case SceneKind.Character:
                scene.Flat(ground);
                foreach (var at in new[] { Vector3.Zero, new(2.5f, 0, 3), new(-3, 0, -2) })
                {
                    scene.Box(at + new Vector3(-0.25f, 0, -0.2f), at + new Vector3(0.25f, 1.45f, 0.2f), body);
                    scene.Box(at + new Vector3(-0.14f, 1.45f, -0.14f), at + new Vector3(0.14f, 1.75f, 0.14f), body * 1.3f);
                }

                break;

            case SceneKind.Ledge:
                // 正面は 12m 下の別の階。
                scene.Quad((-40, 0, -40), (40, 0, -40), (40, 0, 3), (-40, 0, 3), ground);
                scene.Quad((-40, -12, 3), (40, -12, 3), (40, 0, 3), (-40, 0, 3), stone * 0.7f);
                scene.Quad((-40, -12, 3), (40, -12, 3), (40, -12, 60), (-40, -12, 60), ground * 0.8f);
                break;

            default:
                scene.Flat(ground);
                break;
        }

        return scene;
    }

    /// <summary>最も手前の面。GPU とは別に求めた正解として使う。</summary>
    public (Vector3 Point, Vector3 Normal)? Cast(Vector3 origin, Vector3 direction)
    {
        var best = float.MaxValue;
        Vector3 normal = default;
        foreach (var t in triangles)
        {
            Vector3 e1 = t.B - t.A, e2 = t.C - t.A, p = Vector3.Cross(direction, e2);
            var determinant = Vector3.Dot(e1, p);
            if (MathF.Abs(determinant) < 1e-9f)
            {
                continue;
            }

            var s = origin - t.A;
            var u = Vector3.Dot(s, p) / determinant;
            var q = Vector3.Cross(s, e1);
            var v = Vector3.Dot(direction, q) / determinant;
            var distance = Vector3.Dot(e2, q) / determinant;
            if (u >= 0 && v >= 0 && u + v <= 1 && distance > 0.01f && distance < best)
            {
                best = distance;
                normal = t.Normal;
            }
        }

        return best < float.MaxValue ? (origin + (direction * best), Vector3.Dot(normal, direction) > 0 ? -normal : normal) : null;
    }

    private void Flat(Vector3 color) => Quad((-60, 0, -60), (60, 0, -60), (60, 0, 60), (-60, 0, 60), color);

    private void Box(Vector3 min, Vector3 max, Vector3 color)
    {
        Quad((min.X, min.Y, min.Z), (max.X, min.Y, min.Z), (max.X, max.Y, min.Z), (min.X, max.Y, min.Z), color * 0.8f);
        Quad((min.X, min.Y, max.Z), (max.X, min.Y, max.Z), (max.X, max.Y, max.Z), (min.X, max.Y, max.Z), color * 0.8f);
        Quad((min.X, min.Y, min.Z), (min.X, min.Y, max.Z), (min.X, max.Y, max.Z), (min.X, max.Y, min.Z), color * 0.65f);
        Quad((max.X, min.Y, min.Z), (max.X, min.Y, max.Z), (max.X, max.Y, max.Z), (max.X, max.Y, min.Z), color * 0.65f);
        Quad((min.X, max.Y, min.Z), (max.X, max.Y, min.Z), (max.X, max.Y, max.Z), (min.X, max.Y, max.Z), color);
    }

    // x は右、y は上、z は正面(自分から見た向き)。
    private void Quad((float, float, float) a, (float, float, float) b, (float, float, float) c, (float, float, float) d, Vector3 color)
    {
        triangles.Add(new(At(a), At(b), At(c), color));
        triangles.Add(new(At(a), At(c), At(d), color));
    }

    private static Vector3 At((float X, float Y, float Z) p) => Pose.ToWorld(new(p.X, p.Z)) + new Vector3(0, p.Y, 0);
}

/// <summary>ゲームに近い、逆 Z・無限遠のカメラ。</summary>
public sealed record SceneCamera(Vector3 Eye, Vector3 Target, int Width, int Height, float FieldOfView = 0.78f)
{
    private const float Near = 0.1f;

    /// <summary>自分の後ろ上から見る。</summary>
    public static SceneCamera Behind(int width, int height, float distance = 12, float up = 8, float yaw = 0)
    {
        var pose = SceneModel.Pose;
        var heading = pose.Rotation + yaw;
        return new(pose.Position + new Vector3(-MathF.Sin(heading) * distance, up, -MathF.Cos(heading) * distance), pose.Position + new Vector3(0, 0.5f, 0), width, height);
    }

    public Matrix4x4 Matrix
    {
        get
        {
            var y = 1 / MathF.Tan(FieldOfView / 2);
            Matrix4x4 projection = new(y * Height / Width, 0, 0, 0, 0, y, 0, 0, 0, 0, 0, -1, 0, 0, Near, 0);
            return Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitY) * projection;
        }
    }

    /// <summary>ピクセルを通る光線。行列の逆算を使わず、カメラの向きから直接求める。</summary>
    public Vector3 Ray(float x, float y)
    {
        var forward = Vector3.Normalize(Target - Eye);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var up = Vector3.Cross(right, forward);
        var half = MathF.Tan(FieldOfView / 2);
        return Vector3.Normalize(forward + (right * (((x / Width * 2) - 1) * half * Width / Height)) + (up * ((1 - (y / Height * 2)) * half)));
    }
}
