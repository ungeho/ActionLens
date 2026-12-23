// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;

namespace ActionLens.Core.Profiles;

/// <summary>特性の英語の説明文(TraitTransient)と、ジョブのレベル・クラス。</summary>
public sealed record TraitText(uint Id, int ClassJobId, int Level, string EnglishDescription);

/// <summary>ジョブのアクション(英語の名前と習得レベル)。</summary>
public sealed record JobAction(uint Id, string EnglishName, int Level);

/// <summary>特性による恒常的な上位置換の1組。</summary>
public sealed record ActionUpgrade(uint FromId, uint ToId, uint TraitId, int Level);

/// <summary>置換を読み取れなかった特性(除外しない)。</summary>
public sealed record UnresolvedUpgrade(uint TraitId, int Level, string Reason);

/// <summary>
/// 特性の説明文「Upgrades A to B.」から、恒常的な上位置換を読み取る。ゲームデータに置換の列はなく、ゲームはクライアントの処理で置き換える
/// (ActionManager.GetAdjustedActionId)。プロファイルのジョブ・実効レベルで判定するため、現在のキャラクターの状態は使わない。
/// </summary>
/// <remarks>
/// 読み取りは厳しくする(不明なものは除外しない):
/// - 説明文の最初の文が「Upgrades 」で始まるものだけ。条件付きの言い回し(while、when、executed by、under the effect、upon など)を含む文は読まない
///   (例: 忍者の「while under the effect of Kassatsu」、暗黒騎士の分身の技、魔獣使いの「upon accumulating 250 TP」)。
/// - 説明文に条件が書かれていない条件付きの置換もある(暗黒騎士の Enhanced Delirium。置換先はブラッドデリリウム中の派生の技で、
///   ジョブのアクションの一覧にないので組にならない)。置換先・置換元の両方が、習得レベルのある通常のプレイヤーのアクションであることを条件にする。
/// - A と B は、そのジョブのアクションの英語の名前と完全に一致し、それぞれ1つに決まるものだけ。決まらない組は除外しない。
/// - 形は「A to B」の並び(「, 」「 and 」「, and 」区切り)と、「A and C to B and D respectively」。
/// </remarks>
public static partial class TraitUpgrades
{
    private static readonly string[] ConditionalWords = [" while ", " when ", " executed by ", " under the effect", " if ", " after ", " upon "];

    public static (IReadOnlyList<ActionUpgrade> Upgrades, IReadOnlyList<UnresolvedUpgrade> Unresolved) Resolve(
        IEnumerable<TraitText> traits, IReadOnlyList<JobAction> actions)
    {
        var byName = actions.GroupBy(a => a.EnglishName, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var upgrades = new List<ActionUpgrade>();
        var unresolved = new List<UnresolvedUpgrade>();
        foreach (var trait in traits)
        {
            if (FirstSentence(trait.EnglishDescription) is not { } sentence)
            {
                continue;
            }

            if (ConditionalWords.Any(w => sentence.Contains(w, StringComparison.OrdinalIgnoreCase)))
            {
                unresolved.Add(new(trait.Id, trait.Level, "conditional"));
                continue;
            }

            // 区切りの「and」「,」を名前に含むアクション(例: Fang and Claw)が文にあれば、切り方が決まらないので読まない。
            if (byName.Keys.Any(n => (n.Contains(" and ", StringComparison.Ordinal) || n.Contains(", ", StringComparison.Ordinal)) && sentence.Contains(n, StringComparison.Ordinal)))
            {
                unresolved.Add(new(trait.Id, trait.Level, "ambiguous"));
                continue;
            }

            var pairs = Pairs(sentence);
            if (pairs.Count == 0)
            {
                unresolved.Add(new(trait.Id, trait.Level, "unparsed"));
                continue;
            }

            foreach (var (from, to) in pairs)
            {
                if (Unique(byName, from) is { } a && Unique(byName, to) is { } b && a.Id != b.Id)
                {
                    upgrades.Add(new(a.Id, b.Id, trait.Id, trait.Level));
                }
                else if (!from.StartsWith("increases ", StringComparison.OrdinalIgnoreCase))
                {
                    unresolved.Add(new(trait.Id, trait.Level, $"name: {from} -> {to}"));
                }
            }
        }

        return (upgrades, unresolved);
    }

    /// <summary>
    /// 実効レベル <paramref name="level"/> で、置換済みの旧アクション。置換先も習得レベルに達しているものだけ。
    /// 連鎖(ストーン→ストーンII→…)は、各組をそれぞれ数える。
    /// </summary>
    public static IReadOnlySet<uint> Replaced(IEnumerable<ActionUpgrade> upgrades, IReadOnlyList<JobAction> actions, int level)
    {
        var levels = actions.ToDictionary(a => a.Id, a => a.Level);
        return upgrades
            .Where(u => u.Level <= level && levels.TryGetValue(u.ToId, out var to) && to <= level)
            .Select(u => u.FromId)
            .ToHashSet();
    }

    /// <summary>「Upgrades 」で始まる最初の文(終わりの「.」まで)。</summary>
    private static string? FirstSentence(string description)
    {
        // 説明文の改行は CRLF(2026.11.25 で確認)。空白はまとめて1つにする。
        var text = WhitespacePattern().Replace(description, " ").Trim();
        if (!text.StartsWith("Upgrades ", StringComparison.Ordinal))
        {
            return null;
        }

        // 名前に「.」は含まれない(2026.11.25 のジョブのアクション名で確認)とみなし、最初の「. 」か末尾の「.」で切る。
        var end = text.IndexOf(". ", StringComparison.Ordinal);
        var sentence = end >= 0 ? text[..end] : text.TrimEnd('.');
        return sentence["Upgrades ".Length..];
    }

    private static List<(string From, string To)> Pairs(string body)
    {
        var respectively = RespectivelyPattern().Match(body);
        if (respectively.Success)
        {
            return
            [
                (respectively.Groups["a"].Value, respectively.Groups["b"].Value),
                (respectively.Groups["c"].Value, respectively.Groups["d"].Value),
            ];
        }

        // 「A to B, C to D, and E to F」「A to B and C to D」「A to B and increases …」。
        var parts = SeparatorPattern().Split(body);
        var pairs = new List<(string, string)>();
        foreach (var part in parts)
        {
            var i = part.IndexOf(" to ", StringComparison.Ordinal);
            if (i <= 0 || part.IndexOf(" to ", i + 4, StringComparison.Ordinal) >= 0)
            {
                // 「to」がない部分は名前の中の「and」で切れた可能性があるので、組にしない。
                continue;
            }

            pairs.Add((part[..i].Trim(), part[(i + 4)..].Trim()));
        }

        return pairs;
    }

    private static JobAction? Unique(Dictionary<string, List<JobAction>> byName, string name) =>
        byName.TryGetValue(name, out var list) && list.Count == 1 ? list[0] : null;

    [GeneratedRegex(@"^(?<a>.+?) and (?<c>.+?) to (?<b>.+?) and (?<d>.+?) respectively$")]
    private static partial Regex RespectivelyPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@", and |, | and ")]
    private static partial Regex SeparatorPattern();
}
