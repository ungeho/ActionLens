// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Profiles;

/// <summary>
/// メモリ上のプロファイルの一覧と、その保存。変更は「次の一覧を作る → 1回で保存する → 成功したときだけ置き換える」の順に行い、
/// 保存に失敗したらメモリ上の一覧も変えない。<see cref="CanSave"/> が false なら変更しない(読めなかったファイルを上書きしない)。
/// </summary>
/// <param name="write">保存形式の JSON を書く処理。失敗したら例外を投げる(ファイルの書き込みは呼び出し側。テストでは差し替える)。</param>
public sealed class StatsProfileList(IReadOnlyList<StatsProfile> profiles, bool canSave, Action<string> write)
{
    private IReadOnlyList<StatsProfile> profiles = [.. profiles];

    public IReadOnlyList<StatsProfile> Profiles => profiles;

    public bool CanSave { get; } = canSave;

    /// <summary>直前の保存の失敗の理由。成功したら null。</summary>
    public string? LastError { get; private set; }

    public bool Add(StatsProfile profile) => Change(list => list.Add(profile));

    /// <summary>複数のプロファイルを、1回の保存で足す(一部だけ足すことはない)。</summary>
    public bool AddRange(IReadOnlyList<StatsProfile> added) => added.Count > 0 && Change(list => list.AddRange(added));

    public bool Replace(StatsProfile profile) => Change(list =>
    {
        var i = list.FindIndex(p => p.Id == profile.Id);
        if (i >= 0)
        {
            list[i] = profile;
        }
    });

    public bool Remove(string id) => Change(list => list.RemoveAll(p => p.Id == id));

    /// <summary>
    /// 複数の名前の変更を、1回の保存で行う。使えない名前が1つでもあれば、何も変えない(一部だけ変えることはない)。
    /// 変更前の名前が今の名前と違う(ほかの操作で変わった)ものがあっても、何も変えない。
    /// </summary>
    public bool RenameRange(IReadOnlyList<ProfileRename> renames)
    {
        if (renames.Count == 0)
        {
            return false;
        }

        if (renames.Any(r => ProfileManagement.Check(r.After) != null))
        {
            LastError = "invalid name";
            return false;
        }

        var current = profiles.ToDictionary(p => p.Id, p => p.Name, StringComparer.Ordinal);
        if (renames.Any(r => !current.TryGetValue(r.Id, out var name) || name != r.Before))
        {
            LastError = "profile changed";
            return false;
        }

        var after = renames.ToDictionary(r => r.Id, r => r.After.Trim(), StringComparer.Ordinal);
        return Change(list =>
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (after.TryGetValue(list[i].Id, out var name))
                {
                    list[i] = list[i] with { Name = name };
                }
            }
        });
    }

    /// <summary>複数のプロファイルを、1回の保存で削除する(一部だけ削除することはない)。ない ID は無視する。</summary>
    public bool RemoveRange(IReadOnlyCollection<string> ids)
    {
        var set = ids.ToHashSet(StringComparer.Ordinal);
        return profiles.Any(p => set.Contains(p.Id)) && Change(list => list.RemoveAll(p => set.Contains(p.Id)));
    }

    public bool Change(Action<List<StatsProfile>> change)
    {
        if (!CanSave)
        {
            return false;
        }

        var next = new List<StatsProfile>(profiles);
        change(next);

        // ID が重なる一覧は保存しない(読み込みで重複が除かれ、内容を失う)。
        if (next.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != next.Count)
        {
            LastError = "duplicate id";
            return false;
        }

        try
        {
            write(StatsProfileStore.Serialize(next));
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }

        profiles = next;
        LastError = null;
        return true;
    }
}
