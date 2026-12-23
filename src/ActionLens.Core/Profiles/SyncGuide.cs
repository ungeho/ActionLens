using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Profiles;

/// <summary>ContentFinderCondition の1行のうち、シンクの条件に関わる列(ゲームデータの値そのまま。意味の一部は未確認)。</summary>
/// <param name="ItemLevelSync">IL の上限。0 は、シートからは上限が分からない(「上限なし」と決めつけない)。</param>
/// <param name="ItemLevelRequired">突入に要る IL。</param>
/// <param name="AllowUndersized">少人数(規定の人数より少ない)で突入できるか。制限解除とは別の設定。</param>
/// <param name="AllowMinimumIL">「アイテムレベル下限」の設定で突入できるか。</param>
public sealed record DutySync(
    uint Id,
    uint ContentType,
    uint MemberType,
    int Level,
    int ItemLevelSync,
    int ItemLevelRequired,
    bool AllowUndersized,
    bool AllowMinimumIL,
    bool PvP);

public enum SyncTargetKind
{
    /// <summary>絶(ContentType 28)。</summary>
    Ultimate,

    /// <summary>異聞(ContentType 30 で少人数不可、突入 IL あり)。</summary>
    Criterion,

    /// <summary>異聞零式(ContentType 30 で少人数不可、突入 IL なし)。</summary>
    CriterionSavage,
}

public sealed record SyncTarget(DutySync Duty, SyncTargetKind Kind);

/// <summary>候補が対象と同じシンクになると考えた理由(どれも、能力値が同じになることは意味しない)。</summary>
public enum SyncMatchKind
{
    /// <summary>レベルシンクと IL の上限(<see cref="DutySync.ItemLevelSync"/>)が等しい。通常の IL シンク。</summary>
    SameItemLevelSync,

    /// <summary>「アイテムレベル下限」の設定ができ、突入 IL が対象の IL の上限と等しい。下限の設定が上限として働くかは未確認。</summary>
    MinimumItemLevel,

    /// <summary>
    /// IL の上限がシートになく(0)、レベルシンクの IL(ParamGrow)が対象の IL の上限と等しい。
    /// 制限解除とレベルシンクの設定で入るときの分岐(星霊間欠 ハーム島で Lv90・IL660 を確認)。
    /// </summary>
    LevelSyncOnly,
}

/// <summary>対象の情報が欠けていて、候補を出せない理由。</summary>
public enum SyncMissing
{
    /// <summary>IL の上限が 0(シートからは分からない。絶妖星乱舞など)。</summary>
    ItemLevelSyncUnknown,

    /// <summary>レベルシンクが 0。</summary>
    LevelUnknown,
}

/// <summary>同梱の対応の記録の状態(設計 13.3)。</summary>
public enum SyncRecordStatus
{
    /// <summary>対象と候補の両方で同じ装備・同じ食事でキャプチャし、能力値と武器の値がすべて一致した。</summary>
    Verified,

    /// <summary>利用者の報告(ActionLens は照合していない)。</summary>
    UserReported,

    /// <summary>未検証の候補(片方だけの確認、データの一致だけ)。</summary>
    Candidate,

    /// <summary>確かめて一致しなかった。</summary>
    Rejected,
}

/// <summary>能力値の区分ごとの再現の状態。</summary>
public enum SyncReproduction
{
    /// <summary>記録がない。</summary>
    NotRecorded,

    Unverified,
    Matches,

    /// <summary>違う疑い(測定から推測。対象の中の値とは比べていない)。</summary>
    SuspectedDifferent,

    Differs,
}

/// <summary>
/// コンテンツファインダーの入場の設定。null は記録がない(推定もしない)。
/// 表示の名前は Addon シート(制限解除 10008、レベルシンク状態での参加 12696、下限アイテムレベルでの参加 10010、超える力無効での参加 2266)から引く。
/// </summary>
public sealed record SyncEntry(bool? UnrestrictedParty, bool? LevelSync, bool? MinimumItemLevel, bool? SilenceEcho)
{
    /// <summary>Addon シートの行(表示の順)。</summary>
    public static IReadOnlyList<uint> AddonRows { get; } = [10008, 12696, 10010, 2266];

    public IReadOnlyList<bool?> Values => [UnrestrictedParty, LevelSync, MinimumItemLevel, SilenceEcho];
}

/// <summary>候補の場所で、実際に確かめたシンクの条件(個人情報は持たない)。</summary>
/// <param name="Party">入場の人数(solo など)。</param>
/// <param name="Entry">入場の設定。記録がなければ null。同じ場所でも設定の組み合わせごとに別の記録にする。</param>
/// <param name="LocationStatusIds">突入中に付いていた、場所に付く状態の ID(意味は断定しない)。</param>
public sealed record SyncObservation(
    uint Content,
    int Level,
    int ItemLevelCap,
    string Party,
    string GameVersion,
    string Date,
    IReadOnlyList<uint> LocationStatusIds,
    SyncReproduction MaxHpAndDefense,
    SyncEntry? Entry = null);

/// <summary>対象と候補の対応の記録。</summary>
/// <param name="Note">注記のキー(表示の言語のリソースで引く)。</param>
/// <param name="Match">この対応で使う一致の種類(入場の設定の組み合わせ)。</param>
public sealed record SyncPair(
    uint Target,
    uint Alternative,
    SyncRecordStatus Status,
    SyncReproduction HealingInputs,
    SyncReproduction MaxHpAndDefense,
    string? Note,
    SyncMatchKind Match = SyncMatchKind.SameItemLevelSync);

/// <summary>同梱の記録(sync-records.json)。</summary>
public sealed class SyncRecordSet
{
    private const string ResourceName = "ActionLens.Core.Data.sync-records.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public SyncRecordSet(IReadOnlyList<SyncObservation> observations, IReadOnlyList<SyncPair> pairs, IReadOnlyList<string> issues)
    {
        Observations = observations;
        Pairs = pairs;
        Issues = issues;
    }

    public static SyncRecordSet Empty { get; } = new([], [], []);

    public IReadOnlyList<SyncObservation> Observations { get; }

    public IReadOnlyList<SyncPair> Pairs { get; }

    public IReadOnlyList<string> Issues { get; }

    public static SyncRecordSet LoadEmbedded()
    {
        using var stream = typeof(SyncRecordSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソースがない: {ResourceName}");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>読めない記録は捨てて <see cref="Issues"/> に残す(推測で補わない)。</summary>
    public static SyncRecordSet Parse(string json)
    {
        RecordFile? file;
        try
        {
            file = JsonSerializer.Deserialize<RecordFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [], [$"JSON を読み込めない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: 1 })
        {
            return new([], [], [$"対応していない版: {file?.SchemaVersion}"]);
        }

        var issues = new List<string>();
        var observations = new List<SyncObservation>();
        foreach (var o in file.Observations ?? [])
        {
            if (o.Content == 0 || o.Level <= 0 || o.ItemLevelCap <= 0 || string.IsNullOrWhiteSpace(o.Party) || string.IsNullOrWhiteSpace(o.GameVersion))
            {
                issues.Add($"観測の記録が不完全: {o.Content}");
                continue;
            }

            // 同じ場所・同じ入場の設定(未記録も含めて同じ)で結果の違う記録は、どちらが正しいか決められない。
            if (observations.Any(x => x.Content == o.Content && Equals(x.Entry, o.Entry) && x.Party == o.Party
                && (x.Level, x.ItemLevelCap) != (o.Level, o.ItemLevelCap)))
            {
                issues.Add($"同じ入場の設定で結果の違う観測の記録がある: {o.Content}");
            }

            observations.Add(o with { LocationStatusIds = o.LocationStatusIds ?? [] });
        }

        var pairs = new List<SyncPair>();
        foreach (var p in file.Pairs ?? [])
        {
            if (p.Target == 0 || p.Alternative == 0 || p.Target == p.Alternative)
            {
                issues.Add($"対応の記録が不完全: {p.Target} → {p.Alternative}");
                continue;
            }

            if (p.Status == SyncRecordStatus.Verified
                && (p.HealingInputs != SyncReproduction.Matches || p.MaxHpAndDefense != SyncReproduction.Matches))
            {
                // 確認済みは、両方の区分が一致したときだけ(設計 13.3)。
                issues.Add($"確認済みなのに一致していない区分がある: {p.Target} → {p.Alternative}");
                pairs.Add(p with { Status = SyncRecordStatus.Candidate });
                continue;
            }

            pairs.Add(p);
        }

        return new(observations, pairs, issues);
    }

    private sealed record RecordFile(int SchemaVersion, List<SyncObservation>? Observations, List<SyncPair>? Pairs);
}

/// <summary>1つの候補。</summary>
/// <param name="SoloCandidate">少人数での突入ができる(データの値。習得状況などは見ていない)。</param>
/// <param name="VariantLike">ヴァリアントダンジョンの類(ContentType 30 で少人数可)。最大HP・防御に固有の補正が疑われる。</param>
/// <param name="Observation">候補の場所で確かめたシンクの条件。今のゲームデータと食い違うときは <see cref="ObservationOutdated"/>。</param>
/// <param name="Pair">対象との対応の記録。</param>
/// <param name="HealingInputs">回復・攻撃の計算に使う能力値の再現の状態。</param>
/// <param name="MaxHpAndDefense">最大HP・防御性能の再現の状態。</param>
/// <param name="MaxHpByAnalogy"><see cref="MaxHpAndDefense"/> が、ほかのヴァリアントダンジョンの観測からの類推(この場所では測っていない)。</param>
/// <param name="Entry">入場の設定。記録があれば記録の値、なければ一致の種類からの目安(<see cref="EntryRecorded"/> が false)。</param>
public sealed record SyncCandidate(
    DutySync Duty,
    SyncMatchKind Match,
    bool SoloCandidate,
    bool VariantLike,
    SyncObservation? Observation,
    bool ObservationOutdated,
    SyncPair? Pair,
    SyncReproduction HealingInputs,
    SyncReproduction MaxHpAndDefense,
    bool MaxHpByAnalogy,
    SyncEntry Entry,
    bool EntryRecorded);

public sealed record SyncGuideResult(SyncTarget Target, IReadOnlyList<SyncCandidate> Candidates, SyncMissing? Missing);

/// <summary>プロファイルのキャプチャ元と、選んだ攻略先の関係。</summary>
public enum CaptureSyncMatch
{
    /// <summary>攻略先そのものでキャプチャした。</summary>
    SameContent,

    /// <summary>レベルと IL の上限が一致(能力値の一致は未確認)。</summary>
    SyncMatches,

    SyncDiffers,

    /// <summary>キャプチャの記録か攻略先のデータが欠けていて、比べられない。</summary>
    Unknown,
}

/// <summary>
/// シンク条件の再現ガイド(設計 13)。絶・異聞・異聞零式と同じシンクになりうる場所を、ゲームデータから候補として出す。
/// 候補は保存しない(版ごとに計算する)。同梱の記録とは分けて示し、記録のない候補を確認済みとして扱わない。
/// </summary>
public static class SyncGuide
{
    public const uint UltimateContentType = 28;
    public const uint VariantCriterionContentType = 30;

    /// <summary>対象のコンテンツ(絶・異聞・異聞零式)。種類の判定は 2026.11.25 のデータで確かめた規則。</summary>
    public static IReadOnlyList<SyncTarget> Targets(IEnumerable<DutySync> duties) =>
    [
        .. duties.Where(d => !d.PvP && d.Level > 0).Select(d => Kind(d) is { } kind ? new SyncTarget(d, kind) : null).OfType<SyncTarget>()
            .OrderBy(t => t.Kind).ThenBy(t => t.Duty.Level).ThenBy(t => t.Duty.Id),
    ];

    public static SyncTargetKind? Kind(DutySync d) => d.ContentType switch
    {
        UltimateContentType => SyncTargetKind.Ultimate,
        VariantCriterionContentType when !d.AllowUndersized => d.ItemLevelRequired > 0 ? SyncTargetKind.Criterion : SyncTargetKind.CriterionSavage,
        _ => null,
    };

    /// <summary>候補を出す。</summary>
    /// <param name="levelItemLevel">レベルシンクの IL(ParamGrow の ItemLevelSync)。分からなければ null。</param>
    public static SyncGuideResult Find(SyncTarget target, IEnumerable<DutySync> duties, Func<int, int?> levelItemLevel, SyncRecordSet records)
    {
        var t = target.Duty;
        if (t.Level <= 0)
        {
            return new(target, [], SyncMissing.LevelUnknown);
        }

        if (t.ItemLevelSync <= 0)
        {
            return new(target, [], SyncMissing.ItemLevelSyncUnknown);
        }

        var levelIl = levelItemLevel(t.Level);
        var list = new List<SyncCandidate>();
        foreach (var d in duties)
        {
            if (d.Id == t.Id || d.PvP || d.Level != t.Level)
            {
                continue;
            }

            SyncMatchKind? match = d.ItemLevelSync == t.ItemLevelSync ? SyncMatchKind.SameItemLevelSync
                : d.ItemLevelSync == 0 && d.AllowMinimumIL && d.ItemLevelRequired == t.ItemLevelSync ? SyncMatchKind.MinimumItemLevel
                : d.ItemLevelSync == 0 && d.AllowUndersized && levelIl == t.ItemLevelSync ? SyncMatchKind.LevelSyncOnly
                : null;
            if (match is not { } kind)
            {
                continue;
            }

            list.Add(Candidate(t, d, kind, records));
        }

        return new(target, [.. list.OrderBy(Rank).ThenBy(c => c.Match).ThenBy(c => c.Duty.Id)], null);
    }

    /// <summary>
    /// プロファイルのキャプチャ元と攻略先を比べる(キャプチャ元を攻略先と見なさない)。
    /// 同じコンテンツでも、入場の設定でシンクが違えば一致としない。実効の上限が不確かなプロファイルは比べない。
    /// </summary>
    /// <param name="captureDuty">キャプチャ元のコンテンツ(下限アイテムレベルの判定の前に保存したものの確かめに使う)。</param>
    public static CaptureSyncMatch Compare(StatsProfile profile, DutySync target, DutySync? captureDuty)
    {
        var capture = profile.Conditions;
        var uncertain = profile.Weapon.SyncUncertain
            || capture.ItemLevelCapUncertain == true
            || capture.ItemLevelCapSource is ActionLens.Core.Healing.ItemLevelCapSource.MinimumItemLevelUnknown
                or ActionLens.Core.Healing.ItemLevelCapSource.MinimumItemLevelWithContentSync
                or ActionLens.Core.Healing.ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync
            || ProfileNaming.MayHaveMissedMinimumItemLevel(profile, captureDuty);
        if (uncertain || target.Level <= 0)
        {
            return CaptureSyncMatch.Unknown;
        }

        var same = capture.ContentFinderConditionId != 0 && capture.ContentFinderConditionId == target.Id;
        if (target.ItemLevelSync <= 0)
        {
            // 攻略先の上限がシートにない。攻略先そのものでキャプチャしたときだけ、レベルで判断する。
            return same && capture.Level == target.Level ? CaptureSyncMatch.SameContent : CaptureSyncMatch.Unknown;
        }

        if (capture.ItemLevelCap is not { } cap)
        {
            return CaptureSyncMatch.Unknown;
        }

        if (capture.Level != target.Level || cap != target.ItemLevelSync)
        {
            return CaptureSyncMatch.SyncDiffers;
        }

        return same ? CaptureSyncMatch.SameContent : CaptureSyncMatch.SyncMatches;
    }

    /// <summary>
    /// 一致の種類ごとの入場の設定の目安(記録のない候補に使う。確かめた値ではない)。
    /// 観測の記録を選ぶときは、ここで決まっている項目と食い違う記録を使わない(<see cref="ObservationFits"/>)。
    /// 超える力は能力値を変えうるので、常に「超える力無効での参加」を勧める。分からない項目は null。
    /// </summary>
    public static SyncEntry DefaultEntry(SyncMatchKind kind) => kind switch
    {
        // 万魔殿パンデモニウム零式:天獄編2 で、4つとも ON にしてソロで Lv90・IL635 になった(2026-12-22、ユーザーの実測)。
        SyncMatchKind.MinimumItemLevel => new(true, true, true, true),

        // 星霊間欠 ハーム島で、制限解除とレベルシンクで Lv90・IL660 になった(下限の設定なし)。
        SyncMatchKind.LevelSyncOnly => new(true, true, false, true),

        // 通常の IL シンク。制限解除で入ると IL シンクが外れるかは分からないので、制限解除は決めない。
        _ => new(null, null, false, true),
    };

    /// <summary>
    /// 観測の記録が、この一致の種類の入場の設定(<see cref="DefaultEntry"/> の決まっている項目)と食い違わないか。
    /// 記録した設定が1つでも違えば使わない(同じ場所・同じ IL でも、設定の違う記録を混同しない)。
    /// 記録のない項目は OFF とみなさず「未記録」として数える(<paramref name="unknown"/>)。
    /// ただし、その種類を決める項目(下限アイテムレベルでの参加、レベルシンクだけの一致ではレベルシンク状態での参加も)は、記録がなければ使わない。
    /// 入場の設定をまったく記録していない観測は、通常の IL シンクの記録としてだけ使う(未記録のまま表示する)。
    /// </summary>
    internal static bool ObservationFits(SyncObservation o, SyncMatchKind kind, out int unknown)
    {
        unknown = 0;

        // 制限解除でレベルシンクなしの入場は、シンクが働かない(通常の IL シンクの記録にしない)。
        if (o.Entry is { UnrestrictedParty: true, LevelSync: false })
        {
            return false;
        }

        var wanted = DefaultEntry(kind).Values;
        var recorded = o.Entry?.Values ?? [null, null, null, null];
        IReadOnlyList<int> defining = kind switch
        {
            SyncMatchKind.MinimumItemLevel => [2],
            SyncMatchKind.LevelSyncOnly => [1, 2],
            _ => [],
        };
        for (var i = 0; i < wanted.Count; i++)
        {
            if (wanted[i] is not { } want)
            {
                continue;
            }

            if (recorded[i] is not { } value)
            {
                if (defining.Contains(i))
                {
                    return false;
                }

                unknown++;
            }
            else if (value != want)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 候補の場所の観測を選ぶ。配列の並び順では決めない。
    /// 順: 今のゲームデータと合う、未記録の設定が少ない、新しい日付、新しいゲームバージョン。
    /// それでも並ぶ記録の結果(レベル、IL、最大HP・防御性能)が違えば、どれとも決めない(null)。
    /// </summary>
    internal static SyncObservation? SelectObservation(IEnumerable<SyncObservation> observations, DutySync d, SyncMatchKind kind, int expectedCap)
    {
        var ranked = observations
            .Where(o => o.Content == d.Id)
            .Select(o => (Observation: o, Fits: ObservationFits(o, kind, out var unknown), Unknown: unknown,
                Outdated: o.Level != d.Level || o.ItemLevelCap != expectedCap))
            .Where(x => x.Fits)
            .OrderBy(x => x.Outdated)
            .ThenBy(x => x.Unknown)
            .ThenByDescending(x => x.Observation.Date, StringComparer.Ordinal)
            .ThenByDescending(x => x.Observation.GameVersion, StringComparer.Ordinal)
            .ThenBy(x => EntryKey(x.Observation.Entry), StringComparer.Ordinal)
            .ToList();
        if (ranked.Count == 0)
        {
            return null;
        }

        var best = ranked[0];
        var tied = ranked.TakeWhile(x => x.Outdated == best.Outdated && x.Unknown == best.Unknown
            && x.Observation.Date == best.Observation.Date && x.Observation.GameVersion == best.Observation.GameVersion);
        return tied.Any(x => (x.Observation.Level, x.Observation.ItemLevelCap, x.Observation.MaxHpAndDefense)
            != (best.Observation.Level, best.Observation.ItemLevelCap, best.Observation.MaxHpAndDefense))
            ? null
            : best.Observation;
    }

    private static string EntryKey(SyncEntry? e) =>
        e == null ? "-" : string.Concat(e.Values.Select(v => v switch { true => '1', false => '0', null => '-' }));

    private static SyncCandidate Candidate(DutySync target, DutySync d, SyncMatchKind kind, SyncRecordSet records)
    {
        var expectedCap = kind switch
        {
            SyncMatchKind.MinimumItemLevel => d.ItemLevelRequired,
            SyncMatchKind.LevelSyncOnly => target.ItemLevelSync,
            _ => d.ItemLevelSync,
        };
        var observation = SelectObservation(records.Observations, d, kind, expectedCap);
        var outdated = observation != null && (observation.Level != d.Level || observation.ItemLevelCap != expectedCap);
        var pair = records.Pairs.FirstOrDefault(p => p.Target == target.Id && p.Alternative == d.Id && p.Match == kind);
        var variant = d.ContentType == VariantCriterionContentType && d.AllowUndersized;

        var healing = pair?.HealingInputs ?? SyncReproduction.NotRecorded;
        var maxHp = pair?.MaxHpAndDefense ?? (observation is { } o && !outdated ? o.MaxHpAndDefense : SyncReproduction.NotRecorded);
        var analogy = false;
        if (maxHp == SyncReproduction.NotRecorded && variant)
        {
            maxHp = SyncReproduction.SuspectedDifferent;
            analogy = true;
        }

        var recorded = observation is { Entry: { } e } && !outdated;
        return new(
            d, kind, d.AllowUndersized, variant, observation, outdated, pair, healing, maxHp, analogy,
            recorded ? observation!.Entry! : DefaultEntry(kind), recorded);
    }

    /// <summary>
    /// 並び順: 記録の状態、次に最大HP・防御性能の補正が疑われない場所を先に(ヴァリアントダンジョンなど特殊な補正のある場所は後ろ)。
    /// </summary>
    private static int Rank(SyncCandidate c) =>
        (c.Pair is { Status: SyncRecordStatus.Verified } ? 0
        : c.Pair is { Status: SyncRecordStatus.UserReported } ? 2
        : c.Pair is { Status: SyncRecordStatus.Candidate } ? 4
        : c.Observation != null && !c.ObservationOutdated ? 6
        : c.SoloCandidate ? 8
        : c.Pair is { Status: SyncRecordStatus.Rejected } ? 12
        : 10) + (c.MaxHpAndDefense is SyncReproduction.SuspectedDifferent or SyncReproduction.Differs ? 1 : 0);
}
