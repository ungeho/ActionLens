// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;

namespace ActionLens.Core.Tooltip;

/// <summary>ActionLens が表示に使う専門用語。名称は省略・置換せず、説明を併記する。</summary>
public enum GlossaryTerm
{
    ActionEffect,
    EffectResult,
    ApplicationDelay,
    UseAccepted,
    ServerCycle,
    Tick,
    GlobalCooldown,
    ActLog,

    /// <summary>ActionLens がこの PC の時計で記録した時刻。ACT ログの時刻とは別の時計。</summary>
    ActionLensMeasurement,
}

/// <summary>
/// 専門用語の共通の説明。用語ごとに短い説明と詳しい説明を持つ。
/// 設定画面には全件の詳しい説明を、詳細表示と開発者表示には、その Tooltip に出た用語の短い説明だけを出す。通常表示には出さない。
/// </summary>
/// <remarks>
/// ActionEffect と EffectResult は、クライアントやログで観測できる通知の名前。
/// サーバー内部でダメージを判定した時刻や、効果を適用した時刻と同じだとは書かない。
/// 時刻は、ACT ログ(サーバーが通知に付けたとみられる時刻)と、ActionLens の計測(この PC の時計)を区別して書く。
/// </remarks>
public static class GlossaryFormatter
{
    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "Glossary.Title", "Glossary.Intro", "Glossary.Heading",
        .. Enum.GetNames<GlossaryTerm>().SelectMany(n => new[] { $"Glossary.Term.{n}", $"Glossary.Short.{n}", $"Glossary.Text.{n}", $"Glossary.Match.{n}" }),
    ];

    /// <summary>設定画面に出す、全用語の名称と詳しい説明。</summary>
    public static IReadOnlyList<(string Term, string Text)> Entries(ILocalizer loc) =>
        [.. Enum.GetValues<GlossaryTerm>().Select(t => (loc.Get($"Glossary.Term.{t}"), loc.Get($"Glossary.Text.{t}")))];

    /// <summary>行の中に出てくる用語。見分ける語(「|」区切り)は言語ごとに翻訳リソースにある。</summary>
    public static IReadOnlyList<GlossaryTerm> Find(IEnumerable<string> lines, ILocalizer loc)
    {
        var all = lines.ToList();
        return
        [
            .. Enum.GetValues<GlossaryTerm>().Where(t => loc.Get($"Glossary.Match.{t}")
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(m => all.Any(l => l.Contains(m, StringComparison.OrdinalIgnoreCase)))),
        ];
    }

    /// <summary>Tooltip の末尾に足す、短い説明の行。「用語」の見出しの下に、用語と説明の位置をそろえて並べる。通常表示では空。</summary>
    public static IReadOnlyList<string> Format(TooltipDisplayMode mode, IEnumerable<string> lines, ILocalizer loc) =>
        TooltipBlocks.Render(Lines(mode, lines, loc), TooltipInfoSettings.All);

    /// <summary>用語解説のブロック(種類は <see cref="TooltipInfoKind.Glossary"/>)。用語が1つもなければ空。</summary>
    /// <param name="lines">表示設定を当てはめた後の行。隠した行にだけ出てくる用語は含めない。</param>
    public static IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, IEnumerable<string> lines, ILocalizer loc)
    {
        if (mode == TooltipDisplayMode.Normal)
        {
            return [];
        }

        var items = Find(lines, loc)
            .Select(t => TooltipLine.Of(TooltipInfoKind.Glossary, TooltipRow.Item("glossary", loc.Get($"Glossary.Term.{t}"), loc.Get($"Glossary.Short.{t}"))))
            .ToList();
        return items.Count == 0 ? [] : TooltipLine.Group(loc.Get("Glossary.Heading"), items);
    }
}
