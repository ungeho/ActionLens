// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>
/// Tooltip に出す情報の種類。表示設定で個別に切り替えられるのは、<see cref="Required"/> 以外の4種類だけ。
/// </summary>
/// <remarks>
/// 開発者表示だけに出す情報(ID、生の値、全過程)は、表示モードで出し分けるので、この種類には含めない。
/// </remarks>
public enum TooltipInfoKind
{
    /// <summary>
    /// 必須情報。基本情報、計算結果、結果の成立条件、参考値・未検証などの重要な注記。
    /// 結果と一体として扱い、表示設定で消せない。
    /// </summary>
    Required = 0,

    /// <summary>計算・測定の根拠(式、測定回数と範囲など)。</summary>
    Evidence = 1,

    /// <summary>詳しい条件(比較条件、測定の起点や定義など)。</summary>
    Conditions = 2,

    /// <summary>補足説明(結果の解釈を助けるが、結果の成立には関わらないもの)。</summary>
    Supplement = 3,

    /// <summary>用語解説。</summary>
    Glossary = 4,
}

/// <summary>
/// 選択できる4種類の情報の表示設定。初期値はすべて表示で、従来の表示と同じになる。
/// プラグインの設定(JSON)に、この形のまま保存する。
/// </summary>
public sealed class TooltipInfoSettings
{
    /// <summary>計算・測定の根拠。</summary>
    public bool ShowEvidence { get; set; } = true;

    /// <summary>詳しい条件。</summary>
    public bool ShowConditions { get; set; } = true;

    /// <summary>補足説明。</summary>
    public bool ShowSupplements { get; set; } = true;

    /// <summary>用語解説。</summary>
    public bool ShowGlossary { get; set; } = true;

    /// <summary>すべて表示(初期値、開発者表示)。</summary>
    public static TooltipInfoSettings All => new();

    /// <summary>選択できる情報をすべて隠す。</summary>
    public static TooltipInfoSettings None => new() { ShowEvidence = false, ShowConditions = false, ShowSupplements = false, ShowGlossary = false };

    /// <summary>この種類の情報を出すか。必須情報は、設定にかかわらず出す。</summary>
    public bool Shows(TooltipInfoKind kind) => kind switch
    {
        TooltipInfoKind.Evidence => ShowEvidence,
        TooltipInfoKind.Conditions => ShowConditions,
        TooltipInfoKind.Supplement => ShowSupplements,
        TooltipInfoKind.Glossary => ShowGlossary,
        _ => true,
    };

    /// <summary>表示モードに当てはめる設定。開発者表示では、設定にかかわらずすべて出す。</summary>
    public TooltipInfoSettings For(TooltipDisplayMode mode) => mode == TooltipDisplayMode.Developer ? All : this;
}

/// <summary>1行の中の、種類を持つ部分。</summary>
public sealed record TooltipPart(TooltipInfoKind Kind, string Text)
{
    /// <summary>
    /// 短い注記の場合、どの種類の説明を短くしたものか。その種類を隠したときだけ、必須情報として出す。
    /// 数値の意味を理解するのに必要な条件(時刻の起点など)を、詳しい説明を隠しても失わないために使う。
    /// </summary>
    public TooltipInfoKind? BriefOf { get; init; }

    /// <summary>この設定で出すか。</summary>
    public bool IsShown(TooltipInfoSettings settings) =>
        Text.Length > 0 && (BriefOf is { } detailed ? !settings.Shows(detailed) : settings.Shows(Kind));
}

/// <summary>
/// 表示設定を当てはめる前の1行。文字列にするのは <see cref="TooltipBlocks.Render"/> だけ。
/// </summary>
/// <remarks>
/// <para>
/// 1行の中に種類の違う部分があれば、部分ごとに出し分け、残った部分を <see cref="Separator"/> でつなぐ。
/// 残る部分がなければ、行ごと出さない(<see cref="Label"/> だけが残ることはない)。
/// </para>
/// <para>
/// 見出し(<see cref="HeadingMinimum"/> が1以上)は、直後に続くそろえる行の見出しで、表示する項目が
/// <see cref="HeadingMinimum"/> 個に満たなければ出さない(<see cref="TooltipRow.Group"/> と同じ規則)。
/// 区切りの空行(<see cref="IsBlank"/>)は、後ろに表示する行があるときだけ出す。
/// </para>
/// </remarks>
public sealed record TooltipLine(IReadOnlyList<TooltipPart> Parts, string Separator = "", string? Label = null, int HeadingMinimum = 0)
{
    /// <summary>色を付けて強調する行か。色だけで情報を区別しないよう、文言でも分かる行に使う。</summary>
    public bool IsEmphasized { get; init; }

    /// <summary>見出しの行か。</summary>
    public bool IsHeading => HeadingMinimum > 0;

    /// <summary>区切りの空行か。</summary>
    public bool IsBlank => Parts.Count == 0 && HeadingMinimum == 0;

    /// <summary>そろえる行(箇条書きの項目)か。</summary>
    public bool IsItem => Parts.Count == 1 && Parts[0].Text.Length > 0 && Parts[0].Text[0] == TooltipRow.Start;

    /// <summary>すべて表示する設定での文字列(短い注記は含まない)。</summary>
    public string Text => Compose(Parts.Where(p => p.BriefOf == null));

    /// <summary>必須情報の1行。</summary>
    public static TooltipLine Required(string text) => Of(TooltipInfoKind.Required, text);

    /// <summary>種類を持つ1行。</summary>
    public static TooltipLine Of(TooltipInfoKind kind, string text) => new([new TooltipPart(kind, text)]);

    /// <summary>区切りの空行。</summary>
    public static TooltipLine Blank { get; } = new([]);

    /// <summary>見出し。見出しそのものは必須情報として扱う(項目がなければ出ない)。</summary>
    public static TooltipLine Heading(string text, int minimum = 1) =>
        new([new TooltipPart(TooltipInfoKind.Required, text)], HeadingMinimum: Math.Max(1, minimum));

    /// <summary>
    /// 詳しい説明と、その短い注記の1行。詳しい説明の種類を出す設定では詳しい説明だけを、隠す設定では短い注記だけを出す。
    /// 短い注記は必須情報で、消えない。すべて表示する設定(初期値)の表示は、詳しい説明だけの行と同じ。
    /// </summary>
    public static TooltipLine WithBrief(TooltipInfoKind kind, string text, string brief) =>
        new([new TooltipPart(kind, text), new TooltipPart(TooltipInfoKind.Required, brief) { BriefOf = kind }]);

    /// <summary>
    /// <paramref name="kind"/> の情報を隠したときだけ出す、必須の1行。その情報を出す設定では、ほかの行から分かるので書かない
    /// (短い注記だけの <see cref="WithBrief"/>)。
    /// </summary>
    public static TooltipLine OnlyWhenHidden(TooltipInfoKind kind, string text) =>
        new([new TooltipPart(TooltipInfoKind.Required, text) { BriefOf = kind }]);

    /// <summary>部分ごとに種類の違う1行。表示する部分を <paramref name="separator"/> でつなぐ。</summary>
    public static TooltipLine Join(string separator, params TooltipPart[] parts) => new(parts, separator);

    /// <summary>見出しと、その下のそろえる行。</summary>
    public static IReadOnlyList<TooltipLine> Group(string heading, IEnumerable<TooltipLine> items, int minimum = 1) =>
        [Heading(heading, minimum), .. items];

    /// <summary>必須情報の行の列。</summary>
    public static IReadOnlyList<TooltipLine> Required(IEnumerable<string> lines) => [.. lines.Select(Required)];

    /// <summary>表示設定を当てはめた文字列。出す部分がなければ null。</summary>
    internal string? Render(TooltipInfoSettings settings)
    {
        var visible = Parts.Where(p => p.IsShown(settings)).ToList();
        return visible.Count == 0 ? null : Compose(visible);
    }

    private string Compose(IEnumerable<TooltipPart> parts)
    {
        var body = string.Join(Separator, parts.Select(p => p.Text));
        return Label == null ? body : $"{Label}: {body}";
    }
}

/// <summary>
/// 情報のブロックに表示設定を当てはめ、共通の整列処理(<see cref="TooltipAligner"/>)に渡す行の列にする。
/// 生成済みの文字列を検索して消すことはしない。
/// </summary>
public static class TooltipBlocks
{
    /// <summary>
    /// 表示設定を当てはめる。隠した情報の見出し・空行・区切りは残さない。
    /// すべて表示する設定では、ブロックに分ける前の表示と同じ行の列になる。
    /// </summary>
    /// <param name="markEmphasis">強調する行の先頭に <see cref="TooltipRow.Emphasized"/> を付けるか。</param>
    public static IReadOnlyList<string> Render(IEnumerable<TooltipLine> lines, TooltipInfoSettings settings, bool markEmphasis = false)
    {
        var all = lines as IReadOnlyList<TooltipLine> ?? [.. lines];
        var output = new List<string>(all.Count);
        var pendingBlank = false;
        void Emit(string text)
        {
            if (pendingBlank && (output.Count == 0 || output[^1].Length > 0))
            {
                output.Add(string.Empty);
            }

            pendingBlank = false;
            output.Add(text);
        }

        for (var i = 0; i < all.Count; i++)
        {
            var line = all[i];
            if (line.IsBlank)
            {
                pendingBlank = true;
                continue;
            }

            if (!line.IsHeading)
            {
                if (line.Render(settings) is { } text)
                {
                    Emit(markEmphasis && line.IsEmphasized ? TooltipRow.Emphasized + text : text);
                }

                continue;
            }

            // 見出しの下の、そろえる行。表示する項目の数で、見出しを付けるかを決める。
            var items = new List<string>();
            while (i + 1 < all.Count && all[i + 1].IsItem)
            {
                i++;
                if (all[i].Render(settings) is { } item)
                {
                    items.Add(item);
                }
            }

            foreach (var text in TooltipRow.Group(line.Text, items, line.HeadingMinimum))
            {
                Emit(text);
            }
        }

        return output;
    }

    /// <summary>種類を持たない文字列の列を、すべて必須情報として扱う。</summary>
    public static IReadOnlyList<TooltipLine> Required(IEnumerable<string> lines) => TooltipLine.Required(lines);

    /// <summary>
    /// Tooltip に書く行の列を作る。表示設定を当てはめた後の行から、出てきた専門用語の解説を作って末尾に足す
    /// (隠した行にだけ出てくる用語の解説は残さない)。開発者表示では、設定にかかわらずすべて出す。
    /// </summary>
    public static IReadOnlyList<string> Compose(TooltipDisplayMode mode, IEnumerable<TooltipLine> lines, TooltipInfoSettings settings, Localization.ILocalizer loc)
    {
        var effective = settings.For(mode);
        var body = Render(lines, effective, markEmphasis: true);
        return [.. body, .. Render(GlossaryFormatter.Lines(mode, body, loc), effective)];
    }
}
