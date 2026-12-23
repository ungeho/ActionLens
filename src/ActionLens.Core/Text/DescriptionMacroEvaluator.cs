// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ActionLens.Core.Text;

/// <summary>
/// アクション説明文(ActionTransient.Description)のマクロ文字列を、
/// 指定したジョブとレベルで評価する最小限の評価器。
/// </summary>
/// <remarks>
/// <para>
/// 入力は Lumina の <c>ReadOnlySeString.ToMacroString()</c> の出力形式。
/// 扱うのは <c>&lt;if([gnumN op V],a,b)&gt;</c>、<c>&lt;br&gt;</c>、色タグ(除去)のみ。
/// <c>gnum68</c> は ClassJob ID、<c>gnum72</c> はレベルとして扱う(調査報告 2.3 節。gnum72 が同期後のレベルかは未検証)。
/// それ以外のマクロは評価せずにそのまま残し、<see cref="Result.UnknownMacros"/> に記録する。
/// </para>
/// <para>
/// これは「説明文のレベル条件分岐を解決する」処理であり、威力や効果の意味を解析するものではない。
/// tools/ActionDataProbe/Eval.cs(調査時の実装)を移植し、条件内の比較演算子の扱いを整理したもの。
/// </para>
/// </remarks>
public static partial class DescriptionMacroEvaluator
{
    /// <summary>評価結果。</summary>
    /// <param name="Text">評価後の文字列。改行は '\n'。</param>
    /// <param name="UnknownMacros">評価できなかったマクロや条件。空なら完全に評価できた。</param>
    public sealed record Result(string Text, IReadOnlyCollection<string> UnknownMacros)
    {
        public bool IsFullyEvaluated => UnknownMacros.Count == 0;
    }

    public const int ClassJobParameter = 68;
    public const int LevelParameter = 72;

    public static Result Evaluate(string macroString, int classJobId, int level)
    {
        ArgumentNullException.ThrowIfNull(macroString);
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        var text = EvaluateCore(macroString, classJobId, level, unknown);
        return new Result(text, unknown);
    }

    private static string EvaluateCore(string s, int job, int level, ISet<string> unknown)
    {
        var sb = new StringBuilder(s.Length);
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                sb.Append(s[i + 1]);
                i += 2;
                continue;
            }

            if (c == '<')
            {
                var end = FindTagEnd(s, i);
                var tag = s.Substring(i, end - i + 1);
                if (tag.StartsWith("<if(", StringComparison.Ordinal) && tag.EndsWith(")>", StringComparison.Ordinal))
                {
                    var args = SplitArguments(tag[4..^2]);
                    var branch = EvaluateCondition(args[0], job, level, unknown)
                        ? (args.Count > 1 ? args[1] : string.Empty)
                        : (args.Count > 2 ? args[2] : string.Empty);
                    sb.Append(EvaluateCore(branch, job, level, unknown));
                }
                else if (tag == "<br>")
                {
                    sb.Append('\n');
                }
                else if (ColorTagRegex().IsMatch(tag))
                {
                    // 色指定は表示上の装飾なので除去する。
                }
                else
                {
                    unknown.Add(MacroNameRegex().Match(tag).Value);
                    sb.Append(tag);
                }

                i = end + 1;
                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool EvaluateCondition(string condition, int job, int level, ISet<string> unknown)
    {
        var m = ConditionRegex().Match(condition);
        if (!m.Success)
        {
            unknown.Add("cond:" + condition);
            return false;
        }

        var parameter = int.Parse(m.Groups["p"].Value, CultureInfo.InvariantCulture);
        var value = int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture);
        int actual;
        switch (parameter)
        {
            case ClassJobParameter: actual = job; break;
            case LevelParameter: actual = level; break;
            default:
                unknown.Add("gnum" + parameter.ToString(CultureInfo.InvariantCulture));
                return false;
        }

        return m.Groups["op"].Value switch
        {
            "==" => actual == value,
            "!=" => actual != value,
            ">=" => actual >= value,
            "<=" => actual <= value,
            ">" => actual > value,
            "<" => actual < value,
            _ => false,
        };
    }

    /// <summary>s[start] の '&lt;' に対応する '&gt;' の位置。'[...]' の中の比較演算子は数えない。</summary>
    internal static int FindTagEnd(string s, int start)
    {
        var depth = 0;
        var bracket = 0;
        for (var k = start; k < s.Length; k++)
        {
            var c = s[k];
            if (c == '\\') { k++; continue; }
            if (c == '[') { bracket++; continue; }
            if (c == ']') { bracket--; continue; }
            if (bracket > 0) continue;
            if (c == '<') depth++;
            else if (c == '>' && --depth == 0) return k;
        }

        return s.Length - 1;
    }

    /// <summary>if の引数をカンマで分割する。入れ子のタグ・'[...]'・エスケープされたカンマでは分割しない。</summary>
    internal static List<string> SplitArguments(string s)
    {
        var result = new List<string>(3);
        int depth = 0, bracket = 0, start = 0;
        for (var k = 0; k < s.Length; k++)
        {
            var c = s[k];
            if (c == '\\') { k++; continue; }
            if (c == '[') { bracket++; continue; }
            if (c == ']') { bracket--; continue; }
            if (bracket > 0) continue;
            if (c == '<') depth++;
            else if (c == '>') depth--;
            else if (c == ',' && depth == 0)
            {
                result.Add(s[start..k]);
                start = k + 1;
            }
        }

        result.Add(s[start..]);
        return result;
    }

    [GeneratedRegex(@"^\[gnum(?<p>\d+)(?<op>==|!=|>=|<=|>|<)(?<v>\d+)\]$")]
    private static partial Regex ConditionRegex();

    [GeneratedRegex(@"^<(colortype|edgecolortype)\(\d+\)>$")]
    private static partial Regex ColorTagRegex();

    [GeneratedRegex(@"^<[a-z]+\(?")]
    private static partial Regex MacroNameRegex();
}
