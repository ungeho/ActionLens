// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Timing;

/// <summary>効果適用遅延を、どの技の Tooltip に表示するか。設定に数値で保存するので、値を変えない。</summary>
public enum DelayDisplayScope
{
    /// <summary>重要な技(<see cref="DelayPriority.IsImportant"/>)だけ。</summary>
    Important = 0,

    /// <summary>固定値を採用した、すべての技。</summary>
    AllMeasured = 1,

    Hidden = 2,
}

public static class DelayDisplayScopes
{
    /// <summary>この設定項目ができた設定のバージョン。</summary>
    public const int IntroducedInVersion = 3;

    /// <summary>設定を読み込んだときの値を決める。</summary>
    /// <param name="version">読み込んだ設定のバージョン。</param>
    /// <param name="legacyShow">以前の「表示する」の値。遅延の表示がなかったころの設定では null。</param>
    /// <param name="current">読み込んだ設定の、この項目の値。以前の設定にはないので、そのときは使わない。</param>
    public static DelayDisplayScope Migrate(int version, bool? legacyShow, DelayDisplayScope current) =>
        version >= IntroducedInVersion ? (Enum.IsDefined(current) ? current : DelayDisplayScope.Important)
        : legacyShow == false ? DelayDisplayScope.Hidden
        : DelayDisplayScope.Important;
}

/// <summary>標準で遅延を表示する理由。</summary>
public enum DelayPriorityCategory
{
    TankRanged,

    /// <summary>被ダメージの軽減。</summary>
    DamageTakenDown,

    /// <summary>敵の与ダメージの低下。</summary>
    EnemyDamageDown,
    Barrier,

    /// <summary>無敵。ダメージは受けるが倒れないものも含む。</summary>
    Invulnerability,
}

/// <param name="Kind">説明文から見つけた効果。例外データによるものは null。</param>
/// <param name="IsConditional">コンボの成立時など、条件を満たしたときだけ出る効果か。</param>
/// <param name="Evidence">根拠になった英語の説明文。</param>
public sealed record DelayPriorityReason(
    DelayPriorityCategory Category, EffectKind? Kind, EffectRecipient? Recipient, bool IsConditional, string Evidence);

/// <param name="Reasons">標準で表示する理由。なければ、標準の表示の対象ではない。</param>
/// <param name="HasUnverifiedEffectTimes">
/// 防御の効果のほかにも効果があるか。遅延は EffectResult までの1つの値なので、それぞれの効果が付く時刻は分からない。
/// </param>
/// <param name="IsDescriptionAvailable">説明文を調べられたか。調べられないときは、例外データだけで決める。</param>
public sealed record DelayPriority(IReadOnlyList<DelayPriorityReason> Reasons, bool HasUnverifiedEffectTimes, bool IsDescriptionAvailable)
{
    public bool IsImportant => Reasons.Count > 0;
}

/// <summary>説明文の効果の分類だけでは決められない技。</summary>
/// <param name="Evidence">説明文にあるはずの文言。tools/ActionEffectReport が確かめる。</param>
public sealed record DelayPriorityEntry(
    uint ActionId, string NameJa, string NameEn, DelayPriorityCategory Category, string Evidence, string Reason);

public sealed record DelayPriorityFile
{
    public required int SchemaVersion { get; init; }

    public required string GameVersion { get; init; }

    public required IReadOnlyList<DelayPriorityEntry> Actions { get; init; }
}

/// <summary>遅延を標準で表示する技を決める。遅延の値があるかどうかは見ない。</summary>
/// <remarks>
/// 表示しているレベルの説明文から見つけた効果の種類(<see cref="EffectKind"/>)で決める。
/// 色分けの分類(<see cref="EffectCategory"/>)では、バリアが回復に入り、最大HPの上昇なども防御に入るので使わない。
/// </remarks>
public sealed class DelayPrioritySet
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.delay-priority.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Dictionary<uint, DelayPriorityEntry> entries;

    private DelayPrioritySet(Dictionary<uint, DelayPriorityEntry> entries, IReadOnlyList<string> issues)
    {
        this.entries = entries;
        Issues = issues;
    }

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<DelayPriorityEntry> Entries => entries.Values;

    public static DelayPrioritySet LoadEmbedded()
    {
        using var stream = typeof(DelayPrioritySet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static DelayPrioritySet Parse(string json)
    {
        DelayPriorityFile? file;
        try
        {
            file = JsonSerializer.Deserialize<DelayPriorityFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [$"遅延を表示する技のデータを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null })
        {
            return new([], ["遅延を表示する技のデータの schemaVersion に対応していないか、項目がない"]);
        }

        var groups = file.Actions.GroupBy(a => a.ActionId).ToList();
        return new(
            groups.Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First()),
            groups.Where(g => g.Count() > 1).Select(g => $"Action {g.Key}: 定義が重複している").ToList());
    }

    /// <summary>防御の効果なら、その分類。最大HPの上昇、かばう、回避、行動妨害の無効などは含まない。</summary>
    public static DelayPriorityCategory? Of(EffectKind kind) => kind switch
    {
        EffectKind.DamageTakenDown => DelayPriorityCategory.DamageTakenDown,
        EffectKind.EnemyDamageDown => DelayPriorityCategory.EnemyDamageDown,
        EffectKind.Barrier => DelayPriorityCategory.Barrier,
        EffectKind.Invulnerability or EffectKind.DeathPrevention => DelayPriorityCategory.Invulnerability,
        _ => null,
    };

    /// <param name="profile">表示しているレベルの説明文の解析結果。</param>
    public DelayPriority Classify(uint actionId, PotencyProfile? profile) =>
        Classify(actionId, profile is { RawDescription.Length: > 0 } ? EffectClassifier.Detect(profile) : null);

    /// <param name="effects">説明文から見つけた、このアクション自身の効果。後続のアクションの効果は含めない。</param>
    public DelayPriority Classify(uint actionId, IReadOnlyList<DetectedEffect>? effects)
    {
        var reasons = new List<DelayPriorityReason>();
        if (entries.TryGetValue(actionId, out var entry))
        {
            reasons.Add(new(entry.Category, null, null, false, entry.Evidence));
        }

        foreach (var effect in effects ?? [])
        {
            if (Of(effect.Kind) is { } category)
            {
                reasons.Add(new(category, effect.Kind, effect.Recipient, effect.IsConditional, effect.SourceText));
            }
        }

        var isDefensive = reasons.Any(r => r.Category != DelayPriorityCategory.TankRanged);
        return new(reasons, isDefensive && effects is { Count: > 1 }, effects != null);
    }
}
