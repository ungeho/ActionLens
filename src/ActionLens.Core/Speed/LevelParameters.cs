// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Speed;

/// <summary>1つのレベルの、副能力値の基準値と除数。</summary>
public sealed record LevelParameter(int Level, int Sub, int Divisor);

/// <summary>レベルごとの基準値と除数(level-parameters.json。ParamGrow シートの BaseSpeed と LevelModifier)。</summary>
/// <remarks>相当威力の表示、HP回復量の推定、シミュレーション、プロファイルの比較のすべてが、この表だけを使う。</remarks>
public static class LevelParameters
{
    private static readonly Dictionary<int, LevelParameter> Rows = Load();

    public static IReadOnlyCollection<LevelParameter> All => Rows.Values;

    public static LevelParameter? Find(int level) => Rows.GetValueOrDefault(level);

    private static Dictionary<int, LevelParameter> Load()
    {
        const string name = "ActionLens.Core.Data.level-parameters.json";
        using var stream = typeof(LevelParameters).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"埋め込みリソースがない: {name}");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        return JsonSerializer.Deserialize<LevelFile>(stream, options)!.Levels.ToDictionary(l => l.Level);
    }

    private sealed record LevelFile(int SchemaVersion, string GameVersion, string Source, IReadOnlyList<LevelParameter> Levels);
}
