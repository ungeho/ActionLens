// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>
/// 列をそろえて表示する行(箇条書きの項目)の印。
/// </summary>
/// <remarks>
/// <para>
/// 各まとまりの整形処理は、行の列を文字列で返す。そろえる行だけ、私用領域の文字で項目名と値の区切りを埋め込み、
/// Tooltip に書く直前に <see cref="TooltipAligner"/> が、ゲーム内で測った文字幅に合わせて空白を入れる。
/// </para>
/// <para>
/// 同じまとまり名(<c>group</c>)の行が続く範囲を1つのまとまりとして、その中だけで列をそろえる。
/// 全体を最も長い項目名に合わせることはしない。
/// </para>
/// </remarks>
public static class TooltipRow
{
    /// <summary>そろえる行の先頭の印。</summary>
    public const char Start = '\uE000';

    /// <summary>まとまり名・項目名・値の区切り。</summary>
    public const char Separator = '\uE001';

    /// <summary>値の先頭に付けると、その値をまとまりの中で右揃えにする(数値の桁をそろえる)。</summary>
    public const char RightAligned = '\uE002';

    /// <summary>折り返さない空白の印。書く直前に、普通の空白に戻す。そろえる行の値の中だけで使う。</summary>
    public const char NoBreakSpace = '\uE003';

    /// <summary>強調する行(結論の値など)の先頭の印。書く直前に色を付けて除く。そろえる行には付けない。</summary>
    public const char Emphasized = '\uE004';

    /// <summary>テストと診断で、印のない形にするときの中点。</summary>
    public const string PlainBullet = "・";

    /// <summary>そろえる行。値が複数あれば、それぞれの開始位置もまとまりの中でそろえる。</summary>
    /// <param name="group">まとまり名。表示はしない。隣り合う別のまとまりと混ざらないようにする。</param>
    /// <param name="label">項目名。この後にコロンが付く。</param>
    /// <param name="cells">値。1つ以上。</param>
    public static string Item(string group, string label, params string[] cells)
    {
        if (cells.Length == 0)
        {
            throw new ArgumentException("値が必要です。", nameof(cells));
        }

        return string.Concat(Start, group, Separator, label, Separator, string.Join(Separator, cells));
    }

    /// <summary>右揃えにする値。桁数の違う数値を縦に比べる列に使う。</summary>
    public static string Right(string cell) => RightAligned + cell;

    /// <summary>この文字列の中の空白では折り返さない。「4体 1.38」のように、離すと読みにくい組に使う。</summary>
    public static string Unbroken(string text) => text.Replace(' ', NoBreakSpace);

    /// <summary>折り返さない空白の印を、普通の空白に戻す。</summary>
    public static string Spaced(string text) => text.Replace(NoBreakSpace, ' ');

    /// <summary>値の印を除いた文字列。</summary>
    public static string CellText(string cell) => Spaced(cell.Length > 0 && cell[0] == RightAligned ? cell[1..] : cell);

    /// <summary>右揃えの値か。</summary>
    public static bool IsRight(string cell) => cell.Length > 0 && cell[0] == RightAligned;

    /// <summary>「項目名: 値」の形の文字列を、最初の「: 」で分けてそろえる行にする。区切りがなければ、そのまま返す。</summary>
    public static string Split(string group, string text)
    {
        var index = text.IndexOf(": ", StringComparison.Ordinal);
        return index <= 0 ? text : Item(group, text[..index], text[(index + 2)..]);
    }

    /// <summary>
    /// 見出しと、その下のそろえる行。項目が <paramref name="minimum"/> 個に満たなければ、見出しを付けず、
    /// 箇条書きにしない元の「項目名: 値」の形で返す(1行だけなら、そろえる相手がない)。
    /// </summary>
    public static IReadOnlyList<string> Group(string heading, IReadOnlyList<string> items, int minimum = 1) =>
        items.Count == 0 ? []
        : items.Count >= minimum ? [heading, .. items]
        : [.. items.Select(Unbullet)];

    /// <summary>そろえる行を、箇条書きにしない「項目名: 値」の形に戻す。</summary>
    public static string Unbullet(string line) =>
        TryParse(line, out _, out var label, out var cells) ? $"{label}: {string.Join("  ", cells.Select(CellText))}" : line;

    /// <summary>そろえる行なら、その部品。</summary>
    public static bool TryParse(string line, out string group, out string label, out IReadOnlyList<string> cells)
    {
        if (line.Length > 0 && line[0] == Start)
        {
            var parts = line[1..].Split(Separator);
            if (parts.Length >= 3)
            {
                group = parts[0];
                label = parts[1];
                cells = parts[2..];
                return true;
            }
        }

        group = label = string.Empty;
        cells = [];
        return false;
    }

    /// <summary>印を除いた形。空白で位置をそろえない。テストと、文字幅を測らない場面で使う。</summary>
    public static string ToPlain(string line, string bullet = PlainBullet) =>
        TryParse(line, out _, out var label, out var cells) ? $" {bullet}{label}: {string.Join("  ", cells.Select(CellText))}" : line.TrimStart(Emphasized);

    /// <summary>Markdown の箇条書きの1行にする。そろえる行は、見出しの下の入れ子の項目にする(集計ツール用)。</summary>
    public static string ToMarkdown(string line) =>
        TryParse(line, out _, out var label, out var cells) ? $"  - {label}: {string.Join("  ", cells.Select(CellText))}" : $"- {line}";

    /// <summary>複数行を、印を除いた形にする。</summary>
    public static IReadOnlyList<string> ToPlain(IEnumerable<string> lines) => [.. lines.Select(l => ToPlain(l))];
}
