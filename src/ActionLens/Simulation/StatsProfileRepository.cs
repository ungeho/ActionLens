// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Profiles;
using Dalamud.Plugin.Services;

namespace ActionLens.Simulation;

/// <summary>
/// 能力値プロファイルのファイル(プラグインの設定ディレクトリの stats-profiles.json)。プラグインの設定(Configuration)とは別に保存する。
/// 読めないファイルや新しい版のファイルは、上書きして失わないよう、保存を止める。変更と保存の手順は <see cref="StatsProfileList"/>。
/// </summary>
public sealed class StatsProfileRepository
{
    private readonly string path;
    private readonly IPluginLog log;
    private StatsProfileList list;

    public StatsProfileRepository(string directory, IPluginLog log)
    {
        path = Path.Combine(directory, StatsProfileStore.FileName);
        this.log = log;
        list = new([], false, Write);
        Reload();
    }

    public IReadOnlyList<StatsProfile> Profiles => list.Profiles;

    /// <summary>false なら保存しない(読み込みの問題は <see cref="Issues"/>)。</summary>
    public bool CanSave => list.CanSave;

    public IReadOnlyList<string> Issues { get; private set; } = [];

    public string? LastError => list.LastError;

    public void Reload()
    {
        string? json = null;
        try
        {
            json = File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex)
        {
            log.Error(ex, "能力値プロファイルを読み込めませんでした。");
            (list, Issues) = (new([], false, Write), [ex.Message]);
            return;
        }

        StatsProfileLoad result;
        try
        {
            result = StatsProfileStore.Parse(json);
        }
        catch (Exception ex)
        {
            // Parse は例外を投げない作りだが、想定外の例外でもプラグインの初期化を止めず、ファイルも上書きしない。
            log.Error(ex, "能力値プロファイルを解釈できませんでした。");
            (list, Issues) = (new([], false, Write), [ex.Message]);
            return;
        }

        list = new(result.Profiles, result.CanSave, Write);
        Issues = result.Issues;
        foreach (var issue in Issues)
        {
            log.Warning($"能力値プロファイルに問題があります: {issue}");
        }
    }

    public bool Add(StatsProfile profile) => Logged(list.Add(profile));

    /// <summary>複数のプロファイルを1回の保存で足す。失敗したらメモリ上の一覧も変えない。</summary>
    public bool AddRange(IReadOnlyList<StatsProfile> profiles) => Logged(list.AddRange(profiles));

    public bool Replace(StatsProfile profile) => Logged(list.Replace(profile));

    public bool Remove(string id) => Logged(list.Remove(id));

    /// <summary>複数の名前の変更を、1回の保存で行う。</summary>
    public bool RenameRange(IReadOnlyList<ProfileRename> renames) => Logged(list.RenameRange(renames));

    /// <summary>複数のプロファイルを、1回の保存で削除する。</summary>
    public bool RemoveRange(IReadOnlyCollection<string> ids) => Logged(list.RemoveRange(ids));

    private bool Logged(bool saved)
    {
        if (!saved && list.CanSave && list.LastError is { } error)
        {
            log.Error($"能力値プロファイルを保存できませんでした: {error}");
        }

        return saved;
    }

    /// <summary>一時ファイルに書いてから置き換える。</summary>
    private void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, true);
    }
}
