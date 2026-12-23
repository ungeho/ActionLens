// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// 公式の説明文と続けて一致する語の並びを見つける。リポジトリに入れる集計から原文を外すことと、残っていないかの検査に使う。
/// 英語は語、日本語は文字で数える。数値は値を区別しない。
/// </summary>
internal sealed partial class OfficialText
{
    /// <summary>これ以上続けて一致する英語を、集計では省く。</summary>
    public const int WordRun = 8;

    /// <summary>日本語は、この文字数以上の一致を原文とみなす。</summary>
    public const int CharacterRun = 16;

    private readonly HashSet<string> words = [];
    private readonly HashSet<string> characters = [];

    public void Add(string line)
    {
        // 色や条件分岐のタグは区切りにする。分岐の中身は、評価後の文も加えて調べる。
        foreach (var part in Tag().Replace(line, "\n").Split('\n'))
        {
            foreach (var run in Runs(part))
            {
                for (var i = 0; i + WordRun <= run.Count; i++)
                {
                    words.Add(Key(run, i));
                }
            }

            foreach (Match m in Japanese().Matches(part))
            {
                for (var i = 0; i + CharacterRun <= m.Length; i++)
                {
                    characters.Add(m.Value.Substring(i, CharacterRun));
                }
            }
        }
    }

    /// <summary>原文と一致する部分。長さは、英語では語、日本語では文字の数。</summary>
    public IEnumerable<(int Index, int Length, int Size, bool IsEnglish)> Find(string text)
    {
        foreach (var run in Runs(text))
        {
            for (var i = 0; i + WordRun <= run.Count; i++)
            {
                if (!words.Contains(Key(run, i)))
                {
                    continue;
                }

                var last = i;
                while (last + 1 + WordRun <= run.Count && words.Contains(Key(run, last + 1)))
                {
                    last++;
                }

                var end = run[last + WordRun - 1];
                yield return (run[i].Index, end.Index + end.Length - run[i].Index, last - i + WordRun, true);
                i = last + WordRun - 1;
            }
        }

        foreach (Match m in Japanese().Matches(text))
        {
            for (var i = 0; i + CharacterRun <= m.Length; i++)
            {
                if (!characters.Contains(m.Value.Substring(i, CharacterRun)))
                {
                    continue;
                }

                var last = i;
                while (last + 1 + CharacterRun <= m.Length && characters.Contains(m.Value.Substring(last + 1, CharacterRun)))
                {
                    last++;
                }

                yield return (m.Index + i, last - i + CharacterRun, last - i + CharacterRun, false);
                i = last + CharacterRun - 1;
            }
        }
    }

    /// <summary>原文と一致する部分を、はじめの4語(日本語は6文字)だけ残して「…」にする。</summary>
    public string Shorten(string text)
    {
        var result = new StringBuilder(text);
        foreach (var hit in Find(text).OrderByDescending(h => h.Index))
        {
            var keep = hit.IsEnglish ? Word().Matches(text.Substring(hit.Index, hit.Length))[3] is var w ? w.Index + w.Length : 0 : 6;
            result.Remove(hit.Index + keep, hit.Length - keep).Insert(hit.Index + keep, "…");
        }

        return result.ToString();
    }

    private static IEnumerable<List<Match>> Runs(string text)
    {
        var run = new List<Match>();
        foreach (Match m in Word().Matches(text))
        {
            if (run.Count > 0 && !Gap().IsMatch(text.AsSpan(run[^1].Index + run[^1].Length, m.Index - run[^1].Index - run[^1].Length)))
            {
                yield return run;
                run = [];
            }

            run.Add(m);
        }

        yield return run;
    }

    private static string Key(List<Match> run, int at) =>
        string.Join(' ', run.Skip(at).Take(WordRun).Select(m => char.IsDigit(m.Value[0]) || m.Value[0] == '{' ? "#" : m.Value.ToLowerInvariant()));

    [GeneratedRegex(@"\d[\d,]*|\{n\}|[A-Za-z]+(?:['’-][A-Za-z]+)*")]
    private static partial Regex Word();

    /// <summary>語と語の間に入ってもよい記号。引用符、表の区切り、改行があれば、続きとみなさない。</summary>
    [GeneratedRegex(@"^[ ,.:;%％()/'’※†→+-]*$")]
    private static partial Regex Gap();

    [GeneratedRegex(@"<[^<>]*>?|\\")]
    private static partial Regex Tag();

    [GeneratedRegex(@"[ぁ-んァ-ヶー一-龠々、。：「」％0-9０-９ 　Ａ-Ｚａ-ｚ]{16,}")]
    private static partial Regex Japanese();
}
