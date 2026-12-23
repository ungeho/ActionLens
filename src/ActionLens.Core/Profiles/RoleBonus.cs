// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Profiles;

/// <summary>
/// ロールボーナスの規則。率は「いるロールの数 × 1%」(公開資料の規則。フェイスの3→4ロールと矛盾しない。プレイヤーのパーティでは未確認)。
/// 主能力値に <c>floor(基準 × (100 + 率) ÷ 100)</c> で掛かるとみなす(丸めの規則は未検証)。
/// </summary>
public static class RoleBonusRules
{
    public static int Percent(IEnumerable<PartyBonusRole> roles) => roles.Distinct().Count();

    public static int Apply(int baseValue, int percent) => (int)((long)baseValue * (100 + percent) / 100);

    /// <summary>
    /// <c>Apply(b, percent) == captured</c> となる基準 b。<see cref="Apply"/> は b について狭義単調増加なので、あっても1つだけ。
    /// 合う b がなければ null(率か規則が想定と違う)。
    /// </summary>
    public static int? Base(int captured, int percent)
    {
        if (percent == 0)
        {
            return captured;
        }

        // floor(b × (100+p) / 100) = captured を満たす b は、captured × 100 / (100+p) の付近にしかない。
        var guess = (int)((long)captured * 100 / (100 + percent));
        for (var b = Math.Max(0, guess - 2); b <= guess + 2; b++)
        {
            if (Apply(b, percent) == captured)
            {
                return b;
            }
        }

        return null;
    }
}

/// <summary>
/// クラス・ジョブからロールボーナスの分類を決める規則と、キャプチャ時の編成からのボーナスの判定。
/// </summary>
public static class PartyRoleRules
{
    /// <summary>
    /// ClassJob の Role の列(1 タンク、2 近接、3 遠隔、4 ヒーラー)と、遠隔だけは主能力値(PrimaryStat。2 DEX、4 INT)で分ける。
    /// 2026.11.25 のゲームデータで、公式の5分類(5.0のパッチノート、ジョブガイド)と全クラス・ジョブで一致する。合わない値は null(分類できない)。
    /// </summary>
    public static PartyBonusRole? FromClassJob(byte role, byte primaryStat) => role switch
    {
        1 => PartyBonusRole.Tank,
        2 => PartyBonusRole.Melee,
        4 => PartyBonusRole.Healer,
        3 => primaryStat switch
        {
            2 => PartyBonusRole.PhysicalRanged,
            4 => PartyBonusRole.MagicalRanged,
            _ => null,
        },
        _ => null,
    };

    /// <summary>
    /// キャプチャ時のロールボーナス。<paramref name="partyMembers"/> はパーティリストのメンバー(自分を含む。分類できないジョブは null)。
    /// バディ(チョコボ)とフェイスなどの NPC はパーティリストに入らないので、ここには渡さない。
    /// </summary>
    /// <remarks>
    /// - 2人以上: メンバーのロールから数える(推定。プレイヤーのパーティでは未確認)。分類できないメンバーがいれば不明。
    /// - 1人以下でコンテンツの外: パーティなしとして 0%(推定)。チョコボを呼んでいても同じ(チョコボで能力値は変わらなかった)。
    /// - 1人以下でコンテンツの中: フェイスなどの NPC の編成と区別できないので不明。
    /// </remarks>
    public static CapturedRoleBonus Detect(IReadOnlyList<PartyBonusRole?> partyMembers, bool inContent)
    {
        if (partyMembers.Count > 1)
        {
            var known = partyMembers.OfType<PartyBonusRole>().Distinct().Order().ToList();
            return new(known, partyMembers.Any(r => r == null) ? BonusCertainty.Unknown : BonusCertainty.Estimated, BonusBasis.PartyList);
        }

        return inContent
            ? new([], BonusCertainty.Unknown, BonusBasis.Undetermined)
            : new([], BonusCertainty.Estimated, BonusBasis.Solo);
    }
}

/// <summary>シミュレーションで選ぶロールボーナス。</summary>
/// <param name="Enabled">false ならロールボーナスなし(0%)。</param>
public sealed record RoleSelection(bool Enabled, IReadOnlySet<PartyBonusRole> Roles)
{
    public int Percent => Enabled ? RoleBonusRules.Percent(Roles) : 0;
}
