// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Previews;

namespace ActionLens.Core.WorldPreviews;

/// <summary>自分の、ワールド上の位置と向き。<see cref="GroundPoint"/>(自分が原点)との変換を行う。</summary>
/// <remarks>
/// ワールドの座標は、+X が東、+Y が上、+Z が南。向きは 0 が +Z で、+X の方向へ増える(移動スキルの計測で、移動の方向と一致した)。
/// 正面が南のとき、右は西(-X)になる。<see cref="GroundPoint.Y"/> は正面への距離で、ワールドの高さではない。
/// </remarks>
/// <param name="Rotation">ラジアン。</param>
public readonly record struct WorldPose(Vector3 Position, float Rotation)
{
    public bool IsValid => float.IsFinite(Position.X) && float.IsFinite(Position.Y) && float.IsFinite(Position.Z) && float.IsFinite(Rotation);

    /// <summary>高さは、常に自分の足元と同じにする。地形の高さは調べない。</summary>
    public Vector3 ToWorld(GroundPoint p)
    {
        var (sin, cos) = MathF.SinCos(Rotation);
        return new(Position.X - (cos * p.X) + (sin * p.Y), Position.Y, Position.Z + (sin * p.X) + (cos * p.Y));
    }

    /// <summary>水平の位置だけを使う。</summary>
    public GroundPoint ToGround(Vector3 world)
    {
        var (sin, cos) = MathF.SinCos(Rotation);
        float x = world.X - Position.X, z = world.Z - Position.Z;
        return new((sin * z) - (cos * x), (sin * x) + (cos * z));
    }
}

/// <summary>ワールドに固定した、仮想の対象・設置物・味方の位置。</summary>
public readonly record struct WorldPins(Vector3 Target, Vector3 Object, Vector3 LinkedAlly)
{
    public static WorldPins From(PreviewScene scene, WorldPose pose) =>
        new(pose.ToWorld(scene.Target), pose.ToWorld(scene.Object), pose.ToWorld(scene.LinkedAlly));

    /// <summary>今の自分から見た位置。</summary>
    public PreviewScene ToScene(WorldPose pose) => new(pose.ToGround(Target), pose.ToGround(Object), pose.ToGround(LinkedAlly));
}
