// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Figures;

/// <summary>範囲ではなく、移動・敵視・耐性・MP・準備を表す記号の図形を作る。</summary>
/// <remarks>
/// 範囲の図形と紛れないよう、円・長方形・扇形の塗りと、破線の輪郭を使わない。
/// 白い矢印は動き、赤い山形は敵視の増減、分類の色の記号は効果を表す。
/// </remarks>
internal static class SymbolFigureBuilder
{
    private static readonly Vector2 Center = new(50, 50);

    /// <summary>専用の記号で表すアクションでなければ null。範囲を持つアクションには使わない。</summary>
    public static AreaFigure? Build(ActionAreaInfo area, ActionEffects effects)
    {
        if (effects.Ranges is not [var range] || range.Basis == RangeEffectBasis.IntentionallyPlain)
        {
            return null;
        }

        var kinds = range.Effects.Select(e => e.Kind).ToList();
        if (effects.FollowUp is { } followUp)
        {
            return Preparation(followUp, kinds);
        }

        if (effects.Movement is { WithAttack: false } movement)
        {
            return Movement(movement.Kind, area.Raw, kinds);
        }

        if (kinds.Contains(EffectKind.EnmityUp))
        {
            return Provoke();
        }

        if (kinds.Contains(EffectKind.EnmityTransfer))
        {
            return Shirk();
        }

        if (kinds is [EffectKind.EnmityGenerationUp or EffectKind.EnmityGenerationRelease])
        {
            return Stance(kinds[0] == EffectKind.EnmityGenerationRelease);
        }

        if (kinds.Contains(EffectKind.Invulnerability) || kinds.Contains(EffectKind.DeathPrevention))
        {
            return Survival(range);
        }

        // 分類のないもの(固有リソースの獲得など)は、記号の選択に影響させない。
        var known = kinds.Where(k => EffectCategories.Of(k) != EffectCategory.Unknown).ToList();
        if (known.Count == 0 || range.Effects.Any(e => e.Recipient != EffectRecipient.Self))
        {
            return null;
        }

        return known.All(EffectCategories.IsResistance) ? new(FigureKind.Resistance, [.. Resistances(known, Center, 1), Self(Center)])
            : known.All(EffectCategories.IsMpSupport) ? MpSupport(range.Effects.Where(e => EffectCategories.IsMpSupport(e.Kind)).All(e => e.Trigger != EffectTrigger.OnUse))
            : null;
    }

    /// <summary>単体の図形に、記号でしか表せない自分への効果を書き足す(マイティガードなど)。</summary>
    public static IEnumerable<FigureElement> SelfMarks(RangeEffect? effect, Vector2 center, float radius)
    {
        var kinds = effect?.Effects.Select(e => e.Kind).ToList() ?? [];
        foreach (var element in Resistances(kinds, center, radius / 12))
        {
            yield return element;
        }

        if (kinds.Contains(EffectKind.EnmityGenerationUp))
        {
            foreach (var chevron in Chevrons(center - new Vector2(0, radius + 13), 12, up: true))
            {
                yield return chevron;
            }
        }
    }

    /// <summary>HP の回復などと一緒に MP も支援する場合の、しずくの記号(融合)。同じ水色の輪郭だけでは区別できない。</summary>
    public static IEnumerable<FigureElement> MpBadge(RangeEffect? effect) =>
        effect?.Effects.Any(e => EffectCategories.IsMpSupport(e.Kind)) == true ? FigureGlyphs.Build(Glyph.Mp, new(83, 85), 13) : [];

    /// <summary>範囲の中の、HP の回復(十字)、バリア(中が空の盾)、その両方(十字の入った盾)。どれも同じ水色なので、形で区別する。</summary>
    /// <remarks>MP の支援、回復量の上昇、弱体の解除などだけなら、記号を付けない。</remarks>
    public static Badge? HealingMark(RangeEffect? effect) => Marks(effect).FirstOrDefault();

    /// <summary>主な範囲の外に置く、付随効果の記号。HP の回復とバリアが先、MP の支援が後。2つまで。</summary>
    public static IReadOnlyList<Badge> Supplements(ActionEffects? effects)
    {
        if (effects == null)
        {
            return [];
        }

        // 攻撃に付随する効果は自分へ、それ以外は範囲の相手へ及ぶのが基本。違うものにだけ、相手の印を添える。
        var attacks = effects.Ranges.Any(r => r.Affects(EffectRecipient.Enemy));
        var onlySelf = effects.Ranges.All(r => r.Effects.All(e => e.Recipient == EffectRecipient.Self));
        MarkerKind? Shown(EffectRecipient recipient) => recipient switch
        {
            EffectRecipient.Ally or EffectRecipient.SpecificAlly when attacks || onlySelf => MarkerKind.Ally,
            EffectRecipient.Self when !attacks && !onlySelf => MarkerKind.Self,
            _ => null,
        };

        // MP は常に自分のものなので、相手の印は添えない。囲みの中の十字入りの盾は小さすぎて読めないので、十字と盾に分ける(ブルータルシェル)。
        var extra = (effects.Supplements ?? []).GroupBy(e => (
                Mp: EffectCategories.IsMpSupport(e.Kind),
                e.Recipient,
                Ringed: e.Trigger != EffectTrigger.OnUse,
                Separate: e.Trigger != EffectTrigger.OnUse && e.Kind == EffectKind.Barrier))
            .Select(g => new Badge(Glyphs(g.Select(e => e.Kind)).First(), g.Key.Ringed, g.Key.Mp ? null : Shown(g.Key.Recipient)));
        return effects.Ranges.SelectMany(r => Marks(r).Skip(1)).Concat(extra).OrderBy(b => b.Glyph == Glyph.Mp).Take(2).ToList();
    }

    /// <summary>使ったときに出る効果と、条件や時間差のある効果を分ける。両方あれば、使ったときの方が先。</summary>
    private static IEnumerable<Badge> Marks(RangeEffect? effect)
    {
        var sustain = (effect?.Effects ?? []).Where(e => EffectCategories.IsHpRecovery(e.Kind) || e.Kind == EffectKind.Barrier).ToList();
        foreach (var group in sustain.GroupBy(e => e.Trigger != EffectTrigger.OnUse).OrderBy(g => g.Key))
        {
            var kinds = group.Select(e => e.Kind).ToList();

            // 一方の相手にだけ条件がある同じ回復(原初の猛り)は、条件のない方で示す。
            if (!group.Key || sustain.All(e => e.Trigger != EffectTrigger.OnUse || !kinds.Contains(e.Kind)))
            {
                yield return new(Glyphs(kinds).First(), group.Key, null);
            }
        }
    }

    /// <summary>敵視の上昇。自分の印の脇に置く。範囲のある図形(フロッグレッグ)でも使う。</summary>
    public static IEnumerable<FigureElement> Chevrons(Vector2 center, float halfWidth, bool up)
    {
        var height = halfWidth * 0.75f * (up ? -1 : 1);
        for (var i = 0; i < 2; i++)
        {
            var y = center.Y + ((i - 0.5f) * halfWidth * 1.15f);
            yield return new FigureStroke(
                StrokeKind.Enmity,
                [new(center.X - halfWidth, y - (height / 2)), new(center.X, y + (height / 2)), new(center.X + halfWidth, y - (height / 2))],
                Closed: false, Dashed: false);
        }
    }

    /// <summary>動きの矢印。攻撃の図形でも、補助線の代わりに使う。</summary>
    public static IEnumerable<FigureElement> Arrow(Vector2 from, Vector2 to, bool bothEnds = false)
    {
        yield return Line(StrokeKind.Motion, from, to);
        yield return Head(from, to);
        if (bothEnds)
        {
            yield return Head(to, from);
        }
    }

    private static FigureStroke Head(Vector2 from, Vector2 to)
    {
        var back = Vector2.Normalize(from - to) * 11;
        var side = new Vector2(-back.Y, back.X) * 0.85f;
        return Line(StrokeKind.Motion, to + back + side, to, to + back - side);
    }

    private static AreaFigure Movement(MovementKind kind, RawActionData raw, List<EffectKind> kinds)
    {
        var (figure, elements) = Elements();
        return new(figure, [.. elements, .. Badges(kinds)]);

        (FigureKind Kind, IEnumerable<FigureElement> Elements) Elements()
        {
            switch (kind)
            {
                case MovementKind.Forward:
                    return (FigureKind.MoveForward, [.. Arrow(new(50, 68), new(50, 14)), Self(new(50, 82))]);

                case MovementKind.Backward:
                    // 上の小さな山形は、自分の正面。
                    return (FigureKind.MoveBackward,
                    [
                        Line(StrokeKind.Facing, new(42, 14), new(50, 7), new(58, 14)),
                        .. Arrow(new(50, 40), new(50, 92)), Self(new(50, 27)),
                    ]);

                case MovementKind.AwayFromTarget:
                    return (FigureKind.MoveAway,
                    [
                        Guide(new(50, 16), new(50, 44)), .. Arrow(new(50, 56), new(50, 92)),
                        Target(MarkerKind.Enemy, new(50, 16)), Self(new(50, 44)),
                    ]);

                case MovementKind.ToTarget:
                    return (FigureKind.MoveToTarget, [.. Arrow(new(50, 70), new(50, 38)), .. Targets(raw, new(50, 20)), Self(new(50, 84))]);

                case MovementKind.PullAlly:
                    return (FigureKind.PullAlly, [.. Arrow(new(50, 30), new(50, 68)), Target(MarkerKind.Ally, new(50, 16)), Self(new(50, 84))]);

                case MovementKind.ToPlacedObject:
                    return (FigureKind.MoveReturn, [.. Arc(), Target(MarkerKind.Object, new(78, 76)), Self(new(22, 76))]);

                default:
                    return (FigureKind.MoveToGround, [.. Arrow(new(28, 72), new(60, 40)), Target(MarkerKind.Ground, new(75, 25)), Self(new(19, 81))]);
            }
        }
    }

    /// <summary>設置物へ戻る、弧を描く矢印。まっすぐな移動と区別する。</summary>
    internal static IEnumerable<FigureElement> Arc()
    {
        const int segments = 14;
        var points = new Vector2[segments + 1];
        for (var i = 0; i <= segments; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * i / segments);
            points[i] = new(50 - (28 * cos), 58 - (36 * sin));
        }

        yield return new FigureStroke(StrokeKind.Motion, points, Closed: false, Dashed: false);
        yield return Head(new(78, 30), points[^1]);
    }

    private static IEnumerable<FigureElement> Targets(RawActionData raw, Vector2 at) => (raw.CanTargetHostile, raw.CanTargetParty) switch
    {
        (true, true) => [Target(MarkerKind.Enemy, at - new Vector2(16, 0)), Target(MarkerKind.Ally, at + new Vector2(16, 0))],
        (true, false) => [Target(MarkerKind.Enemy, at)],
        _ => [Target(MarkerKind.Ally, at)],
    };

    private static AreaFigure Provoke() => new(FigureKind.EnmityUp,
    [
        Guide(new(62, 78), new(62, 20)), .. Chevrons(new(26, 62), 15, up: true),
        Target(MarkerKind.Enemy, new(62, 20)), Self(new(62, 78)),
    ]);

    private static AreaFigure Shirk() => new(FigureKind.EnmityTransfer,
    [
        Guide(new(25, 52), new(50, 16)), Guide(new(75, 52), new(50, 16)),
        .. Chevrons(new(25, 78), 12, up: false), .. Chevrons(new(75, 78), 12, up: true),
        Target(MarkerKind.Enemy, new(50, 16)), Self(new(25, 52)), Target(MarkerKind.Ally, new(75, 52)),
    ]);

    /// <summary>敵視の獲得量。対象の敵がいないので、敵の印は描かない。解除は、下向きではなく打ち消しの線で表す。</summary>
    internal static AreaFigure Stance(bool released) => new(released ? FigureKind.EnmityGenerationRelease : FigureKind.EnmityGenerationUp,
    [
        .. Chevrons(new(50, 38), 22, up: true),
        .. released ? new[] { Line(StrokeKind.Cancel, new(20, 62), new(80, 14)) } : [],
        Self(new(50, 82)),
    ]);

    private static AreaFigure Survival(RangeEffect range)
    {
        var kinds = range.Effects.Select(e => e.Kind).ToList();
        var mark = HealingMark(range);
        var invulnerable = kinds.Contains(EffectKind.Invulnerability);
        return new(invulnerable ? FigureKind.Invulnerability : FigureKind.DeathPrevention,
        [
            .. SurvivalShield(invulnerable),
            .. mark?.Draw(new(86, 86), 12) ?? [],
            .. Badges(kinds.Where(k => EffectCategories.Of(k) != EffectCategory.Mitigation && !EffectCategories.IsSustain(k))),
        ]);
    }

    /// <summary>大きな青い盾。∞ はほとんどの攻撃の無効、1 は HP が 1 未満にならないことを表す。凡例でも使う。</summary>
    internal static IEnumerable<FigureElement> SurvivalShield(bool invulnerable)
    {
        var shield = FigureGlyphs.Shield(new(50, 50), 42);
        yield return new FigureFill(shield, EffectCategory.Mitigation);
        yield return new FigureStroke(StrokeKind.Outline, shield, Closed: true, Dashed: false, EffectCategory.Mitigation, 5);
        if (invulnerable)
        {
            yield return Line(StrokeKind.Letter, Infinity());
        }
        else
        {
            yield return Line(StrokeKind.Letter, new(40, 36), new(51, 27), new(51, 67));
            yield return Line(StrokeKind.Letter, new(39, 67), new(63, 67));
        }
    }

    private static Vector2[] Infinity()
    {
        var points = new Vector2[33];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / (points.Length - 1));
            points[i] = new(50 + (24 * cos), 48 + (26 * sin * cos));
        }

        return points;
    }

    /// <summary>行動や詠唱を妨げられない効果。ダメージの軽減と紛れないよう、盾も円も使わない。</summary>
    internal static IEnumerable<FigureElement> Resistances(List<EffectKind> kinds, Vector2 center, float scale)
    {
        FigureStroke Wall(params Vector2[] points) => new(
            StrokeKind.Outline, points.Select(p => center + (p * scale)).ToArray(), Closed: false, Dashed: false, EffectCategory.Mitigation, 6);

        if (kinds.Contains(EffectKind.KnockbackImmunity))
        {
            // 外から押す矢印を、左右の壁が止める。
            foreach (var side in new[] { -1, 1 })
            {
                yield return Wall(new(20 * side, -16), new(20 * side, 16));
                var x = center.X + (side * ((20 * scale) + 7));
                yield return Line(StrokeKind.Motion, new(x + (side * 9), center.Y - 9), new(x, center.Y), new(x + (side * 9), center.Y + 9));
            }
        }

        if (kinds.Contains(EffectKind.StatusImmunity))
        {
            // 上下から囲む角かっこ。
            foreach (var side in new[] { -1, 1 })
            {
                yield return Wall(new(-11, 12 * side), new(-7, 18 * side), new(7, 18 * side), new(11, 12 * side));
            }
        }

        if (kinds.Contains(EffectKind.CastProtection))
        {
            // 途切れない詠唱バー。
            var top = center.Y + (25 * scale);
            Vector2[] bar = [new(center.X - 26, top), new(center.X + 26, top), new(center.X + 26, top + 11), new(center.X - 26, top + 11)];
            yield return new FigureSolid(bar, EffectCategory.Mitigation);
            yield return new FigureStroke(StrokeKind.Outline, bar, Closed: true, Dashed: false, EffectCategory.Mitigation);
        }
    }

    internal static AreaFigure MpSupport(bool ringed)
    {
        if (ringed)
        {
            return new(FigureKind.MpSupport, [.. new Badge(Glyph.Mp, Ringed: true, Recipient: null).Draw(Center, 26)]);
        }

        var drop = FigureGlyphs.Drop(new(50, 50), 44);
        return new(FigureKind.MpSupport,
        [
            new FigureFill(drop, EffectCategory.Recovery),
            new FigureStroke(StrokeKind.Outline, drop, Closed: true, Dashed: false, EffectCategory.Recovery, 5),
            Line(StrokeKind.Letter, new(30, 73), new(30, 50), new(38, 62), new(46, 50), new(46, 73)),
            Line(StrokeKind.Letter, new(56, 73), new(56, 51), new(67, 51), new(70, 56), new(67, 62), new(56, 62)),
        ]);
    }

    /// <summary>自分の印を下から支える弧と、後に出る効果の記号。後続の範囲は描かない。</summary>
    private static AreaFigure Preparation(FollowUpEffects followUp, List<EffectKind> direct)
    {
        Vector2 self = new(50, 78);
        var resistances = direct.Where(EffectCategories.IsResistance).ToList();
        var glyphs = Glyphs(followUp.Kinds.Concat(direct.Except(resistances)).Concat(followUp.ConditionalKinds)).ToList();

        // 多いときは2段にする。1段目を多くする。
        var rows = glyphs.Count > 3 ? glyphs.Chunk((glyphs.Count + 1) / 2).ToList() : [.. glyphs.Chunk(3)];
        var size = glyphs.Count switch { 1 => 27f, 2 => 22f, 3 => 15f, _ => 14.6f };

        // 自分の周りに耐性の記号を描くときは、記号を上に寄せて、耐性の部分を単独の記号と同じ大きさにする(原初の解放)。
        var raised = resistances.Count > 0 && rows.Count == 1 ? 4f : 0f;
        List<FigureElement> elements = [];
        for (var row = 0; row < rows.Count; row++)
        {
            var y = rows.Count == 1 ? 33f - (raised * 1.75f) : 17f + (row * 31);
            for (var i = 0; i < rows[row].Length; i++)
            {
                elements.AddRange(FigureGlyphs.Build(rows[row][i], new(50 + ((i - ((rows[row].Length - 1) / 2f)) * size * 2.05f), y), size));
            }
        }

        self.Y -= raised / 2;
        elements.AddRange(Resistances(resistances, self, raised > 0 ? 1 : 0.75f));
        if (resistances.Count == 0)
        {
            var arc = new Vector2[13];
            for (var i = 0; i < arc.Length; i++)
            {
                var (sin, cos) = MathF.SinCos((10 + (160f * i / (arc.Length - 1))) * MathF.PI / 180);
                arc[i] = self + (new Vector2(cos, sin) * 17);
            }

            elements.Add(new FigureStroke(StrokeKind.Facing, arc, Closed: false, Dashed: false));
        }

        elements.Add(Self(self));
        return new(FigureKind.FollowUp, elements);
    }

    /// <summary>範囲の効果の分類を、1つずつ記号にする。</summary>
    public static IReadOnlyList<Glyph> CategoryGlyphs(RangeEffect? effect) => Glyphs((effect?.Effects ?? []).Select(e => e.Kind)).ToList();

    /// <summary>自分の印を囲む盾。自分だけへのバリアを、範囲の輪郭と区別して示す。</summary>
    public static IEnumerable<FigureElement> SelfShield(Vector2 center, float size)
    {
        var shield = FigureGlyphs.Shield(center, size);
        yield return new FigureFill(shield, EffectCategory.Recovery);
        yield return new FigureStroke(StrokeKind.Symbol, shield, Closed: true, Dashed: false, EffectCategory.Recovery);
    }

    /// <summary>主となる記号とは別の分類の効果を、隅に小さく示す。</summary>
    private static IEnumerable<FigureElement> Badges(IEnumerable<EffectKind> kinds) =>
        Glyphs(kinds).Take(2).SelectMany((glyph, i) => FigureGlyphs.Build(glyph, new(84, 84 - (i * 30)), 13));

    /// <summary>分類ごとの記号。MP の支援は、HP の回復とは別の記号にする。</summary>
    private static IEnumerable<Glyph> Glyphs(IEnumerable<EffectKind> kinds)
    {
        var all = kinds.ToList();
        var both = all.Contains(EffectKind.Barrier) && all.Any(EffectCategories.IsHpRecovery);
        return all.Select(k => both && (k == EffectKind.Barrier || EffectCategories.IsHpRecovery(k)) ? Glyph.RecoveryAndBarrier
            : k == EffectKind.Barrier ? Glyph.Barrier
            : EffectCategories.IsMpSupport(k) ? Glyph.Mp
            : EffectCategories.Of(k) switch
        {
            EffectCategory.Attack => Glyph.Attack,
            EffectCategory.AttackSupport => Glyph.AttackSupport,
            EffectCategory.Recovery => Glyph.Recovery,
            EffectCategory.Mitigation => Glyph.Mitigation,
            EffectCategory.Disruption => Glyph.Disruption,
            _ => Glyph.None,
        })
        .Where(g => g != Glyph.None).Distinct();
    }

    private static FigureMarker Self(Vector2 at) => new(MarkerKind.Self, at);

    private static FigureMarker Target(MarkerKind kind, Vector2 at) => new(kind, at);

    private static FigureStroke Guide(Vector2 from, Vector2 to) => new(StrokeKind.Guide, [from, to], Closed: false, Dashed: true);

    private static FigureStroke Line(StrokeKind kind, params Vector2[] points) => new(kind, points, Closed: false, Dashed: false);
}

/// <summary>回復などを示す小さな記号1つ。</summary>
/// <param name="Ringed">条件を満たしたとき、または後で出るか。小さな円で囲む。</param>
/// <param name="Recipient">記号に添える相手の印。</param>
internal sealed record Badge(Glyph Glyph, bool Ringed, MarkerKind? Recipient)
{
    /// <param name="radius">囲みの円の半径。囲まない記号も、この中に収まる。</param>
    /// <param name="recipientOffset">相手の印を置く向き。</param>
    public IEnumerable<FigureElement> Draw(Vector2 center, float radius, Vector2 recipientOffset = default)
    {
        // 中が空の盾は、囲みの円と線がくっつかないよう、円を少し広げて間を空ける。
        var hollow = Ringed && Glyph == Glyph.Barrier;
        if (hollow)
        {
            radius += 1.5f;
            center = Vector2.Clamp(center, new(2 + radius), new(98 - radius));
        }

        foreach (var element in FigureGlyphs.Build(Glyph, center, Ringed ? radius * (hollow ? 0.62f : 0.72f) : radius))
        {
            yield return element;
        }

        if (Ringed)
        {
            yield return new FigureStroke(StrokeKind.Trigger, FigureGlyphs.Circle(center, radius), Closed: true, Dashed: false, EffectCategory.Recovery);
        }

        if (Recipient is { } kind)
        {
            yield return new FigureMarker(kind, center + (recipientOffset * (radius + 9)), MarkerRole.Recipient);
        }
    }
}

/// <summary>効果の分類を、色と形の両方で示す小さな記号。</summary>
internal enum Glyph
{
    None,

    /// <summary>稲妻。</summary>
    Attack,

    /// <summary>太い上向きの矢印。</summary>
    AttackSupport,

    /// <summary>十字。</summary>
    Recovery,

    /// <summary>中が空の、水色の盾。塗った青い盾は防御・軽減。</summary>
    Barrier,

    /// <summary>十字の入った、水色の盾。</summary>
    RecoveryAndBarrier,

    /// <summary>しずく。</summary>
    Mp,

    /// <summary>盾。</summary>
    Mitigation,

    /// <summary>ばつ印。</summary>
    Disruption,
}

internal static class FigureGlyphs
{
    public static IEnumerable<FigureElement> Build(Glyph glyph, Vector2 center, float size)
    {
        // 凸多角形に分けて塗る。座標は画面上の時計回り。
        FigureSolid Solid(EffectCategory category, params Vector2[] points) => new(points.Select(p => center + (p * size)).ToArray(), category);

        switch (glyph)
        {
            case Glyph.Attack:
                yield return Solid(EffectCategory.Attack, new(0.3f, -1), new(0.08f, -0.2f), new(-0.02f, 0.16f), new(-0.65f, 0.16f));
                yield return Solid(EffectCategory.Attack, new(-0.3f, 1), new(-0.08f, 0.2f), new(0.02f, -0.16f), new(0.65f, -0.16f));
                break;
            case Glyph.AttackSupport:
                yield return Solid(EffectCategory.AttackSupport, new(0, -0.9f), new(0.85f, 0.05f), new(-0.85f, 0.05f));
                yield return Solid(EffectCategory.AttackSupport, new(-0.34f, 0.05f), new(0.34f, 0.05f), new(0.34f, 0.85f), new(-0.34f, 0.85f));
                break;
            case Glyph.Recovery:
                yield return Solid(EffectCategory.Recovery, new(-0.28f, -0.85f), new(0.28f, -0.85f), new(0.28f, 0.85f), new(-0.28f, 0.85f));
                yield return Solid(EffectCategory.Recovery, new(-0.85f, -0.28f), new(0.85f, -0.28f), new(0.85f, 0.28f), new(-0.85f, 0.28f));
                break;
            case Glyph.Barrier:
            case Glyph.RecoveryAndBarrier:
                yield return new FigureStroke(StrokeKind.Symbol, Shield(center, size), Closed: true, Dashed: false, EffectCategory.Recovery);
                if (glyph == Glyph.RecoveryAndBarrier)
                {
                    foreach (var element in Build(Glyph.Recovery, center - new Vector2(0, size * 0.08f), size * 0.62f))
                    {
                        yield return element;
                    }
                }

                break;
            case Glyph.Mp:
                yield return new FigureSolid(Drop(center, size), EffectCategory.Recovery);
                break;
            case Glyph.Mitigation:
                yield return new FigureSolid(Shield(center, size), EffectCategory.Mitigation);
                break;
            case Glyph.Disruption:
                yield return Solid(EffectCategory.Disruption, new(-0.5f, -0.85f), new(0.85f, 0.5f), new(0.5f, 0.85f), new(-0.85f, -0.5f));
                yield return Solid(EffectCategory.Disruption, new(0.5f, -0.85f), new(0.85f, -0.5f), new(-0.5f, 0.85f), new(-0.85f, 0.5f));
                break;
        }
    }

    public static Vector2[] Circle(Vector2 center, float radius) => Enumerable.Range(0, 24)
        .Select(i => center + (new Vector2(MathF.Cos(MathF.Tau * i / 24), MathF.Sin(MathF.Tau * i / 24)) * radius)).ToArray();

    public static Vector2[] Shield(Vector2 center, float size) =>
        new Vector2[] { new(0, -1), new(0.82f, -0.7f), new(0.82f, 0.05f), new(0.55f, 0.6f), new(0, 1), new(-0.55f, 0.6f), new(-0.82f, 0.05f), new(-0.82f, -0.7f) }
            .Select(p => center + (p * size)).ToArray();

    /// <summary>上がとがった、しずくの形。</summary>
    public static Vector2[] Drop(Vector2 center, float size)
    {
        const int segments = 24;
        var points = new Vector2[segments + 2];
        points[0] = center + new Vector2(0, -size);
        for (var i = 0; i <= segments; i++)
        {
            // 先端からの接線が円に触れる、上から 60 度の位置で弧を始めて終える。
            var (sin, cos) = MathF.SinCos((60 + (240f * i / segments)) * MathF.PI / 180);
            points[i + 1] = center + (new Vector2(sin * 0.667f, 0.333f - (cos * 0.667f)) * size);
        }

        return points;
    }
}
