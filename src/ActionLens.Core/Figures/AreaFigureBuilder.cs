// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Figures;

/// <summary>B-2 の範囲モデルから模式図を作る。</summary>
/// <remarks>
/// 大きさ、縦横比、扇形の開き角は、どのアクションでも同じ記号として描く。
/// 寸法が不明または未検証の部分は、輪郭を破線にする。
/// 1つの範囲に複数の分類の効果があれば、色の違う輪郭を、すき間なく全周に重ねる。
/// 離れた同心円は、半径の違う別の範囲を表す。
/// 形状や発生位置が分からないとき、または正しく描けない組み合わせのときは、図形を作らない。
/// </remarks>
public static class AreaFigureBuilder
{
    private const int CircleSegments = 48;
    private const float CircleRadius = 40f;
    private const float OffsetCircleRadius = 33f;
    private const float PairCircleRadius = 29f;
    private const float SingleRadius = 15f;
    private const float InnerCircleRatio = 0.6f;

    // 重ねる輪郭の、1本の太さと合計の上限。
    private const float BandWidth = 5f;
    private const float MaxBandsWidth = 15f;

    // 扇形の記号の、中心線から片側の角度。実際の開き角ではない。
    private const float ConeSymbolHalfAngle = 38f;

    private static readonly Vector2 Center = new(50, 50);

    /// <summary>図形を作れなければ null。</summary>
    /// <param name="area">範囲の解析結果。</param>
    /// <param name="actionEffects">範囲ごとの効果。なければ、すべて効果不明の色にする。</param>
    public static AreaFigure? Build(ActionAreaInfo area, ActionEffects? actionEffects = null)
    {
        RangeEffect? Effects(AreaEffect e) => actionEffects?.Find(e.Key);

        var effects = area.Effects;
        if (actionEffects != null && effects is [{ Shape: AreaShape.SingleTarget or AreaShape.Special }]
            && SymbolFigureBuilder.Build(area, actionEffects) is { } symbol)
        {
            return symbol;
        }

        if (effects.Any(e => e.Shape is AreaShape.Unknown or AreaShape.Special || e.Origin == EffectOrigin.Unknown))
        {
            return null;
        }

        var badges = SymbolFigureBuilder.Supplements(actionEffects);
        var ranges = effects.Where(e => e.Shape != AreaShape.SingleTarget).ToList();
        if (ranges.Count == 0)
        {
            return effects.Count == 1 ? Single(effects[0], area.Raw, Effects, actionEffects?.Movement, badges) : null;
        }

        var directional = ranges.Where(e => e.Shape is AreaShape.Rectangle or AreaShape.Cone).ToList();
        var round = ranges.Except(directional).ToList();
        return directional.Count switch
        {
            0 => Round(round, effects.FirstOrDefault(e => e is { Shape: AreaShape.SingleTarget, Origin: EffectOrigin.Self }), area.Raw, Effects, actionEffects?.Movement, badges),
            1 => Directional(directional[0], round, Effects, badges),
            _ => null,
        };
    }

    private static AreaFigure? Single(
        AreaEffect effect, RawActionData raw, Func<AreaEffect, RangeEffect?> find, MovementEffect? movement, IReadOnlyList<Badge> badges)
    {
        var dashed = IsUncertain(effect, AreaField.Shape, AreaField.Origin);

        // 輪郭を重ねる分だけ広げ、中央の印と重ならないようにする。
        var count = Colors(find(effect)).Count;
        var radius = SingleRadius + ((count - 1) * StrokeWidth(count));
        switch (effect.Origin)
        {
            case EffectOrigin.Self:
                return new(FigureKind.SingleSelf,
                [
                    .. Disc(Center, radius, dashed, find(effect)),
                    .. SymbolFigureBuilder.SelfMarks(find(effect), Center, radius),
                    .. SymbolFigureBuilder.HealingMark(find(effect))?.Draw(new(82, 19), 15) ?? [],
                    .. Place(badges, [new(83, 83), new(17, 83)], new(0, -1)),
                    new FigureMarker(MarkerKind.Self, Center),
                ]);

            case EffectOrigin.Target:
                // 攻撃の後に下がるものは自分の後ろに、元の位置に戻るものは対象との間に、矢印を置く場所を空ける。
                var backward = movement?.Kind == MovementKind.Backward;
                var returns = movement?.Kind == MovementKind.ReturnAfterAttack;
                Vector2 self = new(50, backward ? 62 : returns ? 91 : 85), target = new(50, backward || returns ? 22 : 30);
                var edge = target + new Vector2(0, radius);
                return new(FigureKind.SingleTarget,
                [
                    .. Disc(target, radius, dashed, find(effect)),
                    .. backward ? [Guide(self, edge), .. SymbolFigureBuilder.Arrow(self + new Vector2(0, 10), new(50, 94))]
                        : Approach(self, edge + new Vector2(0, 5), self, edge, movement),
                    new FigureMarker(TargetMarker(raw), target),
                    new FigureMarker(MarkerKind.Self, self),
                    .. SymbolFigureBuilder.MpBadge(find(effect)),
                    .. SymbolFigureBuilder.HealingMark(find(effect))?.Draw(new(83, 52), 15) ?? [],

                    // 付随効果は、対象ではなく自分の脇に置く。HP の回復とバリアは左、MP は右。
                    .. Place(badges, badges is [{ Glyph: Glyph.Mp }, ..] ? [new(83, 84)] : [new(17, 80), new(83, 84)], new(0, -1)),
                ]);

            default:
                return null;
        }
    }

    private static AreaFigure? Round(
        List<AreaEffect> effects, AreaEffect? selfOnly, RawActionData raw, Func<AreaEffect, RangeEffect?> find,
        MovementEffect? movement, IReadOnlyList<Badge> badges)
    {
        var origins = effects.Select(e => e.Origin).Distinct().ToList();

        // 自分と、離れた味方の2か所で発生する(癒やしのワルツ)。
        if (effects.Count == 2 && origins.Contains(EffectOrigin.Self) && origins.Contains(EffectOrigin.LinkedAlly)
            && effects.All(e => e.Shape == AreaShape.Circle))
        {
            Vector2 self = new(33, 67), ally = new(67, 33);
            var own = effects.Single(e => e.Origin == EffectOrigin.Self);
            var linked = effects.Single(e => e.Origin == EffectOrigin.LinkedAlly);
            return new(FigureKind.Multiple,
            [
                .. Disc(self, PairCircleRadius, IsUncertainCircle(own), find(own)),
                .. Disc(ally, PairCircleRadius, IsUncertainCircle(linked), find(linked)),
                .. SymbolFigureBuilder.HealingMark(find(own))?.Draw(self - new Vector2(0, 17), 10.5f) ?? [],
                .. SymbolFigureBuilder.HealingMark(find(linked))?.Draw(ally - new Vector2(0, 17), 10.5f) ?? [],
                .. Recipient(find(own), MarkerKind.Self, self + new Vector2(0, 17)),
                .. Recipient(find(linked), MarkerKind.Ally, ally + new Vector2(0, 17)),
                new FigureMarker(MarkerKind.Self, self),
                new FigureMarker(MarkerKind.Ally, ally),
            ]);
        }

        if (origins.Count != 1)
        {
            return null;
        }

        var atSelf = origins[0] is EffectOrigin.Self or EffectOrigin.SelfPlaced;
        var atTarget = origins[0] is EffectOrigin.Target or EffectOrigin.Ground or EffectOrigin.LinkedAlly;
        var atObject = origins[0] is EffectOrigin.PetOrObject;

        // 設置物でも、地面を指定して置くものは、地面指定として描く(リタージー・オブ・ベル)。
        var placedOnGround = origins[0] == EffectOrigin.Ground || (atObject && raw.TargetArea);
        if (!atSelf && !atTarget && !atObject)
        {
            return null;
        }

        var offset = atTarget || placedOnGround;

        // 地面の十字と回復の十字が重ならないよう、設置型では、回復とバリアの記号を範囲の外の左上に置く。
        // 囲みのある記号も、範囲の円と紛れるので外に置く(アルケインクレスト)。寄せて小さくした同心円では、
        // 円と円の間が狭くて読める大きさにならないので、外側の範囲の記号を外に置く(スタープリズム)。
        var placed = placedOnGround || origins[0] == EffectOrigin.SelfPlaced;
        var outer = offset && effects.DistinctBy(e => e.Radius).Count() > 1 ? effects.MaxBy(e => e.Radius) : null;
        var corner = effects.Where(e => placed || e == outer || SymbolFigureBuilder.HealingMark(find(e))?.Ringed == true)
            .Select(e => SymbolFigureBuilder.HealingMark(find(e))).FirstOrDefault(m => m != null);
        Badge? Inside(AreaEffect effect) => SymbolFigureBuilder.HealingMark(find(effect)) is { } mark && mark != corner ? mark : null;

        // 自分だけへのバリアは、自分の印を盾で囲んで示す(アルケインクレスト)。
        var shielded = atSelf && selfOnly != null && SymbolFigureBuilder.HealingMark(find(selfOnly)) is { Glyph: Glyph.Barrier, Ringed: false };

        // 周囲とは別の、自分だけへのほかの回復とバリアは、円の中に空きがないので付随効果と並べる。
        if (!shielded && atSelf && selfOnly != null && SymbolFigureBuilder.HealingMark(find(selfOnly)) is { } selfMark)
        {
            badges = [selfMark with { Recipient = MarkerKind.Self }, .. badges.Take(1)];
        }

        // 付随効果は範囲の外の下側に置く。自分中心の円は、重ならないように寄せて小さくする。
        var (center, radius) = (offset, corner != null, badges.Count) switch
        {
            (true, _, _) => (new Vector2(62, 38), OffsetCircleRadius),
            (_, false, 0) => (Center, CircleRadius),
            (_, true, 0) => (new Vector2(57, 57), 36f),
            (_, false, 1) => (new Vector2(43, 43), 36f),
            (_, false, _) => (new Vector2(50, 38), 33f),
            _ => (Center, 30f),
        };

        MarkerKind? centerKind = placedOnGround ? null : origins[0] switch
        {
            EffectOrigin.Target => TargetMarker(raw),
            EffectOrigin.LinkedAlly => MarkerKind.Ally,
            EffectOrigin.PetOrObject => MarkerKind.Object,
            _ => MarkerKind.Self,
        };

        // 相手を示す印は、中央の印とも補助線とも重ならない、斜め上の左右に置く。回復とバリアの記号が上にあれば、斜め下にする。
        IEnumerable<FigureElement> At(AreaEffect effect, float distance) =>
            Recipients(find(effect), centerKind, center, new Vector2(distance, Inside(effect) != null ? distance : -distance) * 0.707f);

        // 回復とバリアの記号は、中央の印の真上で、内側と外側の輪郭の間に置く。
        IEnumerable<FigureElement> Healing(AreaEffect effect, float inside, float outside)
        {
            var (near, far) = (MathF.Max(inside, 6), outside - 2);
            return Inside(effect)?.Draw(center - new Vector2(0, (near + far) / 2), (far - near) / 2) ?? [];
        }

        List<FigureElement> elements = [];
        if (effects is [{ Shape: AreaShape.Donut } donut])
        {
            elements.AddRange(Ring(center, radius * 0.42f, radius, IsUncertain(donut, AreaField.InnerRadius), IsUncertain(donut, AreaField.OuterRadius), find(donut)));
            elements.AddRange(At(donut, radius * 0.71f));
            elements.AddRange(Healing(donut, radius * 0.42f, radius));
        }
        else if (effects.All(e => e.Shape == AreaShape.Circle))
        {
            // 半径が違う範囲は同心円にする。大小の順だけを表し、比率は表さない。
            var circles = effects.DistinctBy(e => e.Radius).OrderByDescending(e => e.Radius ?? float.MaxValue).ToList();
            if (circles.Count > 2)
            {
                return null;
            }

            // 周囲への効果とは別に、自分だけへの効果がある(テンパランスなど)。単体と同じ大きさの円で示す。
            var showSelf = circles.Count == 1 && atSelf && selfOnly != null && find(selfOnly) is { Effects.Count: > 0 };
            var inner = circles.Count == 2 ? radius * InnerCircleRatio : showSelf ? SingleRadius : 0;
            elements.AddRange(Disc(center, radius, IsUncertainCircle(circles[0]), find(circles[0])));
            elements.AddRange(At(circles[0], shielded ? radius * 0.76f : inner > 0 ? (inner + radius) / 2 : radius * 0.56f));
            elements.AddRange(Healing(circles[0], inner, radius));
            if (circles.Count == 2)
            {
                elements.AddRange(Disc(center, inner, IsUncertainCircle(circles[1]), find(circles[1])));

                // 内側の円は狭いので、相手の印は1つにし、記号を読める大きさにする。
                elements.AddRange(Healing(circles[1], 0, inner));
                elements.AddRange(Recipient(find(circles[1]), centerKind, center + new Vector2(0, inner * (Inside(circles[1]) != null ? 0.62f : -0.62f))));
            }
            else if (shielded)
            {
                elements.AddRange(SymbolFigureBuilder.SelfShield(center + new Vector2(0, 1), 18));
            }
            else if (showSelf)
            {
                elements.AddRange(Disc(center, inner, IsUncertain(selfOnly!, AreaField.Shape, AreaField.Origin), find(selfOnly!)));
            }
        }
        else
        {
            return null;
        }

        if (offset)
        {
            Vector2 self = new(14, 86);
            elements.AddRange(Approach(self, Vector2.Lerp(self, center, 0.76f), self, center, movement));
            elements.Add(new FigureMarker(MarkerKind.Self, self));
        }

        elements.AddRange(corner?.Draw(new(17, 17), 15) ?? []);
        Vector2[] slots = badges.Count == 1 ? [new(84, 84)] : offset ? [new(48, 85), new(84, 84)] : [new(17, 83), new(83, 83)];
        elements.AddRange(Place(badges, slots, new(-1, 0)));

        if (placed)
        {
            elements.Add(new FigureMarker(MarkerKind.Ground, center));
        }

        if (effects.Any(e => find(e)?.Effects.Any(x => x.Kind == EffectKind.EnmityUp) == true))
        {
            elements.AddRange(SymbolFigureBuilder.Chevrons(center + new Vector2(0, 24), 11, up: true));
        }

        if (centerKind is { } position)
        {
            elements.Add(new FigureMarker(position, center));
        }

        var kind = effects.Count > 1 ? FigureKind.Multiple
            : effects[0].Shape == AreaShape.Donut ? FigureKind.Donut
            : placedOnGround ? FigureKind.GroundCircle
            : origins[0] switch
            {
                EffectOrigin.Self => FigureKind.SelfCircle,
                EffectOrigin.SelfPlaced => FigureKind.PlacedCircle,
                EffectOrigin.PetOrObject => FigureKind.ObjectCircle,
                _ => FigureKind.TargetCircle,
            };
        return new(kind, elements);
    }

    private static AreaFigure? Directional(AreaEffect effect, List<AreaEffect> around, Func<AreaEffect, RangeEffect?> find, IReadOnlyList<Badge> badges)
    {
        // 一緒に描けるのは、自分を中心とする円1つだけ(プネウマ)。
        var hasCircle = around.Count > 0;
        if (hasCircle && (around is not [{ Shape: AreaShape.Circle, Origin: EffectOrigin.Self }] || effect.Origin == EffectOrigin.PetOrObject))
        {
            return null;
        }

        if (effect.Origin is not (EffectOrigin.SelfTowardTarget or EffectOrigin.SelfFront or EffectOrigin.SelfBack or EffectOrigin.PetOrObject))
        {
            return null;
        }

        var back = effect.Origin == EffectOrigin.SelfBack;
        var origin = new Vector2(50, back ? 32 : hasCircle ? 64 : 86);
        var reach = back ? 60f : hasCircle ? 56f : 74f;
        var forward = back ? 1f : -1f;

        // 扇形に3つ以上の分類の輪郭を重ねると、破線が混ざって読めない。輪郭は主な分類だけにし、どの分類かは中の記号で示す(臭い息)。
        var glyphs = effect.Shape == AreaShape.Cone && effect.Origin != EffectOrigin.SelfTowardTarget && Colors(find(effect)).Count > 2
            ? SymbolFigureBuilder.CategoryGlyphs(find(effect)) : [];

        List<FigureElement> elements = [];
        if (hasCircle)
        {
            elements.AddRange(Disc(origin, 30, IsUncertainCircle(around[0]), find(around[0])));

            // 前方の範囲と重ならない、斜め下に置く。
            elements.AddRange(Recipient(find(around[0]), MarkerKind.Self, origin + new Vector2(13, 14)));
            elements.AddRange(SymbolFigureBuilder.HealingMark(find(around[0]))?.Draw(origin + new Vector2(-10, 15), 10) ?? []);
        }

        elements.AddRange(effect.Shape == AreaShape.Rectangle
            ? Rectangle(origin, reach, forward, effect, find(effect))
            : Cone(origin, reach, forward, effect, glyphs.Count > 0 ? Colors(find(effect)).Take(1).ToList() : Colors(find(effect))));
        foreach (var (glyph, i) in glyphs.Select((g, i) => (g, i)))
        {
            elements.AddRange(FigureGlyphs.Build(glyph, origin + new Vector2((i - ((glyphs.Count - 1) / 2f)) * 21, forward * reach * 0.75f), 9.5f));
        }

        var mark = SymbolFigureBuilder.HealingMark(find(effect));
        elements.AddRange(mark?.Draw(new(83, 84), 14) ?? []);

        // 後方の範囲と、円を伴う範囲(プネウマ)では、空いている上側に置く。
        var edge = back || hasCircle ? 16 : 84;
        elements.AddRange(Place(badges, mark == null ? [new(84, edge), new(16, edge)] : [new(16, edge)], new(0, edge < 50 ? 1 : -1)));

        var spread = effect.Shape == AreaShape.Rectangle ? 7f : 14f;
        elements.AddRange(Recipients(
            find(effect),
            effect.Origin == EffectOrigin.SelfTowardTarget ? MarkerKind.Enemy : null,
            origin + new Vector2(0, forward * reach * (glyphs.Count > 0 ? 0.44f : 0.62f)),
            new Vector2(glyphs.Count > 0 ? 9 : spread, 0)));

        if (effect.Origin == EffectOrigin.SelfTowardTarget)
        {
            var target = origin + new Vector2(0, -reach * 0.68f);
            elements.Add(Guide(origin, target));
            elements.Add(new FigureMarker(MarkerKind.Enemy, target));
        }
        else if (back)
        {
            // 後方の範囲だけは、どちらが正面かを矢印で示す。
            elements.Add(new FigureStroke(StrokeKind.Facing, [origin, new(50, 8)], Closed: false, Dashed: false));
            elements.Add(new FigureStroke(StrokeKind.Facing, [new(42, 17), new(50, 8), new(58, 17)], Closed: false, Dashed: false));
        }

        elements.Add(new FigureMarker(effect.Origin == EffectOrigin.PetOrObject ? MarkerKind.Object : MarkerKind.Self, origin));
        return new(hasCircle ? FigureKind.Multiple : effect.Shape == AreaShape.Cone ? FigureKind.Cone : FigureKind.Rectangle, elements);
    }

    /// <param name="recipientOffset">相手の印を、記号のどちら側に添えるか。</param>
    private static IEnumerable<FigureElement> Place(IReadOnlyList<Badge> badges, Vector2[] slots, Vector2 recipientOffset) =>
        badges.Zip(slots).SelectMany(x => x.First.Draw(x.Second, 14, recipientOffset));

    private static MarkerKind TargetMarker(RawActionData raw) => raw.CanTargetHostile ? MarkerKind.Enemy : MarkerKind.Ally;

    /// <summary>自分から対象への線。攻撃と一緒に動くものは、動きの矢印にする。矢印は攻撃の範囲とは別の要素で、射程も示さない。</summary>
    private static IEnumerable<FigureElement> Approach(Vector2 from, Vector2 arrowEnd, Vector2 guideFrom, Vector2 guideTo, MovementEffect? movement)
    {
        var start = from + (Vector2.Normalize(arrowEnd - from) * 10);
        return movement?.Kind switch
        {
            MovementKind.ToTarget => SymbolFigureBuilder.Arrow(start, arrowEnd),
            MovementKind.ReturnAfterAttack => SymbolFigureBuilder.Arrow(start, arrowEnd, bothEnds: true),

            // 前方に動くとだけ書かれ、どこで止まるか分からないので、対象まで届かせない。
            MovementKind.Forward => [Guide(guideFrom, guideTo), .. SymbolFigureBuilder.Arrow(start, Vector2.Lerp(from, arrowEnd, 0.68f))],
            _ => [Guide(guideFrom, guideTo)],
        };
    }

    private static FigureStroke Guide(Vector2 from, Vector2 to) => new(StrokeKind.Guide, [from, to], Closed: false, Dashed: true);

    private static IReadOnlyList<EffectCategory> Colors(RangeEffect? effect) => effect?.Categories ?? [EffectCategory.Unknown];

    private static float StrokeWidth(int count) => MathF.Min(BandWidth, MaxBandsWidth / count);

    /// <summary>分類ごとの輪郭を、外側から順に、すき間なく並べる。1つだけなら標準の太さにする。</summary>
    /// <param name="outline">内側への距離、分類、太さから輪郭を作る。</param>
    private static IEnumerable<FigureElement> Bands(
        IReadOnlyList<EffectCategory> colors, Func<float, EffectCategory, float, FigureElement> outline)
    {
        var width = StrokeWidth(colors.Count);
        for (var i = 0; i < colors.Count; i++)
        {
            yield return outline(i * width, colors[i], colors.Count > 1 ? width : 0);
        }
    }

    /// <summary>範囲の効果が及ぶ相手の印。同じ印が既に位置を示していれば省く。</summary>
    /// <param name="offset">中心から右の印までの距離。左の印は左右対称に置く。</param>
    private static IEnumerable<FigureElement> Recipients(RangeEffect? effect, MarkerKind? shown, Vector2 center, Vector2 offset)
    {
        List<MarkerKind> kinds = [];
        if (effect?.Affects(EffectRecipient.Enemy) == true && shown != MarkerKind.Enemy)
        {
            kinds.Add(MarkerKind.Enemy);
        }

        if (effect != null && (effect.Affects(EffectRecipient.Ally) || effect.Affects(EffectRecipient.SpecificAlly)) && shown != MarkerKind.Ally)
        {
            kinds.Add(MarkerKind.Ally);
        }

        // 1種類なら左右とも同じ印、2種類なら左を敵、右を味方にする。
        return kinds.Count == 0
            ? []
            : [
                new FigureMarker(kinds[0], center + new Vector2(-offset.X, offset.Y), MarkerRole.Recipient),
                new FigureMarker(kinds[^1], center + offset, MarkerRole.Recipient),
            ];
    }

    /// <summary>効果が及ぶ相手の印を1つだけ置く。複数の範囲がある図形で、記号の場所を空けるために使う。相手が2種類なら左右に並べる。</summary>
    private static IEnumerable<FigureElement> Recipient(RangeEffect? effect, MarkerKind? shown, Vector2 at)
    {
        var marks = Recipients(effect, shown, at, new Vector2(8, 0)).OfType<FigureMarker>().ToList();
        return marks.Select(m => m.Kind).Distinct().Count() == 1 ? [marks[0] with { Position = at }] : marks;
    }

    private static IEnumerable<FigureElement> Disc(Vector2 center, float radius, bool dashed, RangeEffect? effect) =>
    [
        new FigureFill(CirclePoints(center, radius), Colors(effect)[0]),
        .. CircleOutline(center, radius, 1, dashed, effect),
    ];

    /// <param name="inward">輪郭を重ねる向き。1 なら中心へ、-1 なら外へ。</param>
    /// <param name="dashed">範囲そのものが不明または未検証。そうでなくても、半径を確かめられていない効果の色は破線にする。</param>
    private static IEnumerable<FigureElement> CircleOutline(Vector2 center, float radius, float inward, bool dashed, RangeEffect? effect) =>
        Bands(Colors(effect), (inset, color, width) =>
        {
            var r = radius - (inward * inset);
            return new FigureStroke(StrokeKind.Outline, CirclePoints(center, r), Closed: true, dashed || effect?.IsRadiusUnverified(color) == true, color, width, r / radius);
        });

    private static IEnumerable<FigureElement> Ring(
        Vector2 center, float inner, float outer, bool innerDashed, bool outerDashed, RangeEffect? effect) =>
    [
        new FigureBand(CirclePoints(center, (inner + outer) / 2), outer - inner, Colors(effect)[0]),
        .. CircleOutline(center, outer, 1, outerDashed, effect),
        .. CircleOutline(center, inner, -1, innerDashed, effect),
    ];

    private static IEnumerable<FigureElement> Rectangle(
        Vector2 origin, float length, float forward, AreaEffect effect, RangeEffect? rangeEffect)
    {
        const float half = 17f;

        // 近い左、近い右、遠い右、遠い左。
        Vector2[] Corners(float inset)
        {
            var near = origin.Y + (forward * inset);
            var far = origin.Y + (forward * (length - inset));
            var h = half - inset;
            return [new(origin.X - h, near), new(origin.X + h, near), new(origin.X + h, far), new(origin.X - h, far)];
        }

        var colors = Colors(rangeEffect);
        var outer = Corners(0);
        List<FigureElement> elements = [new FigureFill(forward < 0 ? [outer[3], outer[2], outer[1], outer[0]] : outer, colors[0])];

        // 幅が確かでないときは両脇を、長さが確かでないときは先端を破線にする。
        var shape = IsUncertain(effect, AreaField.Shape, AreaField.Origin);
        var width = shape || IsUncertain(effect, AreaField.Width);
        var far = shape || IsUncertain(effect, AreaField.Length);
        foreach (var (from, to, dashed) in new[] { (0, 3, width), (1, 2, width), (3, 2, far), (0, 1, shape) })
        {
            elements.AddRange(Bands(colors, (inset, color, thickness) =>
            {
                var corners = Corners(inset);
                return Outline(color, dashed, thickness, Vector2.Distance(outer[from], outer[to]), corners[from], corners[to]);
            }));
        }

        return elements;
    }

    private static IEnumerable<FigureElement> Cone(
        Vector2 origin, float radius, float forward, AreaEffect effect, IReadOnlyList<EffectCategory> colors)
    {
        const int segments = 16;
        const float halfAngle = ConeSymbolHalfAngle * MathF.PI / 180;

        // 両脇と弧から同じ距離だけ内側にある扇形。頂点は前へ動き、弧の開きは狭くなる。
        (Vector2 Apex, Vector2[] Arc) Inset(float inset)
        {
            var angle = halfAngle - MathF.Asin(inset / (radius - inset));
            var arc = new Vector2[segments + 1];
            for (var i = 0; i <= segments; i++)
            {
                var (sin, cos) = MathF.SinCos(-angle + (2 * angle * i / segments));

                // 前方なら左から右、後方なら右から左に進み、どちらも画面上の時計回りになる。
                arc[i] = origin + (new Vector2(-forward * sin, forward * cos) * (radius - inset));
            }

            return (origin + new Vector2(0, forward * inset / MathF.Sin(halfAngle)), arc);
        }

        var (apex, outerArc) = Inset(0);
        List<FigureElement> elements = [new FigureFill([apex, .. outerArc], colors[0])];

        // 開き角が確かでないときは両脇を、半径が確かでないときは弧を破線にする。
        var shape = IsUncertain(effect, AreaField.Shape, AreaField.Origin);
        var sides = shape || IsUncertain(effect, AreaField.ConeAngle);
        elements.AddRange(Bands(colors, (inset, color, width) => Outline(color, sides, width, radius, Inset(inset).Apex, Inset(inset).Arc[0])));
        elements.AddRange(Bands(colors, (inset, color, width) => Outline(color, sides, width, radius, Inset(inset).Apex, Inset(inset).Arc[^1])));
        elements.AddRange(Bands(colors, (inset, color, width) =>
            Outline(color, shape || IsUncertain(effect, AreaField.Radius), width, Length(outerArc), Inset(inset).Arc)));
        return elements;
    }

    /// <param name="outerLength">最も外側の輪郭の長さ。破線の切れ目をそろえるために使う。</param>
    private static FigureStroke Outline(EffectCategory category, bool dashed, float width, float outerLength, params Vector2[] points) =>
        new(StrokeKind.Outline, points, Closed: false, dashed, category, width, Length(points) / outerLength);

    private static float Length(Vector2[] points)
    {
        var length = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            length += Vector2.Distance(points[i - 1], points[i]);
        }

        return length;
    }

    private static Vector2[] CirclePoints(Vector2 center, float radius)
    {
        var points = new Vector2[CircleSegments];
        for (var i = 0; i < CircleSegments; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / CircleSegments);
            points[i] = center + (new Vector2(cos, sin) * radius);
        }

        return points;
    }

    private static bool IsUncertainCircle(AreaEffect effect) =>
        IsUncertain(effect, AreaField.Shape, AreaField.Origin, AreaField.Radius);

    private static bool IsUncertain(AreaEffect effect, params AreaField[] fields) =>
        fields.Any(f => effect.MissingFields.Contains(f) || effect.UnverifiedFields.Contains(f));
}
