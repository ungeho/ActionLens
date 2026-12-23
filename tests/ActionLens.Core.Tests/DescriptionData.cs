// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Collections.Concurrent;
using ActionLens.Core.Comparison;

namespace ActionLens.Core.Tests;

/// <summary>
/// アクションの説明文を含むテストデータ。
/// 既定では、名前と数値だけの構造化データ(<c>Data/test_actions_….json</c>)と自作の文型から組み立てた説明文を使う。
/// 環境変数 <c>ACTIONLENS_LOCAL_DATA</c> に、自分のゲームデータから作ったフォルダーを指定すると、同じテストを実際の説明文で行う。
/// </summary>
internal static class DescriptionData
{
    private static readonly string? Local = Environment.GetEnvironmentVariable("ACTIONLENS_LOCAL_DATA") is { Length: > 0 } folder ? folder : null;

    /// <summary>実際の説明文でテストしているか。</summary>
    public static bool IsLocal => Local != null;

    /// <summary>説明文の一部を書き換える。書き換える語句がなければ、検証にならないので失敗させる。</summary>
    public static ActionFacts Replace(ActionFacts facts, string from, string to)
    {
        Assert.Contains(from, facts.EnglishDescription, StringComparison.Ordinal);
        return facts with { EnglishDescription = facts.EnglishDescription.Replace(from, to, StringComparison.Ordinal) };
    }

    private static readonly ConcurrentDictionary<string, string> Rendered = new(StringComparer.Ordinal);

    /// <summary>名前と数値だけの構造化データ。</summary>
    public static string Structured => File.ReadAllText(Path.Combine(AreaTestData.Root, "tests", "ActionLens.Core.Tests", "Data", "test_actions_2026.11.25.json"));

    /// <remarks>指定したフォルダーにファイルがなければ、公開用のデータに黙って切り替えず、失敗させる。</remarks>
    public static string Read(string name) => Rendered.GetOrAdd(
        name, n => Local != null ? File.ReadAllText(Path.Combine(Local, n)) : TestDescriptions.Render(Structured, n));
}
