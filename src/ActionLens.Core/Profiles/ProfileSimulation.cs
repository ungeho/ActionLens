// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;

namespace ActionLens.Core.Profiles;

/// <summary>シミュレーションの能力値が、原本とどう関係するか。</summary>
public enum SimulationBonusStatus
{
    /// <summary>キャプチャ時と同じボーナス。原本をそのまま使う。</summary>
    Captured,

    /// <summary>逆算した基準に、選んだ率を掛けた値。未検証の規則による暫定値。</summary>
    Provisional,

    /// <summary>キャプチャ時のボーナスが不明なので、変更できない。原本で計算する。</summary>
    CapturedBonusUnknown,

    /// <summary>逆算できなかった(率か規則が想定と違う)。原本で計算する。</summary>
    ReverseFailed,
}

/// <summary>シミュレーションに使う能力値。原本(<see cref="StatsProfile.Attributes"/>)とは別のもので、保存しない。</summary>
/// <param name="Values">計算に使う能力値の表。</param>
/// <param name="BaseValues">逆算したボーナスなしの主能力値(派生値)。逆算しなければ空。</param>
/// <param name="CapturedPercent">キャプチャ時の率。不明なら null。</param>
/// <param name="AppliedPercent">計算に使った率。原本で計算するときはキャプチャ時の率(不明なら null)。</param>
/// <param name="MaximumHpAvailable">最大HP を使えるか。ボーナスを変えると最大HP も変わるが、換算を確かめていないので使わない。</param>
public sealed record SimulatedAttributes(
    IReadOnlyDictionary<string, int> Values,
    IReadOnlyDictionary<string, int> BaseValues,
    int? CapturedPercent,
    int? RequestedPercent,
    int? AppliedPercent,
    SimulationBonusStatus Status,
    bool MaximumHpAvailable);

/// <summary>ゲームデータから求める、ジョブ・レベル・種族ごとの値。プロファイルには保存しない。</summary>
public sealed record ProfileDerivation(MainStatKind Kind, int JobModifier, int HealingTraitPercent, int TribeMainStatBonus, bool IsLimitedJob);

public static class ProfileSimulation
{
    /// <summary>選んだロールボーナスでの能力値。<paramref name="selection"/> が null なら原本のまま。</summary>
    public static SimulatedAttributes Simulate(StatsProfile profile, RoleSelection? selection)
    {
        var captured = profile.Bonus.Percent;
        var requested = selection?.Percent;
        SimulatedAttributes Original(SimulationBonusStatus status) =>
            new(profile.Attributes, new Dictionary<string, int>(), captured, requested, captured, status, true);

        if (requested == null || requested == captured)
        {
            return Original(SimulationBonusStatus.Captured);
        }

        if (captured is not { } from)
        {
            return Original(SimulationBonusStatus.CapturedBonusUnknown);
        }

        var values = new Dictionary<string, int>(profile.Attributes);
        var bases = new Dictionary<string, int>();
        foreach (var key in AttributeKeys.MainStats)
        {
            if (profile.Attribute(key) is not { } value)
            {
                continue;
            }

            if (RoleBonusRules.Base(value, from) is not { } b)
            {
                return Original(SimulationBonusStatus.ReverseFailed);
            }

            bases[key] = b;
            values[key] = RoleBonusRules.Apply(b, requested.Value);
        }

        return new(values, bases, captured, requested, requested, SimulationBonusStatus.Provisional, false);
    }

    /// <summary>
    /// 回復量の計算に必要なのに、プロファイルにない能力値のキー(主能力値、意志力、クリティカル、不屈、スペルスピード)。
    /// 古いプロファイルや共有で欠けていても読み込みは妨げないが、不明な値を 0 とみなした推定は出さない(推定不能として、この一覧を示す)。
    /// 最大HP は、ないときは最大HP に基づく効果だけを推定不能にする(既存の扱い)ので含めない。
    /// </summary>
    public static IReadOnlyList<string> MissingAttributes(StatsProfile profile, MainStatKind kind)
    {
        string[] required =
        [
            MainKey(kind), AttributeKeys.Determination, AttributeKeys.CriticalHit, AttributeKeys.Tenacity,
            AttributeKeys.SpellSpeed,
        ];
        return [.. required.Where(k => profile.Attribute(k) == null)];
    }

    private static string MainKey(MainStatKind kind) => kind switch
    {
        MainStatKind.Strength => AttributeKeys.Strength,
        MainStatKind.Dexterity => AttributeKeys.Dexterity,
        MainStatKind.Intelligence => AttributeKeys.Intelligence,
        _ => AttributeKeys.Mind,
    };

    /// <summary>回復量の計算モデルへの変換。ジョブ・レベルはプロファイルのもので、現在のキャラクターの値は使わない。</summary>
    public static CharacterStats ToHealStats(StatsProfile profile, SimulatedAttributes attributes, ProfileDerivation derivation)
    {
        var magic = CharacterStatRules.UsesMagic(derivation.Kind);
        int Get(string key) => attributes.Values.TryGetValue(key, out var v) ? v : 0;
        var main = MainKey(derivation.Kind);
        var maxHp = attributes.MaximumHpAvailable ? profile.Attribute(AttributeKeys.MaximumHp) : null;
        return new CharacterStats(
            profile.Conditions.ClassJobId, profile.Conditions.Level, derivation.Kind, Get(main), derivation.JobModifier,
            Get(AttributeKeys.Determination), Get(AttributeKeys.CriticalHit), Get(AttributeKeys.Tenacity),
            Get(AttributeKeys.SpellSpeed),
            magic ? profile.Weapon.MagicDamage : profile.Weapon.PhysicalDamage,
            magic ? profile.Weapon.MagicSynced : profile.Weapon.PhysicalSynced, profile.Weapon.SyncUncertain, null,
            derivation.HealingTraitPercent, derivation.TribeMainStatBonus, maxHp,

            // ロールボーナスを含む能力値は、パーティ中と同じ未検証の条件(プレイヤーのパーティでのロールボーナス)を付ける。
            attributes.AppliedPercent is > 0 or null ? 2 : 1,
            profile.Conditions.HasFoodOrMedicine, derivation.IsLimitedJob)
        {
            SkillSpeed = attributes.Values.TryGetValue(AttributeKeys.SkillSpeed, out var skill) ? skill : null,
            MaximumHpNotSimulated = !attributes.MaximumHpAvailable,
        };
    }
}
