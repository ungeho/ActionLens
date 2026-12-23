// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Areas;

/// <summary>Action シートの値だけから、形状・発生位置・寸法を判別する。</summary>
/// <remarks>
/// <para>根拠は docs/B-2_範囲形状と寸法のTooltip表示.md の第3章にまとめている。</para>
/// <para>
/// 全戦闘ジョブの実データと説明文で裏付けが取れた組み合わせだけを分類する。
/// それ以外(資料でしか意味が分からない CastType など)は、推測せず <see cref="AreaShape.Unknown"/> にする。
/// </para>
/// </remarks>
public static class AreaClassifier
{
    private static readonly FieldSource FromData = new(VerificationStatus.GameData, "Action", false);
    private static readonly FieldSource WidthSource = new(VerificationStatus.ExternalSource, "Action.XAxisModifier (full width: BossMod)", false);

    public static AreaEffect Classify(RawActionData raw) => raw.CastType switch
    {
        1 => ClassifySingle(raw),
        2 => WithRadius(AreaShape.Circle, CircleOrigin(raw), raw),
        3 => WithRadius(AreaShape.Cone, DirectionalOrigin(raw), raw),
        4 => ClassifyRectangle(raw),
        7 => ClassifyPlaced(raw),
        10 => ClassifyDonut(raw),
        _ => Create(AreaShape.Unknown, EffectOrigin.Unknown),
    };

    private static AreaEffect ClassifySingle(RawActionData raw)
    {
        // CastType 1 なのに EffectRange を持つものは、実際には範囲効果(例: フレイムスロアー 7418)。
        // どの形状かはデータから分からない。
        if (raw.EffectRange != 0 || raw.TargetArea)
        {
            return Create(AreaShape.Unknown, EffectOrigin.Unknown);
        }

        var origin = raw.Range != 0 ? EffectOrigin.Target
            : raw.CanTargetSelf ? EffectOrigin.Self
            : EffectOrigin.Unknown;
        return Create(AreaShape.SingleTarget, origin);
    }

    private static EffectOrigin CircleOrigin(RawActionData raw) => raw switch
    {
        { TargetArea: true, Range: 0 } => EffectOrigin.SelfPlaced,
        { TargetArea: true } => EffectOrigin.Ground,
        { Range: 0 } => EffectOrigin.Self,
        _ => EffectOrigin.Target,
    };

    private static EffectOrigin DirectionalOrigin(RawActionData raw) =>
        raw.TargetArea ? EffectOrigin.Unknown
        : raw.Range == 0 ? EffectOrigin.SelfFront
        : EffectOrigin.SelfTowardTarget;

    private static AreaEffect ClassifyRectangle(RawActionData raw)
    {
        var effect = Create(AreaShape.Rectangle, DirectionalOrigin(raw));
        var sources = new Dictionary<AreaField, FieldSource>(effect.Sources);
        if (raw.EffectRange > 0)
        {
            sources[AreaField.Length] = FromData;
        }

        if (raw.XAxisModifier > 0)
        {
            sources[AreaField.Width] = WidthSource;
        }

        return effect with
        {
            Length = Positive(raw.EffectRange),
            Width = Positive(raw.XAxisModifier),
            Sources = sources,
        };
    }

    private static AreaEffect ClassifyPlaced(RawActionData raw)
    {
        // 地面を指定しない CastType 7 は、後方の扇(パッセージ・オブ・アームズ)や円(インプロビゼーション)が混在する。
        if (!raw.TargetArea)
        {
            return Create(AreaShape.Unknown, EffectOrigin.Unknown);
        }

        // EffectRange 0〜1 は移動先や設置位置の指定であり、効果範囲の半径ではない
        // (縮地 2262、ルーム 11401、リタージー・オブ・ベル 25862)。
        return raw.EffectRange <= 1
            ? Create(AreaShape.Special, CircleOrigin(raw))
            : WithRadius(AreaShape.Circle, CircleOrigin(raw), raw);
    }

    private static AreaEffect ClassifyDonut(RawActionData raw)
    {
        var effect = Create(AreaShape.Donut, CircleOrigin(raw));
        return raw.EffectRange == 0 ? effect : effect with
        {
            // 内側半径はゲームデータにないので、不明のまま残す。
            OuterRadius = raw.EffectRange,
            Sources = new Dictionary<AreaField, FieldSource>(effect.Sources) { [AreaField.OuterRadius] = FromData },
        };
    }

    private static AreaEffect WithRadius(AreaShape shape, EffectOrigin origin, RawActionData raw)
    {
        var effect = Create(shape, origin);
        return raw.EffectRange == 0 ? effect : effect with
        {
            Radius = raw.EffectRange,
            Sources = new Dictionary<AreaField, FieldSource>(effect.Sources) { [AreaField.Radius] = FromData },
        };
    }

    private static AreaEffect Create(AreaShape shape, EffectOrigin origin)
    {
        var sources = new Dictionary<AreaField, FieldSource>();
        if (shape != AreaShape.Unknown)
        {
            sources[AreaField.Shape] = FromData;
        }

        if (origin != EffectOrigin.Unknown)
        {
            sources[AreaField.Origin] = FromData;
        }

        return new AreaEffect { Shape = shape, Origin = origin, Sources = sources };
    }

    private static float? Positive(byte value) => value == 0 ? null : value;
}
