// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Speed;

/// <summary>速度の倍率の式と、どちらの速度を使うかの規則。</summary>
/// <remarks>
/// 着弾、設置時の tick、設置後の周期の tick、範囲から付与される状態、付与型、構え続ける効果を分け、同じ規則だと仮定しない。
/// 測定した技の根拠は <see cref="HealModelSet.SpeedMeasurements"/> が持つ。経緯と資料は docs/継続効果の速度補正.md。
/// </remarks>
public static class SpeedRules
{
    private const string Official = "BaseParam の説明文";

    /// <summary>
    /// 継続回復に効く速度。物理職も含めて、常にスペルスピード。
    /// 公式の説明では、継続回復に影響するのはスペルスピードだけで、スキルスピードの説明に継続回復はない。
    /// 物理職では実測していないので確定とせず、暫定(<see cref="SpeedStatus.Provisional"/>)として扱う。
    /// </summary>
    public const SpeedStat HealOverTime = SpeedStat.SpellSpeed;

    /// <summary>1 + ⌊130 × (速度 − 基準値) ÷ 除数⌋ ÷ 1000。基準値より低い速度では、補正なし(1倍)とする。</summary>
    public static decimal Multiplier(int speed, int sub, int divisor) =>
        1 + (decimal.Floor(130m * Math.Max(0, speed - sub) / divisor) / 1000);

    /// <summary>そのレベルの基準値と除数での倍率。表にないレベルでは null。</summary>
    public static decimal? Multiplier(int speed, int level) =>
        LevelParameters.Find(level) is { } row ? Multiplier(speed, row.Sub, row.Divisor) : null;

    /// <summary>tick に効く速度を決める。根拠が食い違うもの、測定も資料もないものは決めない。</summary>
    /// <param name="measured">この技の、この種類の tick の測定。なければ null。</param>
    public static SpeedReference Resolve(PotencyKind kind, ActionKind action, MainStatKind mainStat, EffectOrigin origin, SpeedMeasurement? measured, int level)
    {
        SpeedReference Use(SpeedStat stat, ValueBasis basis, string source) =>
            new(origin, basis == ValueBasis.Assumed ? SpeedStatus.Provisional : SpeedStatus.Applied, stat, basis, source, null);

        if (origin == EffectOrigin.Direct)
        {
            // 測定した技だけを実測とする。ほかの着弾は、公式の説明が継続効果にだけ触れていることによる。
            return measured != null && measured.Level == level
                ? None(origin, SpeedUnavailableReason.Direct) with { Basis = ValueBasis.Measured, Source = $"{measured.Source}(Lv{measured.Level})。速度を掛けない値と合い、掛けた値とは合わない" }
                : None(origin, SpeedUnavailableReason.Direct) with { Basis = ValueBasis.PublicSource, Source = Official + "と公開資料。この技の着弾は、このレベルでは、速度の有無を区別できる条件で測定していない" };
        }

        if (origin == EffectOrigin.ChanneledTick)
        {
            return None(origin, SpeedUnavailableReason.Channeled);
        }

        var magic = CharacterStatRules.UsesMagic(mainStat);
        if (kind == PotencyKind.HealOverTime)
        {
            if (measured != null)
            {
                return measured.Level == level
                    ? Use(HealOverTime, ValueBasis.Measured, measured.Source + "。この倍率と矛盾しない")
                    : Use(HealOverTime, ValueBasis.PublicSource, $"{Official}と公開資料。この技は Lv{measured.Level} でだけ測定した({measured.Source})");
            }

            if (origin == EffectOrigin.PlacementTick)
            {
                return None(origin, SpeedUnavailableReason.PlacementTick);
            }

            var note = origin switch
            {
                EffectOrigin.GroundTick => "。設置型のこの技は測定していない",
                EffectOrigin.AreaGrantedTick => "。範囲から付与される状態で、この種類は測定していない",
                _ => "。この技は測定していない",
            };
            return magic
                ? Use(HealOverTime, ValueBasis.PublicSource, Official + "と公開資料" + note)
                : Use(HealOverTime, ValueBasis.Assumed, Official + "と Spell Speed の Wiki。物理職では実測していないので、暫定");
        }

        if (action == ActionKind.Ability && !magic)
        {
            return None(origin, SpeedUnavailableReason.AbilityDamage);
        }

        if (origin == EffectOrigin.PlacementTick)
        {
            return None(origin, SpeedUnavailableReason.PlacementTick);
        }

        var unmeasured = origin == EffectOrigin.AttachedTick ? "。ゲーム内では測定していない" : "。設置型の継続ダメージは、ゲーム内では測定していない";
        return action switch
        {
            ActionKind.Weaponskill => Use(SpeedStat.SkillSpeed, ValueBasis.PublicSource, Official + "と公開資料" + unmeasured),
            ActionKind.Spell => Use(SpeedStat.SpellSpeed, ValueBasis.PublicSource, Official + "と公開資料" + unmeasured),
            ActionKind.Ability => Use(SpeedStat.SpellSpeed, ValueBasis.PublicSource, "公開資料" + unmeasured),
            _ => None(origin, SpeedUnavailableReason.UnknownKind),
        };
    }

    public static SpeedReference None(EffectOrigin origin, SpeedUnavailableReason reason) => new(origin, StatusOf(reason), null, null, string.Empty, reason);

    /// <summary>「効かない」「未検証」「計算の対象外」を分ける。</summary>
    public static SpeedStatus StatusOf(SpeedUnavailableReason reason) => reason switch
    {
        SpeedUnavailableReason.Direct => SpeedStatus.NotAffected,
        SpeedUnavailableReason.StatsUnavailable or SpeedUnavailableReason.OtherJob or SpeedUnavailableReason.AboveLevel or SpeedUnavailableReason.LimitedJob
            => SpeedStatus.NotEvaluated,
        _ => SpeedStatus.Pending,
    };

    /// <summary>確定していない規則の候補と、それを支える資料。資料の数で優劣は付けない。</summary>
    public static IReadOnlyList<(SpeedStat? Stat, string Source)> Candidates(SpeedReference reference, PotencyKind kind) => reference switch
    {
        { Status: SpeedStatus.Provisional } =>
        [
            (SpeedStat.SpellSpeed, "公式の説明、Spell Speed の Wiki。測定値はない"), (SpeedStat.SkillSpeed, "継続回復についての資料はない。ジョブの速度が効く可能性"),
            (null, "資料はない"),
        ],
        { Reason: SpeedUnavailableReason.AbilityDamage } =>
        [
            (SpeedStat.SkillSpeed, "The Balance(ソルトアース)、Skill Speed の Wiki、Amas-FF14-Combat-Sim。測定値はない"), (SpeedStat.SpellSpeed, "xiv-gear-planner。測定値はない"),
            (null, "公式の説明に、アビリティの継続ダメージの記載がない"),
        ],
        { Reason: SpeedUnavailableReason.Channeled } =>
        [
            (SpeedStat.SkillSpeed, kind == PotencyKind.DamageOverTime ? "Amas-FF14-Combat-Sim(フレイムスロアー)。測定値はない" : "資料はない"),
            (SpeedStat.SpellSpeed, kind == PotencyKind.HealOverTime ? "公式の説明(継続回復の一般の説明)" : "資料はない"), (null, "資料はない"),
        ],
        { Reason: SpeedUnavailableReason.PlacementTick } => [(HealOverTime, "ほかの技の実測。この技には当てはめない"), (null, "資料はない")],
        _ => [],
    };
}

/// <summary>1つの効果に、どの能力値から求めた、何倍の補正を掛けるかの判定。相当威力の表示とHP換算の両方が、これだけを使う。</summary>
public sealed class SpeedEvaluator(HealModelSet models)
{
    /// <param name="stats"><see cref="StatsApplicability.Mark"/> を通した、現在またはプロファイルの能力値。</param>
    /// <param name="kind">アクションの分類。継続回復では使わない。</param>
    public SpeedResult Evaluate(uint actionId, ActionKind kind, ValuePart part, CharacterStats? stats)
    {
        SpeedResult None(SpeedUnavailableReason reason) => new(SpeedRules.None(part.Origin, reason), null, null);

        // 着弾に速度が効かないことは、能力値と関係がない。
        if (part.Origin == EffectOrigin.Direct)
        {
            return new(SpeedRules.Resolve(part.Kind, kind, default, part.Origin, Measured(stats?.Level), stats?.Level ?? 0), null, null);
        }

        if (stats == null)
        {
            return None(SpeedUnavailableReason.StatsUnavailable);
        }

        if (stats.NotApplicable is { } mismatch)
        {
            return None(mismatch == StatsMismatch.OtherJob ? SpeedUnavailableReason.OtherJob : SpeedUnavailableReason.AboveLevel);
        }

        if (stats.IsLimitedJob)
        {
            return None(SpeedUnavailableReason.LimitedJob);
        }

        // フェアリーは、本人のスペルスピードを使う。
        switch (models.ActorOf(actionId, part.Actor.Value))
        {
            case EffectActor.Seraph or EffectActor.OtherPet:
                return None(SpeedUnavailableReason.PetModel);
            case EffectActor.Unknown:
                return None(SpeedUnavailableReason.UnknownActor);
        }

        var reference = SpeedRules.Resolve(part.Kind, kind, stats.MainStatKind, part.Origin, Measured(stats.Level), stats.Level);
        var candidates = SpeedRules.Candidates(reference, part.Kind)
            .Select(c => c.Stat is not { } s ? new SpeedCandidate(null, null, 1, c.Source)
                : Value(s) is { } v && SpeedRules.Multiplier(v, stats.Level) is { } m ? new SpeedCandidate(s, v, m, c.Source)
                : null)
            .OfType<SpeedCandidate>().ToList();
        if (reference.Stat is not { } stat)
        {
            return new(reference, null, null) { Candidates = candidates };
        }

        return Value(stat) is { } speed && SpeedRules.Multiplier(speed, stats.Level) is { } multiplier
            ? new(reference, speed, multiplier) { Candidates = candidates }
            : None(SpeedUnavailableReason.StatsUnavailable);

        int? Value(SpeedStat s) => (s == SpeedStat.SkillSpeed ? stats.SkillSpeed : stats.Speed) is > 0 and var v ? v : null;

        // 同じ技の別のレベルの測定は、根拠の説明にだけ使う(同じレベルのものを優先する)。
        SpeedMeasurement? Measured(int? level) =>
            models.SpeedMeasurements.Where(m => m.ActionId == actionId && m.Roles.Contains(part.Role)).OrderByDescending(m => m.Level == level).FirstOrDefault();
    }
}
