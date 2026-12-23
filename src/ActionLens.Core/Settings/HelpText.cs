// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Settings;

/// <summary>設定画面の説明文のまとまりの種類。</summary>
public enum HelpBlockKind
{
    /// <summary>段落。</summary>
    Paragraph,

    /// <summary>小見出し(翻訳文では「## 」で始まる行)。</summary>
    Heading,

    /// <summary>箇条書きの項目(翻訳文では「- 」で始まる行)。</summary>
    Bullet,
}

/// <summary>説明文のまとまり1つ。<paramref name="Label"/> は箇条書きの「項目名: 説明」の項目名(なければ空)。</summary>
public sealed record HelpBlock(HelpBlockKind Kind, string Text, string Label = "");

/// <summary>
/// 設定画面の長い説明文を、小見出し・箇条書き・段落に分ける。翻訳文は1行に1つのまとまりを書き、
/// 「## 」で始まる行を小見出し、「- 」で始まる行を箇条書きにする。箇条書きの「**項目名**: 説明」は、項目名を分けて持つ。
/// </summary>
/// <remarks>描画方法に依存しないので、テストで構造を確かめられる。空行は無視する。</remarks>
public static class HelpText
{
    public const string HeadingMark = "## ";
    public const string BulletMark = "- ";

    public static IReadOnlyList<HelpBlock> Parse(string? text)
    {
        var blocks = new List<HelpBlock>();
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith(HeadingMark, StringComparison.Ordinal))
            {
                blocks.Add(new(HelpBlockKind.Heading, line[HeadingMark.Length..].Trim()));
            }
            else if (line.StartsWith(BulletMark, StringComparison.Ordinal))
            {
                blocks.Add(Bullet(line[BulletMark.Length..].Trim()));
            }
            else
            {
                blocks.Add(new(HelpBlockKind.Paragraph, line));
            }
        }

        return blocks;
    }

    /// <summary>小見出しや箇条書きの印を除いた、読むための文章(テストや診断に使う)。</summary>
    public static string Plain(string? text) =>
        string.Join("\n", Parse(text).Select(b => b.Label.Length > 0 ? $"{b.Label}: {b.Text}" : b.Text));

    private static HelpBlock Bullet(string body)
    {
        // 「**項目名**: 説明」または「**項目名**：説明」。
        if (body.StartsWith("**", StringComparison.Ordinal))
        {
            var end = body.IndexOf("**", 2, StringComparison.Ordinal);
            if (end > 2)
            {
                var label = body[2..end];
                var rest = body[(end + 2)..].TrimStart();
                if (rest.StartsWith(':') || rest.StartsWith('：'))
                {
                    rest = rest[1..].TrimStart();
                }

                return new(HelpBlockKind.Bullet, rest, label);
            }
        }

        return new(HelpBlockKind.Bullet, body);
    }
}
