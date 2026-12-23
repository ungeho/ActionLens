// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;

namespace ActionLens.Core.Tooltip;

/// <summary>文字列の描画幅を測る。</summary>
public interface ITextMeasurer
{
    /// <summary>1行の文字列の描画幅。単位は、<see cref="TooltipAlignmentOptions.MaxWidth"/> と同じ(説明文のノードの座標)。</summary>
    int Measure(string text);
}

/// <param name="Bullet">中点。言語ごとに翻訳リソースにある(日本語「・」、英語「•」)。</param>
/// <param name="MaxWidth">1行に収める幅。これを超える行は、値の開始位置で折り返す。</param>
/// <param name="Indent">中点の前の字下げ。</param>
/// <param name="Colon">項目名の後に付ける区切り。</param>
/// <param name="CellGap">値が複数あるときの、値と値の最小の間隔(空白の数)。</param>
public sealed record TooltipAlignmentOptions(string Bullet, int MaxWidth, string Indent = " ", string Colon = ": ", int CellGap = 2);

/// <param name="Lines">表示する行。折り返した行は、別の行になる。</param>
/// <param name="Groups">そろえたまとまりの数。</param>
/// <param name="Rows">そろえた行の数(折り返す前)。</param>
/// <param name="WrappedRows">折り返した行の数。</param>
/// <param name="SpaceWidth">測った空白1つの幅。</param>
/// <param name="MaxSpread">そろえた位置の、まとまりの中での最大のずれ(測った幅の差)。</param>
/// <param name="MaxWrapError">折り返した行の字下げと、値の開始位置との最大の差。</param>
public sealed record TooltipAlignmentResult(
    IReadOnlyList<string> Lines, int Groups, int Rows, int WrappedRows, double SpaceWidth, int MaxSpread, int MaxWrapError);

/// <summary>
/// <see cref="TooltipRow"/> の行を、まとまりごとに、測った文字幅に合わせて空白でそろえる(B 方式)。
/// </summary>
/// <remarks>
/// <para>
/// ゲームの文字列には、タブや x 位置を指定する書式がない。説明文は1つのテキストノードなので、
/// 空白(半角)を入れて位置を合わせる。空白の幅の単位でしか動かせないので、
/// 空白1つの幅の半分までのずれが残る(フォントの大きさによって変わる)。
/// </para>
/// <para>
/// 幅は、項目名ごとに足し合わせず、空白を入れた後の行の先頭からの幅を測り直す。誤差が積み重ならない。
/// </para>
/// </remarks>
public static class TooltipAligner
{
    /// <summary>中点の翻訳キー。</summary>
    public const string KeyBullet = "Tooltip.Bullet";

    private const int SpaceProbeCount = 8;

    /// <summary>整列が使う翻訳キーの一覧(設定画面と開発者表示を含む)。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        KeyBullet, "Tooltip.DevAlignment", "Tooltip.DevAlignmentUnavailable", "Tooltip.DevAlignmentOff",
        "Config.AlignTooltipRows", "Config.AlignTooltipRowsHelp",
    ];

    /// <summary>空白でそろえず、印を除いただけの形にする(整列を切ったとき)。</summary>
    public static IReadOnlyList<string> Plain(IEnumerable<string> lines, string bullet) => [.. lines.Select(l => TooltipRow.ToPlain(l, bullet))];

    public static TooltipAlignmentResult Layout(IReadOnlyList<string> lines, ITextMeasurer measurer, TooltipAlignmentOptions options)
    {
        var memo = new Dictionary<string, int>(StringComparer.Ordinal);
        int Measure(string marked)
        {
            var text = TooltipRow.Spaced(marked);
            if (!memo.TryGetValue(text, out var width))
            {
                width = measurer.Measure(text);
                memo[text] = width;
            }

            return width;
        }

        var output = new List<string>();
        if (!lines.Any(l => TooltipRow.TryParse(l, out _, out _, out _)))
        {
            return new TooltipAlignmentResult([.. lines], 0, 0, 0, 0, 0, 0);
        }

        // 空白の幅は、ほかの文字と組み合わせて測る(空白だけ、末尾の空白は、幅に含まれないことがある)。
        var space = (Measure("x" + new string(' ', SpaceProbeCount) + "x") - Measure("xx")) / (double)SpaceProbeCount;
        if (space <= 0)
        {
            return new TooltipAlignmentResult(Plain(lines, options.Bullet), 0, 0, 0, 0, 0, 0);
        }

        int groups = 0, rows = 0, wrapped = 0, spread = 0, wrapError = 0;
        for (var i = 0; i < lines.Count;)
        {
            if (!TooltipRow.TryParse(lines[i], out var group, out _, out _))
            {
                output.Add(lines[i]);
                i++;
                continue;
            }

            var members = new List<(string Label, IReadOnlyList<string> Cells)>();
            while (i < lines.Count && TooltipRow.TryParse(lines[i], out var g, out var label, out var cells) && g == group)
            {
                members.Add((label, cells));
                i++;
            }

            groups++;
            rows += members.Count;
            LayoutGroup(members);
        }

        return new TooltipAlignmentResult(output, groups, rows, wrapped, space, spread, wrapError);

        void LayoutGroup(List<(string Label, IReadOnlyList<string> Cells)> members)
        {
            var text = members.Select(m => options.Indent + options.Bullet + m.Label).ToArray();
            var all = Enumerable.Range(0, members.Count).ToList();

            // 項目名の後のコロンをそろえる。値はコロンの後から始まるので、値の開始位置もそろう。
            Pad(all, 0);
            for (var r = 0; r < text.Length; r++)
            {
                text[r] += options.Colon;
            }

            var heads = text.Select(t => t.Length).ToArray();
            var valueStart = text.Select(Measure).ToArray();
            spread = Math.Max(spread, valueStart.Max() - valueStart.Min());

            var columns = members.Max(m => m.Cells.Count);
            for (var k = 0; k < columns; k++)
            {
                var present = all.Where(r => members[r].Cells.Count > k).ToList();

                // 右揃えの値: 値の終わりの位置が最も右の行に合わせて、値の前に空白を入れる。
                var right = present.Where(r => TooltipRow.IsRight(members[r].Cells[k])).ToList();
                if (right.Count > 1)
                {
                    var ends = right.Select(r => Measure(text[r] + TooltipRow.CellText(members[r].Cells[k]))).ToList();
                    for (var n = 0; n < right.Count; n++)
                    {
                        text[right[n]] += new string(' ', Math.Max(0, (int)Math.Round((ends.Max() - ends[n]) / space, MidpointRounding.AwayFromZero)));
                    }
                }

                foreach (var r in present)
                {
                    // 折り返さない空白の印は、折り返す位置を決めるまで残す。
                    text[r] += TooltipRow.IsRight(members[r].Cells[k]) ? TooltipRow.CellText(members[r].Cells[k]) : members[r].Cells[k];
                }

                if (right.Count > 1)
                {
                    var ends = right.Select(r => Measure(text[r])).ToList();
                    spread = Math.Max(spread, ends.Max() - ends.Min());
                }

                // 次の値がある行だけ、次の値の開始位置をそろえる。
                var next = all.Where(r => members[r].Cells.Count > k + 1).ToList();
                if (next.Count > 0)
                {
                    Pad(next, options.CellGap * space);
                    var starts = next.Select(r => Measure(text[r])).ToList();
                    spread = Math.Max(spread, starts.Max() - starts.Min());
                }
            }

            for (var r = 0; r < text.Length; r++)
            {
                if (Measure(text[r]) <= options.MaxWidth)
                {
                    output.Add(TooltipRow.Spaced(text[r]));
                    continue;
                }

                wrapped++;
                Wrap(text[r], heads[r], valueStart[r]);
            }

            void Pad(List<int> targetRows, double gap)
            {
                var widths = targetRows.Select(r => Measure(text[r])).ToList();
                var target = widths.Max() + gap;
                for (var n = 0; n < targetRows.Count; n++)
                {
                    var count = (int)Math.Round((target - widths[n]) / space, MidpointRounding.AwayFromZero);
                    text[targetRows[n]] += new string(' ', Math.Max(gap > 0 ? 1 : 0, count));
                }
            }
        }

        // 値の開始位置で字下げして折り返す。項目名が長く、値に使える幅が狭すぎるときは、中点の後で字下げする。
        void Wrap(string text, int headLength, int valueStart)
        {
            var indentWidth = options.MaxWidth - valueStart >= options.MaxWidth * 0.5 ? valueStart : Measure(options.Indent + options.Bullet + "x") - Measure("x");
            var indent = new string(' ', Math.Max(0, (int)Math.Round(indentWidth / space, MidpointRounding.AwayFromZero)));
            wrapError = Math.Max(wrapError, Math.Abs(Measure(indent + "x") - Measure("x") - indentWidth));

            var line = text[..headLength];
            var placed = false;
            foreach (var (word, gap) in Tokenize(text[headLength..]))
            {
                if (placed && Measure(line + word) > options.MaxWidth)
                {
                    output.Add(TooltipRow.Spaced(line.TrimEnd(' ')));
                    line = indent;
                }

                line += word + gap;
                placed = true;
            }

            output.Add(TooltipRow.Spaced(line.TrimEnd(' ')));
        }
    }

    /// <summary>
    /// 折り返してよい位置で区切る。区切りは、空白、全角文字の間、全角文字と英数字の間(句読点や閉じ括弧の前、開き括弧の後を除く)。
    /// 数値と単位(「0.72秒」「31.17k/回」)と、<see cref="TooltipRow.NoBreakSpace"/> の前後は分けない。
    /// </summary>
    internal static IReadOnlyList<(string Word, string Gap)> Tokenize(string text)
    {
        var tokens = new List<(string, string)>();
        var word = new StringBuilder();
        var gap = new StringBuilder();
        var previous = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == ' ')
            {
                gap.Append(c);
                continue;
            }

            // 「31.17k ± 0.94k」の「±」の前後では区切らない。
            var keep = gap.Length > 0 && (c == '±' || previous == '±');
            if (word.Length > 0 && !keep && (gap.Length > 0 || CanBreak(previous, c)))
            {
                tokens.Add((word.ToString(), gap.ToString()));
                word.Clear();
                gap.Clear();
            }
            else if (gap.Length > 0)
            {
                // 先頭の空白と、区切らない空白は語に含める。
                word.Append(gap);
                gap.Clear();
            }

            word.Append(c);
            previous = c;
        }

        if (word.Length > 0 || gap.Length > 0)
        {
            tokens.Add((word.ToString(), gap.ToString()));
        }

        return tokens;
    }

    private const string NoBreakBefore = "、。，．,.)）」』】〕]}・:：;；!！?？%％ー々〜~/～ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ";
    private const string NoBreakAfter = "(（「『【〔[{〜~/～";

    private static bool CanBreak(char before, char after)
    {
        if (before == TooltipRow.NoBreakSpace || after == TooltipRow.NoBreakSpace || NoBreakBefore.Contains(after, StringComparison.Ordinal) || NoBreakAfter.Contains(before, StringComparison.Ordinal))
        {
            return false;
        }

        // 全角の後は区切れる。英数字の後に全角が続くときは、数値と単位を分けないよう区切らない。
        return IsWide(before) || (IsWide(after) && !char.IsLetterOrDigit(before));
    }

    private static bool IsWide(char c) => c >= '\u2E80';
}
