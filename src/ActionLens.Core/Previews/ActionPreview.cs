// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Ranges;

namespace ActionLens.Core.Previews;

/// <summary>範囲の図が、どこまで実寸か。</summary>
public enum PreviewAccuracy
{
    /// <summary>寸法がすべて分かり、根拠もある。</summary>
    ToScale,

    /// <summary>寸法はすべてあるが、形状・発生位置・寸法のどれかが未検証(外部資料の全幅など)。</summary>
    Unverified,

    /// <summary>必要な寸法の一部が不明。その部分は仮の形で、実際の判定ではない。</summary>
    Partial,

    /// <summary>寸法のない単体。</summary>
    SingleTarget,

    /// <summary>形状か発生位置が分からない、または範囲を持たない。描かない。</summary>
    NotDrawn,
}

/// <summary>範囲の起点。</summary>
public enum PreviewAnchor
{
    None,
    Self,
    Target,
    Ground,
    Object,
    LinkedAlly,
}

/// <summary>仮想の対象などの位置。実際の対象や設置物は参照しない。自分は常に原点で、正面を向く。</summary>
/// <param name="Target">対象、または地面の指定位置。</param>
/// <param name="Object">ペットや、以前に置いた設置物。</param>
/// <param name="LinkedAlly">特定の効果を付与した味方。</param>
public sealed record PreviewScene(GroundPoint Target, GroundPoint Object, GroundPoint LinkedAlly)
{
    /// <summary>射程の中で、図が見やすい標準の位置。</summary>
    public static PreviewScene Default(float? range) =>
        new(new(0, range is > 0 and { } r ? MathF.Min(r, 10) : 10), new(-6, 5), new(7, 5));

    public GroundPoint At(PreviewAnchor anchor) => anchor switch
    {
        PreviewAnchor.Target or PreviewAnchor.Ground => Target,
        PreviewAnchor.Object => Object,
        PreviewAnchor.LinkedAlly => LinkedAlly,
        _ => GroundPoint.Origin,
    };

    public PreviewScene With(PreviewAnchor anchor, GroundPoint at) => anchor switch
    {
        PreviewAnchor.Target or PreviewAnchor.Ground => this with { Target = at },
        PreviewAnchor.Object => this with { Object = at },
        PreviewAnchor.LinkedAlly => this with { LinkedAlly = at },
        _ => this,
    };
}

/// <summary>射程。現在の装備や状態は使わず、Action シートの値と、ジョブの主武器の標準の値で決める。</summary>
/// <param name="Meters">0 なら、対象や位置を離して指定しない。null なら不明。</param>
public sealed record PreviewRange(float? Meters, RangeBasis Basis)
{
    // 弓術士、吟遊詩人、機工士、踊り子。ほかのジョブの主武器は 3m(docs/射程の解決.md)。
    private static readonly uint[] RangedWeaponJobs = [5, 23, 31, 38];

    public static PreviewRange Of(RawActionData raw, uint classJobId) => raw.Range switch
    {
        ActionRangeResolver.MainHandRange => new(RangedWeaponJobs.Contains(classJobId) ? 25 : 3, RangeBasis.MainHandWeapon),
        >= 0 => new(raw.Range, RangeBasis.SheetValue),
        _ => new(null, RangeBasis.Unknown),
    };
}

/// <summary>1つの範囲。</summary>
/// <param name="Area">解析結果。寸法、出典、不明・未検証の項目は、ここだけが持つ。</param>
/// <param name="Effect">この範囲の効果。</param>
/// <param name="Shape">仮想の位置に置いた形。描かないなら null。</param>
/// <param name="IsHeadingAssumed">向きの根拠がなく、対象の方向と仮定した(ペットの範囲など)。</param>
public sealed record PreviewRegion(
    AreaEffect Area, RangeEffect? Effect, GroundShape? Shape, PreviewAnchor Anchor, PreviewAccuracy Accuracy, bool IsHeadingAssumed);

/// <summary>アクション1件の、縮尺のある範囲。描画方法に依存しない。</summary>
/// <param name="Anchors">図に出す位置(自分を除く)。</param>
/// <param name="TargetsEnemy">仮想の対象が敵か。違えば味方。</param>
public sealed record ActionPreview(
    ActionAreaInfo Area, ActionEffects? Effects, PreviewRange Range, PreviewScene Scene, IReadOnlyList<PreviewRegion> Regions,
    IReadOnlyList<PreviewAnchor> Anchors, bool TargetsEnemy)
{
    /// <summary>自分から仮想の対象までの、中心どうしの距離。</summary>
    public float TargetDistance => GroundPoint.Origin.DistanceTo(Scene.Target);

    /// <summary>対象や位置を指定する技で、仮想の対象が射程の外にある。ヒットボックスは含めない。</summary>
    public bool IsOutOfRange => Range.Meters is > 0 and { } range && UsesTarget && TargetDistance > range + 0.001f;

    public bool UsesTarget => Anchors.Any(a => a is PreviewAnchor.Target or PreviewAnchor.Ground);
}

/// <summary>範囲の解析結果(<see cref="AreaResolver"/>)を、仮想の位置に置く。寸法を補ったり、推測したりしない。</summary>
public static class ActionPreviewBuilder
{
    /// <param name="scene">null なら標準の位置。</param>
    public static ActionPreview Build(ActionAreaInfo area, ActionEffects? effects, PreviewRange range, PreviewScene? scene = null)
    {
        scene ??= PreviewScene.Default(range.Meters);
        var regions = area.Effects.Select(e => Region(e, effects?.Find(e.Key), area.Raw, scene)).ToList();

        var anchors = regions.Select(r => r.Anchor).ToList();
        if (area.Raw.TargetArea && area.Raw.Range != 0)
        {
            anchors.Add(PreviewAnchor.Ground);
        }
        else if (area.Raw.Range != 0)
        {
            anchors.Add(PreviewAnchor.Target);
        }

        return new(
            area, effects, range, scene, regions,
            anchors.Where(a => a is not (PreviewAnchor.None or PreviewAnchor.Self)).Distinct().Order().ToList(),
            area.Raw.CanTargetHostile);
    }

    private static PreviewRegion Region(AreaEffect area, RangeEffect? effect, RawActionData raw, PreviewScene scene)
    {
        var anchor = area.Origin switch
        {
            EffectOrigin.Self or EffectOrigin.SelfPlaced or EffectOrigin.SelfFront or EffectOrigin.SelfBack or EffectOrigin.SelfTowardTarget => PreviewAnchor.Self,
            EffectOrigin.Target => PreviewAnchor.Target,
            EffectOrigin.Ground => PreviewAnchor.Ground,

            // 地面を指定して置く設置物は、指定した位置が基準になる(リタージー・オブ・ベル)。
            EffectOrigin.PetOrObject => raw.TargetArea ? PreviewAnchor.Ground : PreviewAnchor.Object,
            EffectOrigin.LinkedAlly => PreviewAnchor.LinkedAlly,
            _ => PreviewAnchor.None,
        };
        if (area.Shape == AreaShape.SingleTarget && anchor != PreviewAnchor.None)
        {
            return new(area, effect, null, anchor, PreviewAccuracy.SingleTarget, false);
        }

        var at = scene.At(anchor);
        float? heading = area.Origin switch
        {
            EffectOrigin.SelfTowardTarget or EffectOrigin.PetOrObject => at.HeadingTo(scene.Target) ?? 0,
            EffectOrigin.SelfFront => 0,
            EffectOrigin.SelfBack => MathF.PI,
            _ => null,
        };
        GroundShape? shape = anchor == PreviewAnchor.None ? null : (area.Shape, heading) switch
        {
            (AreaShape.Circle, _) => new GroundCircle(at, area.Radius),
            (AreaShape.Donut, _) => new GroundRing(at, area.InnerRadius, area.OuterRadius),
            (AreaShape.Cone, { } h) => new GroundSector(at, h, area.Radius, area.ConeAngle),
            (AreaShape.Rectangle, { } h) => new GroundStrip(at, h, area.Length, area.Width),
            _ => null,
        };
        var accuracy = shape == null ? PreviewAccuracy.NotDrawn
            : area.MissingFields.Count > 0 ? PreviewAccuracy.Partial
            : area.UnverifiedFields.Count > 0 ? PreviewAccuracy.Unverified
            : PreviewAccuracy.ToScale;
        return new(
            area, effect, shape, shape == null ? PreviewAnchor.None : anchor, accuracy,
            shape is GroundSector or GroundStrip && area.Origin == EffectOrigin.PetOrObject);
    }
}
