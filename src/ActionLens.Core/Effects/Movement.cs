// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Effects;

/// <summary>移動の方式。どれも説明文に明記されたものだけを扱う。</summary>
public enum MovementKind
{
    /// <summary>自分の前方へ。</summary>
    Forward,

    /// <summary>自分の後方へ。</summary>
    Backward,

    /// <summary>対象から離れる方向へ。</summary>
    AwayFromTarget,

    /// <summary>対象の位置へ。</summary>
    ToTarget,

    /// <summary>地面に指定した位置へ。</summary>
    ToGround,

    /// <summary>指定した方向へ。位置を地面で指定するが、説明文は「方向」としている。</summary>
    SelectedDirection,

    /// <summary>自分が残した設置物の位置へ。</summary>
    ToPlacedObject,

    /// <summary>攻撃の後、元の位置へ戻る。</summary>
    ReturnAfterAttack,

    /// <summary>味方を自分のそばへ引き寄せる。動くのは味方。</summary>
    PullAlly,
}

/// <summary>移動。攻撃や効果の範囲とは別に持つ。</summary>
/// <param name="Distance">説明文に書かれた移動距離。射程とは別の値で、書かれていなければ null。</param>
/// <param name="WithAttack">攻撃と一緒に移動するか。</param>
public sealed record MovementEffect(MovementKind Kind, float? Distance, bool WithAttack, string SourceText);

/// <summary>英語の説明文から、移動の方式を見つける。</summary>
/// <remarks>
/// 「jumping attack」のように、どこへ動くかが書かれていないものは扱わない。
/// 「○○ Effect:」の行は、召喚獣などの動きなので見ない。
/// </remarks>
public static class MovementDetector
{
    private static readonly (MovementKind Kind, Regex Pattern)[] Patterns =
    [
        (MovementKind.ToTarget, new(@"^Rush(?:es target\b| to a target(?:ed enemy's|\b.*\bside))|^Jumps to the target\b")),
        (MovementKind.Forward, new(@"^Rushes forward\b|^Quickly dash (?<yalms>\d+) yalms forward")),
        (MovementKind.Backward, new(@"^Quickly dash (?<yalms>\d+) yalms backward|jump to a location (?<yalms>\d+) yalms behind you|(?<yalms>\d+)-yalm backstep")),
        (MovementKind.AwayFromTarget, new(@"^Jump (?<yalms>\d+) yalms away from current target")),
        (MovementKind.ToGround, new(@"^Move quickly to the specified location")),
        (MovementKind.SelectedDirection, new(@"^Move quickly in the selected direction")),
        (MovementKind.ToPlacedObject, new(@"^Move instantly to .+ (?:left behind|drawn) by you")),
        (MovementKind.ReturnAfterAttack, new(@"Returns you to your original position")),
        (MovementKind.PullAlly, new(@"^Instantly draws target party member to your side")),
    ];

    /// <param name="effects">同じ説明文から見つけた効果。攻撃を伴うかどうかに使う。</param>
    public static MovementEffect? Detect(PotencyProfile profile, IReadOnlyList<DetectedEffect> effects)
    {
        foreach (var line in profile.Lines)
        {
            if (line.Class is LineClass.Note or LineClass.Requirement)
            {
                continue;
            }

            foreach (var (kind, pattern) in Patterns)
            {
                if (pattern.Match(line.Text) is { Success: true } match)
                {
                    float? distance = match.Groups["yalms"] is { Success: true } yalms ? float.Parse(yalms.Value, CultureInfo.InvariantCulture) : null;
                    return new(kind, distance, effects.Any(e => e.Kind == EffectKind.Damage), line.Text);
                }
            }
        }

        return null;
    }
}
