namespace ActionLens.Core.Healing;

/// <summary>実効の IL の上限を決めた根拠。</summary>
public enum ItemLevelCapSource
{
    /// <summary>IL の上限が働いていない。</summary>
    None,

    /// <summary>レベルシンクによる上限(ParamGrow の ItemLevelSync)。</summary>
    LevelSync,

    /// <summary>コンテンツ固有の IL の上限(ContentFinderCondition の ItemLevelSync)。</summary>
    ContentSync,

    /// <summary>
    /// 「下限アイテムレベルでの参加」で入ったコンテンツの参加下限 IL(ContentFinderCondition の ItemLevelRequired)。
    /// 入場の設定を読めたときだけ使う(万魔殿パンデモニウム零式:天獄編2 で IL635 になることを実測で確認)。
    /// </summary>
    MinimumItemLevel,

    /// <summary>
    /// 下限アイテムレベルの設定ができるコンテンツだが、入場の設定を読めなかった。実効の上限は確定できない
    /// (下限の設定なしならレベルシンクの上限、ありなら参加下限 IL)。
    /// </summary>
    MinimumItemLevelUnknown,

    /// <summary>
    /// コンテンツ固有の IL の上限と「下限アイテムレベルでの参加」が両方あり、参加下限 IL が上限より低い。
    /// どちらが働くかは未確認なので、参加下限 IL で計算したうえで「不確か」とする(名前にも IL を入れない)。
    /// </summary>
    MinimumItemLevelWithContentSync,

    /// <summary>
    /// コンテンツ固有の IL の上限と「下限アイテムレベルでの参加」が両方あり(参加下限 IL が上限より低い)、入場の設定を読めなかった。
    /// コンテンツの上限で計算したうえで「不確か」とする(下限の設定 ON なら参加下限 IL、制限解除なら上限が外れるおそれもある)。
    /// </summary>
    MinimumItemLevelUnknownWithContentSync,
}

/// <summary>コンテンツファインダーで、今のコンテンツに入ったときの設定(ゲームのメモリから読む)。</summary>
public sealed record DutyEntrySettings(bool UnrestrictedParty, bool LevelSync, bool MinimumItemLevel, bool SilenceEcho);

/// <summary>実効の IL の上限を決める材料。どれもゲームの値そのまま(区別して持つ)。</summary>
/// <param name="LevelSynced">レベルシンクが働いているか。</param>
/// <param name="LevelItemLevel">レベルによる IL の上限(ParamGrow)。分からなければ null。</param>
/// <param name="ContentId">今のコンテンツ(ContentFinderCondition)の ID。コンテンツの外なら 0。</param>
/// <param name="ContentItemLevelSync">コンテンツ固有の IL の上限。0 はシートにない。</param>
/// <param name="ContentItemLevelRequired">コンテンツの参加下限 IL。</param>
/// <param name="ContentAllowsMinimumItemLevel">「下限アイテムレベルでの参加」ができるか。</param>
/// <param name="Entry">入ったときの設定。読めなければ null。</param>
public sealed record ItemLevelCapInput(
    bool LevelSynced,
    int Level,
    int? LevelItemLevel,
    uint ContentId,
    int ContentItemLevelSync,
    int ContentItemLevelRequired,
    bool ContentAllowsMinimumItemLevel,
    DutyEntrySettings? Entry);

/// <summary>コンテンツ内で働く実効の IL の上限(武器によらない)。</summary>
/// <param name="Cap">実効の上限。働かなければ null。<paramref name="Uncertain"/> のときは、いちばんありうる値(確定した値ではない)。</param>
/// <param name="Source">上限の根拠。</param>
/// <param name="Uncertain">上限が働いているか、どの上限かを確定できない。</param>
public sealed record ItemLevelCap(int? Cap, ItemLevelCapSource Source, bool Uncertain);

/// <summary>主武器に上限を当てはめた結果。上限そのもの(<see cref="ItemLevelCap"/>)とは分けて持つ。</summary>
/// <param name="ItemLevel">武器そのものの IL。</param>
/// <param name="EffectiveItemLevel">上限を当てはめた後の IL。下がらなければ <paramref name="ItemLevel"/> と同じ。</param>
/// <param name="Uncertain">上限が不確かで、どちらの場合かによって武器の IL が変わる。</param>
public sealed record WeaponItemLevelSync(int ItemLevel, int EffectiveItemLevel, bool Uncertain)
{
    /// <summary>武器の基本性能が下がるか。</summary>
    public bool Reduced => EffectiveItemLevel < ItemLevel;
}

public static class ItemLevelCapRules
{
    /// <summary>コンテンツ内で働く実効の IL の上限を決める。武器の IL は見ない(武器が上限より低くても、上限は消さない)。</summary>
    /// <remarks>
    /// 参加下限 IL は、入場の設定で「下限アイテムレベルでの参加」が ON と読めたときだけ確定とする(設定を確かめずに常には当てはめない)。
    /// 制限解除でレベルシンクなしと読めたときは、コンテンツの上限も参加下限 IL も当てはめない。
    /// コンテンツ固有の上限と参加下限 IL が両方あるときの働きは未確認(<see cref="ItemLevelCapSource.MinimumItemLevelWithContentSync"/>)。
    /// 入場の設定を読めないときは、ありうる上限が複数あれば「不確か」とする(確定した値として補わない)。
    /// コンテンツ固有の上限は、入場の設定を読めて制限解除でないときだけ確定とする。
    /// レベルシンクの上限とコンテンツの上限が同じ値なら、根拠はレベルシンクとする。
    /// </remarks>
    public static ItemLevelCap Resolve(ItemLevelCapInput input)
    {
        var (caps, source) = Candidates(input);
        var level = LevelCap(input);
        var values = caps.Select(c => Lower(level, c)).ToList();
        var cap = values[0];
        if (values.Distinct().Count() == 1)
        {
            return caps[0] is { } first && (level is not { } l || first < l)
                ? new ItemLevelCap(cap, source, false)
                : new ItemLevelCap(cap, level != null ? ItemLevelCapSource.LevelSync : ItemLevelCapSource.None, false);
        }

        // コンテンツの上限がレベルシンクの上限以上なら、残る不確かさは下限の設定だけ。
        if (source == ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync && level is { } lv && caps[0] >= lv)
        {
            source = ItemLevelCapSource.MinimumItemLevelUnknown;
        }

        return new ItemLevelCap(cap, source, true);
    }

    /// <summary>主武器に、実効の上限を当てはめる。</summary>
    /// <remarks>
    /// レベルシンクの上限は、装備レベルが有効レベルを超える武器だけに働く。コンテンツの上限と参加下限 IL は IL だけで判断する。
    /// 上限が不確かでも、どの場合でも武器の IL が同じなら、武器は確定とする(例: IL635 のシンクで IL630 の武器)。
    /// </remarks>
    public static WeaponItemLevelSync ResolveWeapon(ItemLevelCapInput input, int weaponItemLevel, int weaponEquipLevel)
    {
        var (caps, _) = Candidates(input);
        var gated = weaponEquipLevel > input.Level ? LevelCap(input) : null;
        var values = caps.Select(c => Math.Min(weaponItemLevel, Lower(gated, c) ?? int.MaxValue)).ToList();
        return new WeaponItemLevelSync(weaponItemLevel, values[0], values.Distinct().Count() > 1);
    }

    private static int? LevelCap(ItemLevelCapInput input) => input.LevelSynced && input.LevelItemLevel is > 0 ? input.LevelItemLevel : null;

    private static int? Lower(int? a, int? b) => a is { } x ? (b is { } y ? Math.Min(x, y) : x) : b;

    /// <summary>
    /// コンテンツ側で働きうる上限(レベルシンクを除く)。先頭が計算に使う値、残りは入場の設定によってはありうる値。null は上限なし。
    /// </summary>
    private static (IReadOnlyList<int?> Caps, ItemLevelCapSource Source) Candidates(ItemLevelCapInput input)
    {
        if (input.ContentId == 0)
        {
            return ([null], ItemLevelCapSource.None);
        }

        int? required = input.ContentAllowsMinimumItemLevel && input.ContentItemLevelRequired > 0 ? input.ContentItemLevelRequired : null;

        // 制限解除でレベルシンクなしの入場では、コンテンツのシンクを当てはめない(ユーザーの記録: 能力値が入場前と同じ)。
        // 下限アイテムレベルとの組み合わせは未確認なので、そのときは確定しない。
        if (input.Entry is { UnrestrictedParty: true, LevelSync: false } unsynced)
        {
            return unsynced.MinimumItemLevel ? ([null, required], ItemLevelCapSource.MinimumItemLevelUnknown) : ([null], ItemLevelCapSource.None);
        }

        if (input.ContentItemLevelSync > 0)
        {
            var sync = input.ContentItemLevelSync;
            if (required is { } r && r < sync)
            {
                switch (input.Entry)
                {
                    case null:
                        return ([sync, r, null], ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync);
                    case { MinimumItemLevel: true }:
                        return ([r, sync], ItemLevelCapSource.MinimumItemLevelWithContentSync);
                }
            }

            // 制限解除で入るとコンテンツ固有の上限が外れるかは分からない。入場の設定を読めて、制限解除でないときだけ確定とする。
            return input.Entry is { UnrestrictedParty: false } ? ([sync], ItemLevelCapSource.ContentSync) : ([sync, null], ItemLevelCapSource.ContentSync);
        }

        if (required is not { } minimum)
        {
            return ([null], ItemLevelCapSource.None);
        }

        return input.Entry switch
        {
            null => ([null, minimum], ItemLevelCapSource.MinimumItemLevelUnknown),
            { MinimumItemLevel: true } => ([minimum], ItemLevelCapSource.MinimumItemLevel),
            _ => ([null], ItemLevelCapSource.None),
        };
    }
}
