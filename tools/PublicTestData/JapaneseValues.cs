// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Potency;

/// <summary>日本語の説明文から、日英の照合に使う値だけを、書かれている順に取り出す。</summary>
internal static partial class JapaneseValues
{
    public static IEnumerable<PlainLine> Read(string text)
    {
        foreach (Match match in ValueRegex().Matches(text.Replace('%', '％')))
        {
            if (match.Groups["falloff"].Success)
            {
                if (FalloffParser.Parse(match.Value) is { } falloff)
                {
                    yield return new(null, falloff.Form == FalloffForm.ReducedTo ? "ja.falloffTo" : "ja.falloffBy", [], [$"{falloff.Percent}"]);
                }

                continue;
            }

            string[] numbers = [.. match.Groups["v"].Captures.Select(c => c.Value)];
            yield return new(null, (match.Groups["heal"].Success ? "ja.heal" : "ja.damage") + (numbers.Length > 1 ? ".range" : ""), [], numbers);
        }
    }

    [GeneratedRegex(@"(?<falloff>2体目以降の対象への威力は[^。\n]*)|(?:威力|(?<heal>回復力))(?:[:：]|が)?\s*(?:最大)?(?<v>\d[\d,]*)(?![\d,]*％)(?:[～~](?<v>\d[\d,]*))?")]
    private static partial Regex ValueRegex();
}
