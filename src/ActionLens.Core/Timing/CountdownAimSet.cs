// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Timing;

/// <summary>0秒着弾の目安について、確かめていないこと。</summary>
public enum CountdownAimCondition
{
    /// <summary>測定したゲームバージョンと、今のバージョンが違う。</summary>
    GameVersion,

    /// <summary>この技の実測が少なく、範囲を別の技のばらつきから推定している。</summary>
    FewSamples,

    /// <summary>測定した1つの環境以外の通信環境。</summary>
    OtherNetwork,

    /// <summary>画面のカウントダウンの数字が切り替わる瞬間と、残り秒数の対応。</summary>
    DisplayedDigits,

    /// <summary>16秒以外のカウントダウン。</summary>
    OtherCountdownLength,
}

/// <summary>使用要求から効果適用までの、クライアントでの実測。先行入力でなければ、入力と使用要求の差は数 ms 以内。</summary>
public sealed record CountdownAimMeasurement(int Count, double MinMs, double MedianMs, double MaxMs);

/// <summary>別の技の実測を、効果適用遅延の差だけずらした範囲。この技の実測ではない。</summary>
/// <param name="BasisActionId">ばらつきを借りた技。</param>
/// <param name="ShiftMs">効果適用遅延の差。</param>
public sealed record CountdownAimEstimate(uint BasisActionId, double ShiftMs, double MinMs, double MedianMs, double MaxMs);

/// <param name="AimSeconds">0秒着弾を狙うときの残り秒数。0.1秒単位。</param>
public sealed record CountdownAimEntry(
    uint ActionId, string NameJa, string NameEn, double AimSeconds, CountdownAimMeasurement Measured, CountdownAimEstimate? Estimated);

public sealed record CountdownAimFile
{
    public required int SchemaVersion { get; init; }

    public required string GameVersion { get; init; }

    public required string Source { get; init; }

    /// <summary>先行入力になったときの、入力から使用要求までの最大の実測。</summary>
    public required double MaxQueuedInputMs { get; init; }

    public required IReadOnlyList<CountdownAimEntry> Actions { get; init; }
}

/// <summary>1つのアクションの、0秒着弾の目安。</summary>
/// <param name="IsUsable">効果適用遅延の固定値があるか。測定の後にアクションのデータが変わった技では、目安も使えない。</param>
public sealed record CountdownAimInfo(
    CountdownAimEntry Entry, bool IsUsable, string MeasuredVersion, string? CurrentVersion, double MaxQueuedInputMs, string Source,
    IReadOnlyList<CountdownAimCondition> Unverified)
{
    public bool VersionMatches => CurrentVersion == MeasuredVersion;
}

/// <summary>カウントダウン0秒に着弾させるための、使用のタイミングの目安。表示だけに使い、入力や発動は変えない。</summary>
public sealed class CountdownAimSet
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.countdown-aims.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
    };

    private readonly CountdownAimFile? file;
    private readonly Dictionary<uint, CountdownAimEntry> entries;

    private CountdownAimSet(CountdownAimFile? file, Dictionary<uint, CountdownAimEntry> entries, IReadOnlyList<string> issues)
    {
        this.file = file;
        this.entries = entries;
        Issues = issues;
    }

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<CountdownAimEntry> Entries => entries.Values;

    public static CountdownAimSet LoadEmbedded()
    {
        using var stream = typeof(CountdownAimSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある項目は使わず、理由を <see cref="Issues"/> に残す。</summary>
    public static CountdownAimSet Parse(string json)
    {
        CountdownAimFile? file;
        try
        {
            file = JsonSerializer.Deserialize<CountdownAimFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new(null, [], [$"0秒着弾の目安のデータを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null })
        {
            return new(null, [], ["0秒着弾の目安のデータの schemaVersion に対応していないか、項目がない"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, CountdownAimEntry>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            var entry = group.First();
            var problem = group.Count() > 1 ? "定義が重複している"
                : entry.Measured is not { Count: > 0 } m || !(m.MinMs <= m.MedianMs && m.MedianMs <= m.MaxMs) ? "実測の値が正しくない"
                : entry.Estimated is { } e && !IsShifted(e, file.Actions) ? "推定の範囲が、元の技の実測と合わない"
                : !(entry.AimSeconds * 1000 >= m.MinMs - 100 && entry.AimSeconds * 1000 <= m.MaxMs + 100) ? "目安が実測から離れている"
                : null;
            if (problem == null)
            {
                result.Add(group.Key, entry);
            }
            else
            {
                issues.Add($"Action {group.Key}: {problem}");
            }
        }

        return new(file, result, issues);
    }

    /// <returns>測定した技でなければ null。</returns>
    public CountdownAimInfo? Resolve(uint actionId, ApplicationDelayInfo delay, string? currentVersion)
    {
        if (file == null || !entries.TryGetValue(actionId, out var entry))
        {
            return null;
        }

        var unverified = new List<CountdownAimCondition>();
        if (currentVersion != file.GameVersion)
        {
            unverified.Add(CountdownAimCondition.GameVersion);
        }

        if (entry.Estimated != null)
        {
            unverified.Add(CountdownAimCondition.FewSamples);
        }

        unverified.AddRange([CountdownAimCondition.OtherNetwork, CountdownAimCondition.DisplayedDigits, CountdownAimCondition.OtherCountdownLength]);
        return new(entry, delay.Status == DelayAdoption.Adopted, file.GameVersion, currentVersion, file.MaxQueuedInputMs, file.Source, unverified);
    }

    private static bool IsShifted(CountdownAimEstimate e, IReadOnlyList<CountdownAimEntry> actions) =>
        actions.FirstOrDefault(a => a.ActionId == e.BasisActionId) is { Estimated: null, Measured: { } basis }
        && Near(e.MinMs, basis.MinMs + e.ShiftMs) && Near(e.MedianMs, basis.MedianMs + e.ShiftMs) && Near(e.MaxMs, basis.MaxMs + e.ShiftMs);

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.05;
}
