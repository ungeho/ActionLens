// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Figures;

/// <summary>凡例の1項目。<see cref="Figure"/> は Tooltip と同じ描画処理で描く見本。</summary>
/// <param name="Name">翻訳キーの名前の部分。名称は「Config.Legend.{Name}」、説明は「Config.Legend.{Name}Help」。</param>
public sealed record LegendEntry(string Name, AreaFigure Figure)
{
    public string LabelKey => $"Config.Legend.{Name}";

    public string HelpKey => $"Config.Legend.{Name}Help";
}

/// <summary>凡例の分類。見出しは「Config.Legend.Group.{Name}」。</summary>
public sealed record LegendGroup(string Name, IReadOnlyList<LegendEntry> Entries)
{
    public string HeadingKey => $"Config.Legend.Group.{Name}";
}

/// <summary>
/// 設定画面の凡例に並べる、輪郭・印・記号の見本。Tooltip の模式図と同じ部品(<see cref="SymbolFigureBuilder"/>、
/// <see cref="FigureGlyphs"/>、印)から作るので、描画処理(<see cref="FigurePainter"/>)をそのまま使って、実際の記号と同じ見た目で描ける。
/// </summary>
public static class LegendFigures
{
    private static readonly Vector2 Center = new(50, 50);

    public static IReadOnlyList<LegendGroup> Groups { get; } =
    [
        new("Outline",
        [
            new("SolidOutline", Figure([.. Disc(Center, 34, false, EffectCategory.Attack), Self(Center)])),
            new("DashedOutline", Figure([.. Disc(Center, 34, true, EffectCategory.Attack), Self(Center)])),
            new("StackedOutline", Figure(
            [
                new FigureFill(FigureGlyphs.Circle(Center, 34), EffectCategory.Attack),
                new FigureStroke(StrokeKind.Outline, FigureGlyphs.Circle(Center, 34), Closed: true, Dashed: false, EffectCategory.Attack, 5),
                new FigureStroke(StrokeKind.Outline, FigureGlyphs.Circle(Center, 29), Closed: true, Dashed: false, EffectCategory.Disruption, 5),
                Self(Center),
            ])),
            new("SeparateCircles", Figure(
            [
                .. Disc(new(40, 58), 30, false, EffectCategory.Attack),
                .. Disc(new(80, 20), 13, false, EffectCategory.Recovery),
                Self(new(40, 58)),
            ])),
        ]),
        new("Position",
        [
            new("Self", Figure([Self(Center)])),
            new("Enemy", Figure([new FigureMarker(MarkerKind.Enemy, Center)])),
            new("Ally", Figure([new FigureMarker(MarkerKind.Ally, Center)])),
            new("Ground", Figure([new FigureMarker(MarkerKind.Ground, Center)])),
            new("Object", Figure([new FigureMarker(MarkerKind.Object, Center)])),
            new("Recipient", Figure(
            [
                .. Disc(Center, 36, false, EffectCategory.Recovery),
                new FigureMarker(MarkerKind.Ally, new(36, 40), MarkerRole.Recipient),
                new FigureMarker(MarkerKind.Ally, new(64, 40), MarkerRole.Recipient),
                Self(new(50, 64)),
            ])),
        ]),
        new("Healing",
        [
            new("Recovery", Figure([.. FigureGlyphs.Build(Glyph.Recovery, Center, 30)])),
            new("Barrier", Figure([.. FigureGlyphs.Build(Glyph.Barrier, Center, 32)])),
            new("RecoveryAndBarrier", Figure([.. FigureGlyphs.Build(Glyph.RecoveryAndBarrier, Center, 32)])),
            new("SelfShield", Figure([.. Disc(Center, 44, false, EffectCategory.Recovery), .. SymbolFigureBuilder.SelfShield(Center + new Vector2(0, 1), 18), Self(Center)])),
            new("Supplement", Figure(
            [
                .. Disc(new(42, 42), 30, false, EffectCategory.Attack),
                new FigureMarker(MarkerKind.Enemy, new(42, 42)),
                .. new Badge(Glyph.Recovery, Ringed: false, Recipient: null).Draw(new(84, 84), 12),
            ])),
            new("Ringed", Figure([.. new Badge(Glyph.Recovery, Ringed: true, Recipient: null).Draw(Center, 28)])),
        ]),
        new("Movement",
        [
            new("Movement", Figure([.. SymbolFigureBuilder.Arrow(new(50, 68), new(50, 16)), Self(new(50, 82))])),
            new("PullAlly", Figure(
            [
                .. SymbolFigureBuilder.Arrow(new(50, 30), new(50, 68)),
                new FigureMarker(MarkerKind.Ally, new(50, 16)),
                Self(new(50, 84)),
            ])),
            new("MoveReturn", Figure([.. SymbolFigureBuilder.Arc(), new FigureMarker(MarkerKind.Object, new(78, 76)), Self(new(22, 76))])),
            new("Enmity", Figure([.. SymbolFigureBuilder.Chevrons(new(30, 50), 14, up: true), .. SymbolFigureBuilder.Chevrons(new(70, 50), 14, up: false)])),
            new("EnmityGeneration", SymbolFigureBuilder.Stance(released: false)),
            new("EnmityRelease", SymbolFigureBuilder.Stance(released: true)),
        ]),
        new("Defense",
        [
            new("Invulnerability", Figure([.. SymbolFigureBuilder.SurvivalShield(invulnerable: true)])),
            new("DeathPrevention", Figure([.. SymbolFigureBuilder.SurvivalShield(invulnerable: false)])),
            new("Knockback", Resistance(EffectKind.KnockbackImmunity)),
            new("StatusImmunity", Resistance(EffectKind.StatusImmunity)),
            new("CastProtection", Resistance(EffectKind.CastProtection)),
        ]),
        new("Glyph",
        [
            new("Mp", Figure([.. FigureGlyphs.Build(Glyph.Mp, Center, 32)])),
            new("Preparation", Preparation()),
            new("GlyphAttack", Figure([.. FigureGlyphs.Build(Glyph.Attack, Center, 32)])),
            new("GlyphSupport", Figure([.. FigureGlyphs.Build(Glyph.AttackSupport, Center, 32)])),
            new("GlyphRecovery", Figure([.. FigureGlyphs.Build(Glyph.Recovery, Center, 30)])),
            new("GlyphMitigation", Figure([.. FigureGlyphs.Build(Glyph.Mitigation, Center, 32)])),
            new("GlyphDisruption", Figure([.. FigureGlyphs.Build(Glyph.Disruption, Center, 30)])),
        ]),
    ];

    /// <summary>凡例が使う翻訳キー。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
        [.. Groups.Select(g => g.HeadingKey), .. Groups.SelectMany(g => g.Entries).SelectMany(e => new[] { e.LabelKey, e.HelpKey })];

    private static AreaFigure Figure(IReadOnlyList<FigureElement> elements) => new(FigureKind.SingleSelf, elements);

    private static FigureMarker Self(Vector2 at) => new(MarkerKind.Self, at);

    private static IEnumerable<FigureElement> Disc(Vector2 center, float radius, bool dashed, EffectCategory category)
    {
        var points = FigureGlyphs.Circle(center, radius);
        yield return new FigureFill(points, category);
        yield return new FigureStroke(StrokeKind.Outline, points, Closed: true, Dashed: dashed, category);
    }

    private static AreaFigure Resistance(EffectKind kind) =>
        Figure([.. SymbolFigureBuilder.Resistances([kind], Center, 1), Self(Center)]);

    /// <summary>準備のアクションの形(自分を下から支える弧と、後に出る効果の記号)。記号は攻撃の例。</summary>
    private static AreaFigure Preparation()
    {
        Vector2 self = new(50, 78);
        var arc = new Vector2[13];
        for (var i = 0; i < arc.Length; i++)
        {
            var (sin, cos) = MathF.SinCos((10 + (160f * i / (arc.Length - 1))) * MathF.PI / 180);
            arc[i] = self + (new Vector2(cos, sin) * 17);
        }

        return Figure([.. FigureGlyphs.Build(Glyph.Attack, new(50, 33), 27), new FigureStroke(StrokeKind.Facing, arc, Closed: false, Dashed: false), Self(self)]);
    }
}
