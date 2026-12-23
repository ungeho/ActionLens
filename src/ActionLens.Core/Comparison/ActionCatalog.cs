// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;

namespace ActionLens.Core.Comparison;

/// <summary>比較に使う、アクション1件のゲームデータ。</summary>
/// <param name="EnglishName">説明文が参照するアクション名と照合するために使う。表示には使わない。</param>
/// <param name="RequiredLevel">習得レベル(Action.ClassJobLevel)。</param>
/// <param name="UnlockLink">0 以外なら、レベルのほかにジョブクエスト等の習得条件がある。</param>
/// <param name="Recast100ms">シートの値(Action.Recast100ms)。<see cref="CooldownGroup"/> の時間なので、GCD の技では GCD の間隔、
/// 固有のリキャストを持つ技ではその時間(チャージ式ならチャージ1回の回復時間)を表す。</param>
/// <param name="AdditionalCooldownGroup">2つ目のリキャストグループ(Action.AdditionalCooldownGroup)。58 なら、固有のリキャストに加えて GCD も消費する。</param>
/// <param name="MaxCharges">最大チャージ数(Action.MaxCharges)。チャージ式でなければ 0。</param>
public sealed record ActionFacts(
    uint Id,
    string EnglishName,
    string EnglishDescription,
    int RequiredLevel,
    int Cast100ms,
    int Recast100ms,
    int CooldownGroup,
    uint UnlockLink,
    RawActionData Area,
    int AdditionalCooldownGroup = 0,
    int MaxCharges = 0)
{
    /// <summary>アクションの分類。速度の補正で、どちらの速度を使うかを決める。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ActionKind Kind { get; init; }

    /// <summary>使えるクラス・ジョブ(ClassJobCategory)。分からなければ null。</summary>
    [JsonIgnore]
    public IReadOnlySet<int>? UsableJobs { get; init; }

    /// <summary>GCD を共有するアクションのリキャストグループ。</summary>
    public const int GlobalCooldownGroup = 58;

    /// <summary>
    /// GCD グループの基礎の間隔(2.5秒)。固有のリキャストを持ち、GCD も消費する技の GCD の間隔は、シートに列がないので、この値とみなす(推定)。
    /// </summary>
    public const int BaseGcdRecast100ms = 25;

    /// <summary>GCD を消費するか。リキャストグループと2つ目のリキャストグループの、どちらかが GCD なら消費する。</summary>
    [JsonIgnore]
    public bool ConsumesGcd => CooldownGroup == GlobalCooldownGroup || AdditionalCooldownGroup == GlobalCooldownGroup;

    /// <summary>GCD の間隔の基礎値(100ミリ秒単位)。GCD を消費しなければ null。</summary>
    [JsonIgnore]
    public int? GcdRecast100ms =>
        CooldownGroup == GlobalCooldownGroup ? Recast100ms
        : AdditionalCooldownGroup == GlobalCooldownGroup ? BaseGcdRecast100ms
        : null;

    /// <summary>GCD とは別の、技固有のリキャスト(チャージ式ならチャージ1回の回復時間)。GCD グループの技やリキャストのない技では null。</summary>
    [JsonIgnore]
    public int? OwnRecast100ms => CooldownGroup is not (GlobalCooldownGroup or 0) ? Recast100ms : null;

    /// <summary>現在のリキャスト(ゲームから読んだ値)が、GCD の間隔を表すか。固有のリキャストを持つ技では、読める値は固有のリキャスト。</summary>
    [JsonIgnore]
    public bool RecastIsGcd => CooldownGroup == GlobalCooldownGroup;
}

/// <summary>ゲームデータからアクションを引く。プラグインでは Lumina、テストでは固定データが実装する。</summary>
public interface IActionCatalog
{
    ActionFacts? Find(uint actionId);
}

/// <summary>比較の前提になる、現在の状態。</summary>
/// <param name="Level">有効レベル(レベルシンク後)。</param>
/// <param name="IsUnlocked">習得済みか。判定できなければ null を返す。</param>
public sealed record ComparisonContext(int ClassJobId, int Level, Func<uint, bool?> IsUnlocked)
{
    /// <summary>特性などを反映した現在のリキャスト(ミリ秒)。読めなければ null を返す。</summary>
    public Func<uint, int?> CurrentRecastMs { get; init; } = _ => null;

    public static ComparisonContext ForLevel(int classJobId, int level) => new(classJobId, level, _ => null);
}

/// <summary>解析結果を、アクション・ジョブ・レベルごとに保持する。</summary>
/// <param name="hitTotals">多段攻撃の個別の例外。省略すると、埋め込みのデータを使う。</param>
public sealed class PotencyRepository(IActionCatalog catalog, HitTotalSet? hitTotals = null)
{
    private readonly HitTotalSet hitTotals = hitTotals ?? HitTotalSet.LoadEmbedded();
    private readonly Dictionary<(uint Id, int Job, int Level), PotencyProfile?> cache = [];

    public IActionCatalog Catalog => catalog;

    public PotencyProfile? Get(uint actionId, int classJobId, int level)
    {
        var key = (actionId, classJobId, level);
        if (!cache.TryGetValue(key, out var profile))
        {
            profile = catalog.Find(actionId) is { } facts
                ? WithGrantedHits(PotencyParser.Parse(actionId, facts.EnglishDescription, classJobId, level, hitTotals.Find(actionId)), facts, classJobId, level)
                : null;
            cache[key] = profile;
        }

        return profile;
    }

    /// <summary>
    /// 別のアクションの効果中に攻撃回数が変わる技(<see cref="HitTotalSet.Grants"/>)に、効果中の値を加える。
    /// 効果のアクションを習得するレベルで、その説明文が「{技の英語名} will strike the selected target {回数} times」と書く場合だけ加える。
    /// 1回あたりの威力は、技の無条件の直接攻撃の威力。それが1つに決まらないか、すでに多段攻撃なら、回数を掛けずに加えない。
    /// </summary>
    private PotencyProfile WithGrantedHits(PotencyProfile profile, ActionFacts facts, int classJobId, int level)
    {
        var added = new List<PotencyComponent>();
        foreach (var grant in hitTotals.GrantsFor(facts.Id))
        {
            if (catalog.Find(grant.SourceActionId) is not { } source || source.RequiredLevel > level
                || Get(grant.SourceActionId, classJobId, level) is not { } effect
                || Regex.Match(effect.EvaluatedDescription, $@"[^.\n]*\b{Regex.Escape(facts.EnglishName)} will strike the selected target {PotencyParser.CountWord(grant.Hits)} times[^.\n]*") is not { Success: true } sentence
                || profile.FindPrimary(PotencyKind.Damage) is not { Hits: 1, HitsInTotal: null, GrantedByActionId: null } primary)
            {
                continue;
            }

            added.Add(primary with
            {
                Hits = grant.Hits,
                Condition = new(PotencyConditionKind.State, source.EnglishName),
                GrantedByActionId = source.Id,
                SourceLine = sentence.Value.Trim(),
            });
        }

        return added.Count == 0 ? profile : profile with { Components = [.. profile.Components, .. added] };
    }
}
