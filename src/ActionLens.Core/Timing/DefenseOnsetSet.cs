// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Areas;

namespace ActionLens.Core.Timing;

/// <summary>防御の効果が付く時点。</summary>
public enum DefenseOnsetKind
{
    /// <summary>ActionEffect と同時(使用成立時)。EffectResult を待たない。</summary>
    OnUse,

    /// <summary>ActionEffect より後、EffectResult と同時に付く。</summary>
    Delayed,
}

/// <summary>防御の効果を受ける人。</summary>
public enum DefenseRecipients
{
    /// <summary>使用者だけ。</summary>
    Self,

    /// <summary>1人の味方か、1体の敵。</summary>
    Target,

    /// <summary>使用者とほかの味方。</summary>
    Party,

    /// <summary>複数の敵。</summary>
    Enemies,
}

/// <summary>防御の効果の開始について、確かめていないこと。</summary>
public enum DefenseOnsetCondition
{
    /// <summary>測定したゲームバージョンと、今のバージョンが違う。</summary>
    GameVersion,

    /// <summary>記録が10回に満たない。</summary>
    FewSamples,

    /// <summary>ほかのエリアや、混雑時、別のデータセンター。</summary>
    OtherZones,

    /// <summary>サーバーが状態を有効にした時刻と、付与の行の時刻の関係(約44ms の周期より細かい差)。</summary>
    ServerTime,

    /// <summary>使用者より後の対象の並びが何で決まるか。</summary>
    TargetOrder,

    /// <summary>8人目の時刻を、1人ごとの遅れから計算している。</summary>
    LastTargetComputed,

    /// <summary>ほかのメンバーに付く時刻の記録がない。</summary>
    OtherMembers,
}

/// <summary>使用から付与までの時間。ActionEffect から。ms。</summary>
public sealed record DefenseTiming(int Count, double MinMs, double MedianMs, double MaxMs);

/// <param name="Order">ActionEffect の対象の並び。1が先頭。</param>
public sealed record DefenseOrderTiming(int Order, DefenseTiming Timing);

/// <summary>1つの状態の、付く時点。名前はゲームデータの Status から取った正式名。</summary>
/// <param name="IsDefensive">ゲームデータの説明文から、防御の効果と判定したか。</param>
public sealed record DefenseStatusOnset(uint StatusId, string NameJa, string NameEn, bool IsDefensive, DefenseOnsetKind Onset, DefenseTiming Timing);

/// <summary>使用から ActionEffect までの、クライアントでの実測(即時発動の技)。</summary>
public sealed record DefenseRequestTiming(int Count, double P5Ms, double MedianMs, double P95Ms);

/// <summary>採用した1つのアクションの値。<c>tools/ActionTimingReport --adopt-defense</c> が書き出す。</summary>
public sealed record DefenseOnsetData
{
    public required uint ActionId { get; init; }

    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required DefenseOnsetKind Onset { get; init; }

    /// <summary>記録が10回未満。値は参考値として示す。</summary>
    public required bool IsReference { get; init; }

    /// <summary>先頭の対象の時刻が、隣り合う2つの周期に分かれる。範囲で示す。</summary>
    public required bool IsRange { get; init; }

    /// <summary>使用の回数。</summary>
    public required int Uses { get; init; }

    /// <summary>先頭の対象に、防御の効果が付くまで。</summary>
    public required DefenseTiming First { get; init; }

    /// <summary>先頭の対象の EffectResult まで。来ない技では null。</summary>
    public DefenseTiming? Result { get; init; }

    /// <summary>ダメージを与える技。攻撃の効果適用遅延の行も残す。</summary>
    public required bool HasDamage { get; init; }

    /// <summary>範囲を作るか、周囲に効く状態。範囲内のほかの人には、別の時刻に付くことがある。</summary>
    public required bool IsArea { get; init; }

    public required DefenseRecipients Recipients { get; init; }

    /// <summary>対象1人(1体)ごとの遅れ。複数の対象の記録がなければ null。</summary>
    public double? StepMs { get; init; }

    /// <summary>複数の対象の、順番ごとの時刻。</summary>
    public required IReadOnlyList<DefenseOrderTiming> Orders { get; init; }

    /// <summary>この技が付けた状態。防御の効果でない状態も含む。</summary>
    public required IReadOnlyList<DefenseStatusOnset> Statuses { get; init; }

    public required RawActionData Raw { get; init; }

    [JsonIgnore]
    public IEnumerable<DefenseStatusOnset> DefensiveStatuses => Statuses.Where(s => s.IsDefensive);
}

/// <param name="Reason">tooFew、noDefensiveStatus、effectsDiffer、varied、mixed、noRecord。</param>
public sealed record DefenseNotAdopted(uint ActionId, string Reason);

public sealed record DefenseOnsetFile
{
    public required int SchemaVersion { get; init; }

    public required string GameVersion { get; init; }

    public required double PeriodMs { get; init; }

    public required string Source { get; init; }

    public required DefenseRequestTiming RequestToEffect { get; init; }

    public required IReadOnlyList<DefenseOnsetData> Actions { get; init; }

    public required IReadOnlyList<DefenseNotAdopted> NotAdopted { get; init; }
}

/// <summary>最後の対象の時刻。</summary>
/// <param name="Count">実測なら回数、計算値なら 0。</param>
public sealed record DefenseLastTarget(int Order, double MedianMs, bool IsMeasured, int Count);

/// <summary>1つのアクションの、防御の効果の開始。</summary>
/// <param name="IsUsable">測定の後に、アクションのデータが変わっていない。</param>
public sealed record DefenseOnsetInfo(
    DefenseOnsetData Data, bool IsUsable, string MeasuredVersion, string? CurrentVersion, double PeriodMs, string Source, DefenseRequestTiming RequestToEffect,
    IReadOnlyList<DefenseOnsetCondition> Unverified)
{
    /// <summary>「最後の対象」の実測に必要な回数。これより少なければ、1人ごとの遅れから計算する。</summary>
    public const int MinimumMeasuredLast = 3;

    public bool VersionMatches => CurrentVersion == MeasuredVersion;

    /// <summary>
    /// 人数が <paramref name="targets"/> のときの、最後の対象の時刻。1人ごとの遅れのない技では null。
    /// 先頭が使用者で、2人目以降が1人ごとに遅れることは記録で確かめた。並びがどう決まるかは確かめていない。
    /// </summary>
    public DefenseLastTarget? LastTarget(int targets = 8)
    {
        if (Data.StepMs is not > 0 || targets < 2)
        {
            return null;
        }

        return Data.Orders.FirstOrDefault(o => o.Order == targets) is { Timing.Count: >= MinimumMeasuredLast } measured
            ? new(targets, measured.Timing.MedianMs, true, measured.Timing.Count)
            : new(targets, Data.First.MedianMs + ((targets - 1) * Data.StepMs.Value), false, 0);
    }
}

/// <summary>防御の効果が付く時点。表示だけに使い、入力や発動は変えない。</summary>
public sealed class DefenseOnsetSet
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.defense-onsets.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly DefenseOnsetFile? file;
    private readonly Dictionary<uint, DefenseOnsetData> entries;

    private DefenseOnsetSet(DefenseOnsetFile? file, Dictionary<uint, DefenseOnsetData> entries, IReadOnlyList<string> issues)
    {
        this.file = file;
        this.entries = entries;
        Issues = issues;
    }

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<DefenseOnsetData> Entries => entries.Values;

    public IReadOnlyList<DefenseNotAdopted> NotAdopted => file?.NotAdopted ?? [];

    public static JsonSerializerOptions JsonOptions => Options;

    public static DefenseOnsetSet LoadEmbedded()
    {
        using var stream = typeof(DefenseOnsetSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある項目は使わず、理由を <see cref="Issues"/> に残す。</summary>
    public static DefenseOnsetSet Parse(string json)
    {
        DefenseOnsetFile? file;
        try
        {
            file = JsonSerializer.Deserialize<DefenseOnsetFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new(null, [], [$"防御の効果の開始のデータを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null, NotAdopted: not null, RequestToEffect: not null })
        {
            return new(null, [], ["防御の効果の開始のデータの schemaVersion に対応していないか、項目がない"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, DefenseOnsetData>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            var entry = group.First();
            var problem = Check(group.Count(), entry);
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

    /// <returns>データのない技では null。</returns>
    public DefenseOnsetInfo? Resolve(RawActionData raw, string? currentVersion)
    {
        if (file == null || !entries.TryGetValue(raw.ActionId, out var data))
        {
            return null;
        }

        var unverified = new List<DefenseOnsetCondition>();
        Add(DefenseOnsetCondition.GameVersion, currentVersion != file.GameVersion);
        Add(DefenseOnsetCondition.FewSamples, data.IsReference);
        Add(DefenseOnsetCondition.OtherZones, true);
        Add(DefenseOnsetCondition.ServerTime, true);
        Add(DefenseOnsetCondition.TargetOrder, data.StepMs > 0);
        Add(DefenseOnsetCondition.LastTargetComputed, data.Recipients == DefenseRecipients.Party && data.StepMs > 0
            && !data.Orders.Any(o => o.Order == 8 && o.Timing.Count >= DefenseOnsetInfo.MinimumMeasuredLast));
        Add(DefenseOnsetCondition.OtherMembers, data.Recipients == DefenseRecipients.Party && data.StepMs == null);
        return new(data, data.Raw == raw, file.GameVersion, currentVersion, file.PeriodMs, file.Source, file.RequestToEffect, unverified);

        void Add(DefenseOnsetCondition condition, bool applies)
        {
            if (applies) unverified.Add(condition);
        }
    }

    private static string? Check(int count, DefenseOnsetData e)
    {
        var defensive = e.DefensiveStatuses.ToList();
        return count > 1 ? "定義が重複している"
            : e.First is not { Count: > 0 } f || !(f.MinMs <= f.MedianMs && f.MedianMs <= f.MaxMs) ? "時刻の値が正しくない"
            : defensive.Count == 0 ? "防御の効果の状態がない"
            : defensive.Any(s => s.Onset != e.Onset) ? "防御の効果の付く時点がそろっていない"
            : e.Onset == DefenseOnsetKind.OnUse && f.MaxMs >= 60 ? "使用成立時の技なのに、付くまでに時間がかかっている"
            : e.Onset == DefenseOnsetKind.Delayed && f.MinMs < 60 ? "遅れて付く技なのに、使用と同時の記録がある"
            : e.Uses < 3 ? "記録が少なすぎる"
            : e.IsReference != (e.Uses < 10) ? "参考値の印が回数と合わない"
            : e.Orders.Zip(e.Orders.Skip(1)).Any(p => p.Second.Order != p.First.Order + 1) ? "対象の順番が飛んでいる"
            : e.StepMs is < 0 ? "1人ごとの遅れが負"
            : null;
    }
}
