// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;

namespace ActionLens.Core.Potency;

/// <summary>減衰の書き方。同じ「70%」でも結果が逆になるので、必ず区別する。</summary>
public enum FalloffForm
{
    /// <summary>N% 減る(50% less、50％減少する、70%減衰)。残りは 100 - N。</summary>
    ReducedBy,

    /// <summary>N% になる(70%に減衰、reduced to 70%)。残りは N。</summary>
    ReducedTo,
}

/// <summary>追加対象への威力の減衰。</summary>
/// <param name="OriginalText">説明文の表現。</param>
/// <param name="Percent">説明文に書かれた割合。</param>
public sealed record FalloffExpression(string OriginalText, FalloffForm Form, int Percent)
{
    /// <summary>正規化した、追加対象に残る威力の割合(0〜1)。</summary>
    public decimal RemainingRatio => (Form == FalloffForm.ReducedTo ? Percent : 100 - Percent) / 100m;
}

public static partial class FalloffParser
{
    /// <summary>減衰の表現を1つ読み取る。なければ null。</summary>
    public static FalloffExpression? Parse(string text)
    {
        foreach (var (regex, form) in new[]
        {
            (EnglishTo(), FalloffForm.ReducedTo),
            (EnglishBy(), FalloffForm.ReducedBy),
            (JapaneseTo(), FalloffForm.ReducedTo),
            (JapaneseBy(), FalloffForm.ReducedBy),
        })
        {
            var match = regex.Match(text);
            if (match.Success && int.Parse(match.Groups["p"].Value, CultureInfo.InvariantCulture) is >= 0 and <= 100 and var percent)
            {
                return new FalloffExpression(match.Value, form, percent);
            }
        }

        return null;
    }

    /// <summary>
    /// 減衰(対象ごとに威力が違うこと)を示す記述があるのに、1つの割合として読み取れないか。
    /// 割合がない、範囲外、2体目と3体目以降で違うなどの場合。均一威力として補わず、未解析として扱う。
    /// </summary>
    public static bool IsUnparsed(string text) =>
        Staged().IsMatch(text) || LessPercent().Count(text) > 1 || (Hint().IsMatch(text) && Parse(text) == null);

    /// <summary>対象ごとに威力が違うことを示す記述があるか(割合を読めるかは問わない)。</summary>
    public static bool IsMentioned(string text) => Staged().IsMatch(text) || Hint().IsMatch(text);

    /// <summary>「for the first enemy」「all remaining enemies」など、対象ごとに威力が違うことを示す書き方。</summary>
    [GeneratedRegex(
        @"\b(?:first|primary|initial|main) (?:enemy|target|foe)\b|\b(?:remaining|subsequent|additional|secondary|other) (?:enem(?:y|ies)|targets?|foes?)\b|\benem(?:y|ies) (?:after|beyond) the first\b|\b(?:less|reduced|decreased|diminished|lower)\b[^.]*\b(?:each|every) (?:additional |subsequent )?(?:enemy|target)\b|2体目以降",
        RegexOptions.IgnoreCase)]
    private static partial Regex Hint();

    /// <summary>「the second enemy」など、段階のある減衰。</summary>
    [GeneratedRegex(@"\b(?:second|third|fourth|fifth) (?:enemy|target|foe)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Staged();

    [GeneratedRegex(@"\d[%％] less\b", RegexOptions.IgnoreCase)]
    private static partial Regex LessPercent();

    [GeneratedRegex(@"(?:reduced|falls|decreased) to (?<p>\d{1,3})[%％]", RegexOptions.IgnoreCase)]
    private static partial Regex EnglishTo();

    [GeneratedRegex(@"(?<p>\d{1,3})[%％] less for all remaining enemies|(?:reduced|decreased) by (?<p>\d{1,3})[%％]", RegexOptions.IgnoreCase)]
    private static partial Regex EnglishBy();

    [GeneratedRegex(@"(?<p>\d{1,3})[%％]に(?:減少|減衰|低下)")]
    private static partial Regex JapaneseTo();

    [GeneratedRegex(@"(?<p>\d{1,3})[%％](?:分)?(?:減少|減衰|低下)")]
    private static partial Regex JapaneseBy();
}
