using ActionLens.Core.Healing;

namespace ActionLens.Core.Profiles;

/// <summary>プロファイルの初期名と、保存済みのプロファイルの確かめ(下限アイテムレベルの判定の前に保存したもの)。</summary>
public static class ProfileNaming
{
    /// <summary>名前に IL を入れてよい根拠(実効の上限を確定できたもの)。</summary>
    public static bool IsConfirmedCap(ItemLevelCapSource? source) =>
        source is ItemLevelCapSource.LevelSync or ItemLevelCapSource.MinimumItemLevel;

    /// <summary>
    /// 初期名: ジョブ、実効レベル、実効の IL の上限(確定できたときだけ)、キャプチャ元のコンテンツ(あれば)。同じ名前があるときだけ連番を付ける。
    /// 装備の平均 IL は使わない。コンテンツの名前は、呼び出し側が表示の言語のシートから引いた正式名(独自に略さない)。
    /// </summary>
    /// <param name="job">ジョブの名前(シートの値)。</param>
    /// <param name="levelFormat">「{0} Lv{1}」の形(ジョブ、レベル)。</param>
    /// <param name="itemLevelFormat">「IL{0}」の形。</param>
    /// <param name="separator">要素の区切り(「・」など)。</param>
    /// <param name="numberFormat">連番の形(「{0} ({1})」)。</param>
    public static string DefaultName(
        string job, int level, int? cap, ItemLevelCapSource? source, string? content, IEnumerable<string> existing,
        string levelFormat, string itemLevelFormat, string separator, string numberFormat)
    {
        var parts = new List<string> { string.Format(System.Globalization.CultureInfo.InvariantCulture, levelFormat, job, level) };
        if (cap is > 0 && IsConfirmedCap(source))
        {
            parts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, itemLevelFormat, cap));
        }

        if (!string.IsNullOrWhiteSpace(content))
        {
            parts.Add(content);
        }

        return Unique(string.Join(separator, parts), existing, numberFormat);
    }

    /// <summary>同じ名前があるときだけ連番(「{0} ({1})」)を付ける。</summary>
    public static string Unique(string name, IEnumerable<string> existing, string numberFormat)
    {
        var taken = existing as ISet<string> ?? existing.ToHashSet(StringComparer.Ordinal);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var i = 2; ; i++)
        {
            var numbered = string.Format(System.Globalization.CultureInfo.InvariantCulture, numberFormat, name, i);
            if (!taken.Contains(numbered))
            {
                return numbered;
            }
        }
    }

    /// <summary>
    /// 下限アイテムレベルの設定を判定する前に保存したプロファイルで、武器の値が違うおそれがあるか。
    /// 保存した値は書き換えない(表示で知らせるだけ)。
    /// </summary>
    /// <param name="duty">キャプチャ元のコンテンツ。コンテンツの外や、シートにないときは null。</param>
    public static bool MayHaveMissedMinimumItemLevel(StatsProfile profile, DutySync? duty) =>
        profile.Conditions.ItemLevelCapSource == null
        && duty is { ItemLevelSync: 0, AllowMinimumIL: true, ItemLevelRequired: > 0 }
        && duty.ItemLevelRequired < Math.Min(profile.Conditions.ItemLevelCap ?? int.MaxValue, profile.Weapon.ItemLevel > 0 ? profile.Weapon.ItemLevel : int.MaxValue);
}
