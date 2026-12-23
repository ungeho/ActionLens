// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ActionLens.Core.Areas;

/// <summary>補正データのJSON。形式は docs/B-2_範囲形状と寸法のTooltip表示.md の第4章を参照。</summary>
public sealed record CorrectionFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<ActionCorrection> Actions { get; init; }
}

/// <summary>補正を作成したときのゲームデータ。現在の値と違えば、その補正は古いとみなす。</summary>
public sealed record ExpectedRaw
{
    public required byte CastType { get; init; }

    public required sbyte Range { get; init; }

    public required byte EffectRange { get; init; }

    public required byte XAxisModifier { get; init; }

    public required bool TargetArea { get; init; }

    public bool Matches(RawActionData raw) =>
        CastType == raw.CastType && Range == raw.Range && EffectRange == raw.EffectRange
        && XAxisModifier == raw.XAxisModifier && TargetArea == raw.TargetArea;
}

public sealed record ActionCorrection
{
    public required uint ActionId { get; init; }

    /// <summary>人が読むための名称。集計ツールがゲームデータと照合する。表示には使わない。</summary>
    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required ExpectedRaw ExpectedRaw { get; init; }

    public IReadOnlyList<EffectCorrection> Effects { get; init; } = [];

    /// <summary>まだ解決していない点。</summary>
    public IReadOnlyList<string> Unresolved { get; init; } = [];
}

public sealed record EffectCorrection
{
    /// <summary>"primary" は主効果の補正。それ以外は効果範囲の追加。</summary>
    public required string Key { get; init; }

    /// <summary>適用する有効レベルの下限・上限(その値を含む)。</summary>
    public int? MinLevel { get; init; }

    public int? MaxLevel { get; init; }

    public required IReadOnlyList<FieldCorrection> Fields { get; init; }

    public bool AppliesAt(int? level)
    {
        if (MinLevel == null && MaxLevel == null)
        {
            return true;
        }

        return level is { } value && value >= (MinLevel ?? int.MinValue) && value <= (MaxLevel ?? int.MaxValue);
    }

    internal bool Overlaps(EffectCorrection other) =>
        (MinLevel ?? int.MinValue) <= (other.MaxLevel ?? int.MaxValue)
        && (other.MinLevel ?? int.MinValue) <= (MaxLevel ?? int.MaxValue);
}

public sealed record FieldCorrection
{
    public required AreaField Field { get; init; }

    /// <summary>補正値。null は「不明であることが分かっている」ことを表す。</summary>
    public required JsonElement Value { get; init; }

    public required string Reason { get; init; }

    public required VerificationStatus Verification { get; init; }

    public required string Source { get; init; }

    /// <summary>確認したゲームバージョン(例: 2026.11.25.0000.0000)。</summary>
    public required string GameVersion { get; init; }
}

/// <summary>検証済みの補正データ。問題のあるアクションの補正は読み込まず、<see cref="Issues"/> に理由を残す。</summary>
public sealed partial class CorrectionSet
{
    public const int SupportedSchemaVersion = 1;

    private const string ResourceName = "ActionLens.Core.Data.action-area-corrections.json";

    private readonly Dictionary<uint, ActionCorrection> byId;

    private CorrectionSet(Dictionary<uint, ActionCorrection> byId, IReadOnlyList<string> issues)
    {
        this.byId = byId;
        Issues = issues;
    }

    public static CorrectionSet Empty { get; } = new([], []);

    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<ActionCorrection> Actions => byId.Values;

    public ActionCorrection? Find(uint actionId) => byId.GetValueOrDefault(actionId);

    /// <summary>同梱の補正データを読み込む。</summary>
    public static CorrectionSet LoadEmbedded()
    {
        using var stream = typeof(CorrectionSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソースがない: {ResourceName}");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static CorrectionSet Parse(string json)
    {
        CorrectionFile? file;
        try
        {
            file = JsonSerializer.Deserialize<CorrectionFile>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new([], [$"JSON を読み込めない: {ex.Message}"]);
        }

        if (file == null)
        {
            return new([], ["JSON が空"]);
        }

        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            return new([], [$"未対応の schemaVersion: {file.SchemaVersion}"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, ActionCorrection>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            // 重複はどちらが正しいか決められないので、両方とも使わない。
            if (group.Count() > 1)
            {
                issues.Add($"Action {group.Key}: 重複した定義が {group.Count()} 件ある");
                continue;
            }

            var action = group.First();
            var errors = ValidateAction(action).ToList();
            if (errors.Count > 0)
            {
                issues.AddRange(errors.Select(e => $"Action {action.ActionId}: {e}"));
                continue;
            }

            result.Add(action.ActionId, action);
        }

        return new(result, issues);
    }

    private static IEnumerable<string> ValidateAction(ActionCorrection action)
    {
        if (action.ActionId == 0)
        {
            yield return "actionId が 0";
        }

        if (action.Effects.Count == 0 && action.Unresolved.Count == 0)
        {
            yield return "effects と unresolved の両方が空";
        }

        for (var i = 0; i < action.Effects.Count; i++)
        {
            var effect = action.Effects[i];
            if (string.IsNullOrWhiteSpace(effect.Key))
            {
                yield return "effects の key が空";
            }

            if (effect.Fields.Count == 0)
            {
                yield return $"{effect.Key}: fields が空";
            }

            if (effect.MinLevel > effect.MaxLevel)
            {
                yield return $"{effect.Key}: minLevel が maxLevel より大きい";
            }

            if (action.Effects.Skip(i + 1).Any(other => other.Key == effect.Key && other.Overlaps(effect)))
            {
                yield return $"{effect.Key}: 同じレベルに適用される定義が重複している";
            }

            foreach (var duplicate in effect.Fields.GroupBy(f => f.Field).Where(g => g.Count() > 1))
            {
                yield return $"{effect.Key}: {duplicate.Key} が重複している";
            }

            foreach (var field in effect.Fields)
            {
                foreach (var error in ValidateField(field))
                {
                    yield return $"{effect.Key}.{field.Field}: {error}";
                }
            }
        }
    }

    private static IEnumerable<string> ValidateField(FieldCorrection field)
    {
        if (string.IsNullOrWhiteSpace(field.Reason))
        {
            yield return "reason が空";
        }

        if (string.IsNullOrWhiteSpace(field.Source))
        {
            yield return "source が空";
        }

        if (!GameVersionPattern().IsMatch(field.GameVersion))
        {
            yield return $"gameVersion の形式が不正: {field.GameVersion}";
        }

        if (!TryReadValue(field, out _, out var error))
        {
            yield return error;
        }
    }

    /// <summary>補正値を項目に合った型で取り出す。値が null なら value も null。</summary>
    internal static bool TryReadValue(FieldCorrection field, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (field.Value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        switch (field.Field)
        {
            case AreaField.Shape:
                return TryReadEnum<AreaShape>(field.Value, out value, out error);
            case AreaField.Origin:
                return TryReadEnum<EffectOrigin>(field.Value, out value, out error);
            case AreaField.Note:
                return TryReadEnum<AreaNote>(field.Value, out value, out error);
            case AreaField.RelatedActionId:
                if (field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetUInt32(out var id) && id != 0)
                {
                    value = id;
                    return true;
                }

                error = $"Action ID として不正な値: {field.Value.GetRawText()}";
                return false;
            default:
                if (field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetSingle(out var number))
                {
                    error = $"数値ではない: {field.Value.GetRawText()}";
                    return false;
                }

                value = number;
                error = AreaValidator.ValidateDimension(field.Field, number) ?? string.Empty;
                return error.Length == 0;
        }
    }

    private static bool TryReadEnum<T>(JsonElement element, out object? value, out string error)
        where T : struct, Enum
    {
        value = null;
        error = string.Empty;
        try
        {
            value = element.Deserialize<T>(JsonOptions);
            return true;
        }
        catch (JsonException)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"{typeof(T).Name} として不正な値: {element.GetRawText()}");
            return false;
        }
    }

    [GeneratedRegex(@"^\d{4}\.\d{2}\.\d{2}\.\d{4}\.\d{4}$")]
    private static partial Regex GameVersionPattern();
}
