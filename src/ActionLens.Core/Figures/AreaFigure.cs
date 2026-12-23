// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Figures;

/// <summary>図形の種類。発生位置の違いも区別する。</summary>
public enum FigureKind
{
    SingleSelf,
    SingleTarget,
    SelfCircle,
    PlacedCircle,
    TargetCircle,
    GroundCircle,
    ObjectCircle,
    Rectangle,
    Cone,
    Donut,

    /// <summary>1つのアクションが複数の効果範囲を持つ。</summary>
    Multiple,

    // ここから下は記号で、範囲は表さない。

    /// <summary>後のアクションを通じて効果が出る、準備のアクション。</summary>
    FollowUp,

    MoveForward,
    MoveBackward,

    /// <summary>対象から離れる。</summary>
    MoveAway,
    MoveToTarget,

    /// <summary>地面を指定して移動する。</summary>
    MoveToGround,

    /// <summary>自分の設置物へ戻る。</summary>
    MoveReturn,

    /// <summary>味方を引き寄せる。</summary>
    PullAlly,

    EnmityUp,
    EnmityTransfer,
    EnmityGenerationUp,
    EnmityGenerationRelease,

    /// <summary>ほとんどの攻撃を受けない。</summary>
    Invulnerability,

    /// <summary>HP が 1 未満にならない。</summary>
    DeathPrevention,

    /// <summary>ノックバック、行動妨害、詠唱中断を受けない。ダメージは減らない。</summary>
    Resistance,
    MpSupport,
}

/// <summary>位置を示す印。色だけに頼らないよう、種類ごとに形も変える。</summary>
public enum MarkerKind
{
    /// <summary>自分。緑の丸。</summary>
    Self,

    /// <summary>敵対象。赤のひし形。</summary>
    Enemy,

    /// <summary>味方。黄緑の四角。</summary>
    Ally,

    /// <summary>地面指定位置、設置位置。白い十字。</summary>
    Ground,

    /// <summary>ペットや設置物。三角。</summary>
    Object,
}

/// <summary>印が示すもの。</summary>
public enum MarkerRole
{
    /// <summary>自分、対象、設置物などの位置。</summary>
    Position,

    /// <summary>範囲の効果が及ぶ相手。小さく描く。数や位置は、実際の対象とは関係ない。</summary>
    Recipient,
}

public enum StrokeKind
{
    /// <summary>効果範囲の輪郭。</summary>
    Outline,

    /// <summary>自分から対象への補助線。</summary>
    Guide,

    /// <summary>自分の正面の向き。</summary>
    Facing,

    /// <summary>自分や味方の動き。</summary>
    Motion,

    /// <summary>敵視の増減。上向きは増加、下向きは減少。</summary>
    Enmity,

    /// <summary>効果の解除を示す打ち消しの線。</summary>
    Cancel,

    /// <summary>小さな記号の線。分類の色で描く。範囲の輪郭ではない。</summary>
    Symbol,

    /// <summary>条件を満たしたとき、または後で出る効果の記号を囲む、小さな円。範囲の輪郭ではない。</summary>
    Trigger,

    /// <summary>記号の中の文字。</summary>
    Letter,
}

/// <summary>図形の要素。座標は 0〜100 の正方形で、上が自分の正面。</summary>
public abstract record FigureElement;

/// <summary>塗り。凸多角形で、画面上の時計回り。</summary>
/// <param name="Category">この範囲の効果の分類。色を決める。</param>
public sealed record FigureFill(IReadOnlyList<Vector2> Points, EffectCategory Category = EffectCategory.Unknown) : FigureElement;

/// <summary>小さな記号の、不透明な塗り。範囲の塗りとは別に扱う。凸多角形で、画面上の時計回り。</summary>
public sealed record FigureSolid(IReadOnlyList<Vector2> Points, EffectCategory Category) : FigureElement;

/// <summary>ドーナツの塗り。<paramref name="Points"/> を中心線とする、幅 <paramref name="Width"/> の閉じた帯。</summary>
public sealed record FigureBand(IReadOnlyList<Vector2> Points, float Width, EffectCategory Category = EffectCategory.Unknown) : FigureElement;

/// <param name="Dashed">輪郭では、寸法が不明または未検証の部分を示す。</param>
/// <param name="Category">輪郭では、この範囲の効果の分類の1つ。補助線と向きでは使わない。</param>
/// <param name="Width">太さ。0 なら標準の太さ。効果が複数ある範囲では、色の違う輪郭をすき間なく重ねるために指定する。</param>
/// <param name="DashScale">破線の間隔の倍率。重ねた輪郭の切れ目をそろえる。</param>
public sealed record FigureStroke(
    StrokeKind Kind,
    IReadOnlyList<Vector2> Points,
    bool Closed,
    bool Dashed,
    EffectCategory Category = EffectCategory.Unknown,
    float Width = 0,
    float DashScale = 1) : FigureElement;

public sealed record FigureMarker(MarkerKind Kind, Vector2 Position, MarkerRole Role = MarkerRole.Position) : FigureElement;

/// <summary>
/// 効果範囲の模式図、または範囲を持たないアクションの記号。縮尺や角度は表さない。
/// 描画方法にも Tooltip にも依存しないので、設定画面などでも使える。
/// </summary>
public sealed record AreaFigure(FigureKind Kind, IReadOnlyList<FigureElement> Elements)
{
    /// <summary>図形の座標系の一辺。</summary>
    public const float Extent = 100f;
}
