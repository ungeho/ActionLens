// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Text;
using Lumina.Data;
using Lumina.Excel.Sheets;

/// <summary>
/// 集計の出力。公式の説明文を含む完全な版は、リポジトリに入れない手元のフォルダーに書き、
/// 指定された出力先には、原文と続けて一致する部分を省いた版を書く。
/// </summary>
internal sealed class ReportOutput
{
    private readonly string directory;
    private readonly HashSet<string> lines = [];

    /// <param name="directory">リポジトリに入れる集計の出力先。</param>
    /// <param name="version">ゲームのバージョン(日付の部分)。</param>
    public ReportOutput(string directory, string version, Lumina.GameData game)
    {
        this.directory = directory;
        Local = Environment.GetEnvironmentVariable("ACTIONLENS_LOCAL_DATA") is { Length: > 0 } folder
            ? folder
            : Path.Combine(FindRoot(), "local-data", version);
        Directory.CreateDirectory(Path.Combine(Local, "full"));

        foreach (var language in new[] { Language.English, Language.Japanese })
        {
            Collect(game.GetExcelSheet<ActionTransient>(language)!.Select(r => r.Description.ToMacroString()));
            Collect(game.GetExcelSheet<TraitTransient>(language)!.Select(r => r.Description.ToMacroString()));
            Collect(game.GetExcelSheet<Status>(language)!.Select(r => r.Description.ToMacroString()));
        }
    }

    /// <summary>公式の説明文を含むものを置く、手元のフォルダー。</summary>
    public string Local { get; }

    private OfficialText? Official { get; set; }

    /// <summary>条件分岐を評価した後の文も、原文として扱う。</summary>
    public void AddEvaluated(string macro, int job)
    {
        for (var level = 1; level <= 100; level++)
        {
            Collect([DescriptionMacroEvaluator.Evaluate(macro, job, level).Text]);
        }
    }

    public void Write(string name, string text)
    {
        if (Official == null)
        {
            Official = new();
            foreach (var line in lines)
            {
                Official.Add(line);
            }
        }

        File.WriteAllText(Path.Combine(Local, "full", name), text);
        File.WriteAllText(Path.Combine(directory, name), Official.Shorten(text));
    }

    /// <summary>説明文そのものを含むデータ。手元のフォルダーにだけ書く。</summary>
    public void WriteLocal(string name, string text) => File.WriteAllText(Path.Combine(Local, name), text);

    /// <summary>原文が残っていないかの検査(tools/PublicTestData)に使う、公式の説明文の一覧。</summary>
    public void WriteOfficialTexts() => WriteLocal("official_texts.txt", string.Join('\n', lines.Order(StringComparer.Ordinal)) + "\n");

    private void Collect(IEnumerable<string> texts) =>
        lines.UnionWith(texts.SelectMany(t => t.Replace("<br>", "\n", StringComparison.Ordinal).Split('\n')).Where(l => l.Length > 0));

    private static string FindRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ActionLens.slnx")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException("ActionLens.slnx が見つからない。ACTIONLENS_LOCAL_DATA で出力先を指定すること");
    }
}
