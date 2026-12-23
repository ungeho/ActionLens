// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Profiles;

/// <summary>読み込みの結果。</summary>
/// <param name="CanSave">false なら、保存するとファイルの内容を失うおそれがある(新しい版、読めない内容)。保存しない。</param>
public sealed record StatsProfileLoad(IReadOnlyList<StatsProfile> Profiles, IReadOnlyList<string> Issues, bool CanSave);

/// <summary>
/// 能力値プロファイルの保存形式(stats-profiles.json)。プラグインの設定とは別のファイルで、設定のコピー・読み込み・初期化の対象にしない。
/// </summary>
public static class StatsProfileStore
{
    public const int CurrentSchemaVersion = 1;

    public const string FileName = "stats-profiles.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,

        // 利用者が付けた名前を、ファイルでも読めるようにする(ローカルのファイルで、HTML には埋め込まない)。
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>ファイルの内容を読む。例外は投げない(プラグインの初期化を止めない)。</summary>
    /// <remarks>
    /// JSON として正しくても保存形式として不正なら(ルートがオブジェクトでない、schemaVersion の型や範囲、知らない最上位の項目、
    /// 欠けた項目、不正な値)、問題として返し、保存を止める(上書きでファイルの内容を失わない)。
    /// プロファイルは1件ずつ読み、不正なものだけを除く。
    /// </remarks>
    public static StatsProfileLoad Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new([], [], true);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return Read(document.RootElement);
        }
        catch (JsonException ex)
        {
            return new([], [$"読み込めない: {ex.Message}"], false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException or NotSupportedException or OverflowException)
        {
            // 想定していない形。読めた分も使わず、保存を止める。
            return new([], [$"読み込めない: {ex.Message}"], false);
        }
    }

    private static readonly HashSet<string> RootProperties = ["schemaVersion", "profiles"];

    private static StatsProfileLoad Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new([], [$"ルートがオブジェクトでない: {root.ValueKind}"], false);
        }

        if (!root.TryGetProperty("schemaVersion", out var version))
        {
            return new([], ["schemaVersion がない"], false);
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema))
        {
            return new([], [$"schemaVersion が整数でない: {version.GetRawText()}"], false);
        }

        if (schema != CurrentSchemaVersion)
        {
            return new([], [$"対応していない schemaVersion: {schema}"], false);
        }

        var issues = new List<string>();

        // 最上位の知らない項目は、保存し直すと消える。新しい版の内容を失わないよう、保存を止める。
        foreach (var property in root.EnumerateObject())
        {
            if (!RootProperties.Contains(property.Name))
            {
                issues.Add($"知らない最上位の項目: {property.Name}");
            }
        }

        if (!root.TryGetProperty("profiles", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            issues.Add("profiles が配列でない");
            return new([], issues, false);
        }

        var profiles = new List<StatsProfile>();
        var index = 0;
        foreach (var element in list.EnumerateArray())
        {
            index++;
            StatsProfile? p;
            try
            {
                p = element.ValueKind == JsonValueKind.Object ? element.Deserialize<StatsProfile>(Options) : null;
            }
            catch (JsonException ex)
            {
                issues.Add($"{index} 件目を読み込めない: {ex.Message}");
                continue;
            }

            if (Validate(p) is { } issue)
            {
                issues.Add($"{index} 件目: {issue}");
                continue;
            }

            if (profiles.Any(x => x.Id == p!.Id))
            {
                issues.Add($"ID が重複している: {p!.Id}");
                continue;
            }

            profiles.Add(p!);
        }

        return new(profiles, issues, issues.Count == 0);
    }

    public static string Serialize(IEnumerable<StatsProfile> profiles) =>
        JsonSerializer.Serialize(new StatsProfileFile(CurrentSchemaVersion, profiles.ToList()), Options);

    /// <summary>保存形式として不正な値。読み込みの型の検査(必須、null)のあとに確かめる。</summary>
    private static string? Validate(StatsProfile? p)
    {
        if (p == null)
        {
            return "プロファイルがオブジェクトでない";
        }

        if (string.IsNullOrWhiteSpace(p.Id))
        {
            return "ID がない";
        }

        if (string.IsNullOrWhiteSpace(p.Name))
        {
            return $"名前がない: {p.Id}";
        }

        if (p.Attributes == null || p.Weapon == null || p.Bonus == null || p.Conditions == null || p.Conditions.StatusIds == null
            || p.Conditions.GameVersion == null || p.Conditions.PluginVersion == null || p.Bonus.Roles == null)
        {
            return $"項目が欠けている: {p.Id}";
        }

        var c = p.Conditions;
        if (c.ClassJobId <= 0 || c.Level <= 0)
        {
            return $"ジョブかレベルが不正: {p.Id}";
        }

        if (c.ItemLevelCap is <= 0 || c.PartyListSize < 0 || c.TribeId < 0)
        {
            return $"キャプチャの条件が不正: {p.Id}";
        }

        var w = p.Weapon;
        if (w.PhysicalDamage < 0 || w.MagicDamage < 0 || w.ItemLevel < 0 || w.EquipLevel < 0)
        {
            return $"武器の値が不正: {p.Id}";
        }

        if (p.Attributes.Values.Any(v => v < 0))
        {
            return $"能力値が負: {p.Id}";
        }

        // 数値で書かれた列挙値は、定義にない値でも読めてしまう。
        if (!Enum.IsDefined(p.Bonus.Certainty) || !Enum.IsDefined(p.Bonus.Basis) || p.Bonus.Roles.Any(r => !Enum.IsDefined(r))
            || c.ItemLevelCapSource is { } source && !Enum.IsDefined(source)
            || p.Origin is { } origin && (!Enum.IsDefined(origin.Kind) || origin.ImportedWithPluginVersion == null))
        {
            return $"定義にない値: {p.Id}";
        }

        return null;
    }

    private sealed record StatsProfileFile(int SchemaVersion, IReadOnlyList<StatsProfile> Profiles)
    {
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; init; }
    }
}
