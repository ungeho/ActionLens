// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Ranges;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Diagnostics;

/// <summary>アクション1件の診断情報をJSONにする。</summary>
/// <remarks>
/// キャラクター名、ワールド名、アカウントなど、個人を特定できる情報は入力として受け取らない。
/// バージョン2で、性能解析と比較の根拠(<see cref="ActionDiagnosticReport.Performance"/>)を加えた。
/// バージョン3で、射程の解決結果(<see cref="ActionDiagnosticReport.Range"/>)を加えた。既存の項目は変えていない。
/// バージョン4で、着弾と継続効果(performance.timeline)を加えた。components にあった、一律3秒と仮定した回数と合計
/// (assumedTickSeconds、maximumTicks、maximumPeriodicTotal)は、実測と矛盾する技があるので取り除いた。
/// バージョン5で、HP回復量とバリア量の推定(performance.healing)を加えた。既存の項目は変えていない。
/// バージョン6で、比較の根拠(basis)と、条件付きの威力での結果(variants)を performance.comparisons に加えた。既存の項目は変えていない。
/// バージョン9で、効果適用遅延(applicationDelay)を加えた。既存の項目は変えていない。
/// バージョン10で、移動の時刻と停止位置(movementTiming)を加えた。既存の項目は変えていない。
/// バージョン11で、movementTiming に移動先の決まり方(destination)、移動距離、指定した位置との差などを加えた。関係しない値は null になる。
/// バージョン12で、applicationDelay に、標準で表示する技かどうかと根拠(priority)を加えた。既存の項目は変えていない。
/// バージョン13で、カウントダウン0秒に着弾させる目安と根拠(countdownAim)を加えた。既存の項目は変えていない。測定していない技では null。
/// バージョン14で、防御の効果が付く時点と根拠(defenseOnset)を加えた。既存の項目は変えていない。データのない技では null。
/// バージョン15で、比較に1次式の判定(linear)、比べ方(scope)、組の種類(pairing)、補足(notes)を加え、手順に GCD の消費・GCD の間隔・
/// 固有のリキャスト・チャージ数・主対象と追加対象の値を加えた。対象数ごとの値(rows)は8行から16行に増やした。
/// コンボの手順に固有のリキャスト(ownRecast100ms)を加え、recast100ms を GCD の間隔の基礎値にした(固有のリキャストを持つ技では 2.5秒とみなす)。
/// バージョン16で、比較に実戦向けの比較(practical。リキャスト短縮、継続ダメージ)を加えた。ルールに指定のない比較には出力しない。
/// バージョン17で、実戦向けの比較に効果中の比較(stateVariants。状態と両側の威力)を、コンボの比較にゲージを含めた比較(gauge)を加えた。
/// どちらもルールに指定のない比較には出力しない。既存の項目は変えていない。
/// バージョン18で、実戦向けの比較に派生技の比較(followUp)と条件付きの追加攻撃(extras)を、継続ダメージに推定の回数(estimatedTicks、guaranteedTicks、
/// upperFirstHigher)を、ゲージを含めた比較に消費技の種類(spenderKind)、条件付きの追加攻撃(extras、extraUnresolved)を加えた。
/// 僅差を示すルールでは、実戦向けの比較の場合とゲージを含めた比較に、僅差の対象数(nearTieTargets)を加えた。既存の項目は変えていない。
/// バージョン19で、威力の値(components)に、効果中に攻撃回数が変わる値の効果のアクション(grantedByActionId)と、直接効果の主対象への1回の使用の合計
/// (mainTargetTotal。1回分×攻撃回数)を加えた。乱れ撃ちの効果中のリフルジェントアローなどの値が、components に状態の条件付きで加わる。既存の項目は変えていない。
/// バージョン20で、通常の範囲攻撃を 1.00 とした相対威力(performance.relative。対象数ごとの値、1次式、比べ方、時間の根拠、前提と制約)を加えた。
/// 対象のルールがない技では空。効果中の比較の状態(practical の state)に、状態を付与するアクション(source)が加わった。既存の項目は変えていない。
/// バージョン21で、相対威力に、基準のコンボ1周(baselineCombo)、直前に使う必要がある技(after)、倍率に含めない追加攻撃(omitted)、条件付きの威力の場合(kind が conditional)とその条件(condition)を加えた。
/// 基準がコンボのとき、baselinePerUse は1GCDの平均で、baselineActionId は1手目。既存の項目は変えていない。
/// バージョン22で、相対威力に、属性状態の中での比較の補正と行動時間の内訳(state。属性、スタック数、出典の特性、補正、詠唱時間)と、最大より少ないスタック数での結果(lowerStacks。同じ形)を加えた。元の結果は最大スタックの値。
/// state があるとき、baselinePerUse と場合ごとの合計は補正を掛けた値で、directMain・directAdditional・perTick は説明文の威力のまま。ほかの技では null。既存の項目は変えていない。
/// バージョン23で、相対威力に、自身ではなく別の存在が攻撃する技の種類・補正の概算(比べた自身の状態 condition を含む)・根拠(pet)、指示で実行される攻撃(orderedActionId)、自動的に続く攻撃の内訳(場合の hits)を加えた。
/// pet があるときの倍率は説明文の威力の比で、概算は掛けていない。既存の項目は変えていない。
/// バージョン24で、継続効果の速度補正後の相当威力(performance.speed。使った能力値と根拠、計算しない理由、倍率、1回あたりの値、合計。
/// status は、確定・暫定・補正なし・未検証による保留・条件による対象外の区別。確定していないときは、ありうる規則と倍率を candidates に入れる)と、
/// HP回復量の推定に、スキルスピード(healing.stats.skillSpeed)、能力値を使えない理由(healing.stats.notApplicable)、掛けた速度の倍率(speedFactor)を加えた。
/// 物理職の healing.stats.speed は、スキルスピードからスペルスピードに変わった。今のジョブ・レベルで使えない技のHP回復量は、推定しない。ほかの既存の項目は変えていない。
/// </remarks>
public static class ActionDiagnostics
{
    public const int SchemaVersion = 24;

    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static ActionDiagnosticReport Create(
        string gameVersion, string pluginVersion, string actionName, ActionTooltipInfo info, ActionAreaInfo area,
        PerformanceInfo? performance = null, ActionRangeInfo? range = null, ApplicationDelayInfo? delay = null,
        MovementTimingInfo? movement = null, DelayPriority? delayPriority = null, CountdownAimInfo? countdownAim = null,
        DefenseOnsetInfo? defenseOnset = null) =>
        new(
            SchemaVersion,
            gameVersion,
            pluginVersion,
            new(info.DisplayedActionId, actionName, info.AgentActionId, info.AgentOriginalId, info.AgentAdjustedId, info.ManagerAdjustedId),
            new(info.EffectiveLevel, info.IsLevelSynced),
            AreaDiagnostic.From(area),
            performance == null ? null : PerformanceDiagnostic.From(performance),
            range,
            delay == null ? null : DelayDiagnostic.Create(delay, delayPriority),
            movement == null ? null : MovementDiagnostic.Create(movement),
            countdownAim == null ? null : CountdownAimDiagnostic.Create(countdownAim),
            defenseOnset == null ? null : DefenseOnsetDiagnostic.Create(defenseOnset));

    public static string ToJson(ActionDiagnosticReport report) => JsonSerializer.Serialize(report, JsonOptions);
}

public sealed record ActionDiagnosticReport(
    int SchemaVersion,
    string GameVersion,
    string PluginVersion,
    ActionIdentity Action,
    LevelState Level,
    AreaDiagnostic Area,
    PerformanceDiagnostic? Performance,
    ActionRangeInfo? Range,
    DelayDiagnostic? ApplicationDelay,
    MovementDiagnostic? MovementTiming,
    CountdownAimDiagnostic? CountdownAim,
    DefenseOnsetDiagnostic? DefenseOnset);

/// <param name="AgentAdjustedId">AgentActionDetail.AdjustedId の生の値。0 を「アップグレードなし」とは解釈しない。</param>
/// <param name="ManagerAdjustedId">ActionManager.GetAdjustedActionId の結果。</param>
public sealed record ActionIdentity(
    uint Id, string Name, uint AgentActionId, uint AgentOriginalId, uint AgentAdjustedId, uint? ManagerAdjustedId);

public sealed record LevelState(int? Effective, bool IsSynced);

public sealed record AreaDiagnostic(
    RawActionData Raw,
    AreaCategory Category,
    EffectDiagnostic DataOnly,
    IReadOnlyList<EffectDiagnostic> Effects,
    CorrectionState CorrectionState,
    IReadOnlyList<CorrectionDiagnostic> Corrections,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> CorrectionErrors)
{
    public static AreaDiagnostic From(ActionAreaInfo area) => new(
        area.Raw,
        area.Category,
        EffectDiagnostic.From(area.DataOnly),
        area.Effects.Select(EffectDiagnostic.From).ToList(),
        area.CorrectionState,
        area.Corrections.Select(c => new CorrectionDiagnostic(
            c.EffectKey, c.Correction.Field, c.OriginalValue, c.CorrectedValue,
            c.Correction.Reason, c.Correction.Verification, c.Correction.Source, c.Correction.GameVersion)).ToList(),
        area.Unresolved,
        area.CorrectionErrors);
}

/// <summary>寸法の null は「不明」または「この形状では使わない」。不明なものは Missing に入る。</summary>
public sealed record EffectDiagnostic(
    string Key,
    AreaShape Shape,
    EffectOrigin Origin,
    float? Radius,
    float? Length,
    float? Width,
    float? ConeAngle,
    float? InnerRadius,
    float? OuterRadius,
    AreaNote Note,
    uint? RelatedActionId,
    IReadOnlyList<AreaField> Missing,
    IReadOnlyList<AreaField> Unverified)
{
    public static EffectDiagnostic From(AreaEffect e) => new(
        e.Key, e.Shape, e.Origin, e.Radius, e.Length, e.Width, e.ConeAngle, e.InnerRadius, e.OuterRadius,
        e.Note, e.RelatedActionId, e.MissingFields, e.UnverifiedFields);
}

public sealed record CorrectionDiagnostic(
    string EffectKey,
    AreaField Field,
    string? OriginalValue,
    string? CorrectedValue,
    string Reason,
    VerificationStatus Verification,
    string Source,
    string GameVersion);
