using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace ActLogReport;

/// <param name="Source">保存先をどこから知ったか。画面に出す。</param>
sealed record LogFolder(string Path, string Source);

/// <summary>ネットワークログの保存先を決める。ACT の設定は読むだけで、保存先のほかの値は使わない。</summary>
static class LogLocator
{
    public static string ActFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Advanced Combat Tracker");

    /// <summary>優先順: 引数、settings.json、FFXIV_ACT_Plugin の設定、ACT 本体の設定、標準のフォルダー。</summary>
    /// <exception cref="InvalidDataException">settings.json か ACT の設定が壊れている。別の保存先の古いログを黙って読まないために止める。</exception>
    public static LogFolder Find(string? argument, string settingsPath, string actFolder)
    {
        if (argument is not null) return new(argument, "引数 --log-folder");
        if (File.Exists(settingsPath) && FromSettings(settingsPath) is { } saved) return new(saved, settingsPath);
        var config = Path.Combine(actFolder, "Config");
        return FromAct(Path.Combine(config, "FFXIV_ACT_Plugin.config.xml"), "txtLogFileDirectory") is { } plugin ? new(plugin, "FFXIV_ACT_Plugin の設定")
            : FromAct(Path.Combine(config, "Advanced Combat Tracker.config.xml"), "folderLogs") is { } act ? new(act, "ACT 本体の設定")
            : new(Path.Combine(actFolder, "FFXIVLogs"), "標準のフォルダー(ACT の設定に保存先がない)");
    }

    public static FileInfo? Latest(string folder) =>
        Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles("Network_*.log").MaxBy(f => f.LastWriteTimeUtc) : null;

    static string? FromSettings(string path)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            return json.RootElement.TryGetProperty("logFolder", out var v) && v.GetString() is { Length: > 0 } s ? s : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new InvalidDataException($"{path} を読めない: {e.Message}"); }
    }

    static string? FromAct(string path, string name)
    {
        if (!File.Exists(path)) return null;
        try
        {
            // ACT が開いていても読めるようにする。
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var value = XDocument.Load(stream).Descendants().FirstOrDefault(e => (string?)e.Attribute("Name") == name)?.Attribute("Value")?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch (XmlException e) { throw new InvalidDataException($"{path} を読めない: {e.Message} --log-folder で保存先を指定する。"); }
    }
}
