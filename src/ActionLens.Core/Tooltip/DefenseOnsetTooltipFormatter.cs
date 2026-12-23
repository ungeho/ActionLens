// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// 効果適用遅延の行と、防御の効果が付く時点の行を組み立てる。
/// 防御の技では、EffectResult の到着と防御の効果の開始を分けて示す。
/// ダメージを与えない防御の技では、効果適用遅延の行の代わりに防御の効果の行を出し、EffectResult の到着は詳細表示に回す。
/// ダメージを与える技では、攻撃の効果適用遅延の行を残し、防御の効果の行を続ける。
/// </summary>
public static class DefenseOnsetTooltipFormatter
{
    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "Defense.OnsetLabel", "Defense.TimesHeading", "Defense.OnUse", "Defense.DelayLabel", "Defense.Value", "Defense.RangeValue", "Defense.Reference", "Defense.FirstEnemy",
        "Defense.PartyValue", "Defense.Computed", "Defense.OnUseNote", "Defense.DelayedNote", "Defense.OnUseShort", "Defense.DelayedShort", "Defense.ResultArrival", "Defense.ResultSame", "Defense.NoResult", "Defense.DamageDelay",
        "Defense.Evidence", "Defense.ReferenceEvidence", "Defense.OnUseEvidence", "Defense.Effects", "Defense.PartyStep", "Defense.LastMeasured", "Defense.LastComputed", "Defense.FewerMembers",
        "Defense.PartySimultaneous", "Defense.OtherMembersUnknown", "Defense.EnemyStep", "Defense.AreaNote", "Defense.Hit", "Defense.VersionDiffers",
        "Defense.DataChanged", "Defense.LastMeasuredMark", "Defense.NameLanguage", "Defense.DevStatuses", "Defense.DevStatusValue", "Defense.DevOther", "Defense.DevSource", "Defense.DevUnverified",
        .. Enum.GetNames<DefenseOnsetCondition>().Select(n => $"Defense.Condition.{n}"),
    ];

    /// <summary>この人数の最後の対象の時刻を、通常表示に出す。フルパーティ。</summary>
    public const int FullParty = 8;

    /// <summary>人数による違いの例として、詳細表示に出す人数。</summary>
    public const int LightParty = 4;

    /// <param name="defense">防御の効果の開始のデータがない技では null。</param>
    /// <param name="scope">効果適用遅延の設定。防御の効果の行も、同じ設定に従う。</param>
    public static IReadOnlyList<string> Format(
        TooltipDisplayMode mode, DelayDisplayScope scope, ApplicationDelayInfo delay, DelayPriority priority, DefenseOnsetInfo? defense, ILocalizer loc) =>
        TooltipBlocks.Render(Lines(mode, scope, delay, priority, defense, loc), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行(効果適用遅延の行を含む)。時刻の値、効果適用遅延と防御効果の開始が別であること、バージョン違いは必須情報。
    /// ACTログの回数は根拠、時刻の起点は詳しい条件、ほかの人や敵への付き方・効く条件などは補足。
    /// </summary>
    public static IReadOnlyList<TooltipLine> Lines(
        TooltipDisplayMode mode, DelayDisplayScope scope, ApplicationDelayInfo delay, DelayPriority priority, DefenseOnsetInfo? defense, ILocalizer loc)
    {
        var known = defense is { IsUsable: true };
        var delayLines = DelayTooltipFormatter.Lines(mode, scope, delay, priority, loc, effectTimesKnown: known);
        if (defense == null || scope == DelayDisplayScope.Hidden
            || (scope == DelayDisplayScope.Important && mode != TooltipDisplayMode.Developer && !priority.IsImportant))
        {
            return delayLines;
        }

        if (!known)
        {
            return mode == TooltipDisplayMode.Developer ? [.. delayLines, TooltipLine.Required(Line("Defense.OnsetLabel", loc.Get("Defense.DataChanged")))] : delayLines;
        }

        var data = defense.Data;
        var lines = new List<TooltipLine>();

        // 攻撃でない防御の技は、EffectResult までの値を通常表示に出さない。開発者表示では、効果適用遅延の根拠もすべて残す。
        var showDelay = data.HasDamage || mode == TooltipDisplayMode.Developer;
        if (mode == TooltipDisplayMode.Normal)
        {
            return [.. showDelay ? delayLines : [], TooltipLine.Required(Headline())];
        }

        // 詳細表示: ACT ログ上の時刻の値(効果適用遅延・防御効果・EffectResult)を見出しの下にそろえ、説明はその後に書く。
        var times = new List<TooltipLine>();
        if (showDelay && delayLines.Count > 0)
        {
            times.Add(TooltipLine.Required(TooltipRow.Split("defense", delayLines[0].Text)));
            lines.AddRange(delayLines.Skip(1));
        }

        times.Add(TooltipLine.Required(TooltipRow.Split("defense", Headline())));
        if (data.Onset != DefenseOnsetKind.Delayed && !data.HasDamage && data.Result is { } arrival)
        {
            times.Add(TooltipLine.Required(TooltipRow.Split("defense", Fill("Defense.ResultArrival", Seconds(arrival.MedianMs)))));
        }

        lines.InsertRange(0, TooltipLine.Group(loc.Get("Defense.TimesHeading"), times, minimum: 2));

        var request = defense.RequestToEffect;
        // 時刻の起点(ActionEffect で、押した瞬間ではない)は、詳しい条件を隠しても短い注記で残す。
        lines.Add(data.Onset == DefenseOnsetKind.OnUse
            ? TooltipLine.WithBrief(TooltipInfoKind.Conditions, Fill("Defense.OnUseNote", Seconds(request.P5Ms), Seconds(request.P95Ms)), loc.Get("Defense.OnUseShort"))
            : TooltipLine.WithBrief(TooltipInfoKind.Conditions, Fill("Defense.DelayedNote", Seconds(request.P5Ms), Seconds(request.P95Ms)), loc.Get("Defense.DelayedShort")));
        // ダメージを与える技では、EffectResult までの値は効果適用遅延の行に出ている。
        if (data.Onset == DefenseOnsetKind.Delayed)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, loc.Get("Defense.ResultSame")));
        }
        else if (!data.HasDamage)
        {
            if (data.Result == null)
            {
                lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, loc.Get("Defense.NoResult")));
            }
        }
        else
        {
            // 攻撃でもある技: 効果適用遅延の行が、防御の効果の時刻と誤解されないようにする(結果の読み方なので必須)。
            lines.Add(TooltipLine.Required(loc.Get("Defense.DamageDelay")));
        }

        lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, data.Onset == DefenseOnsetKind.OnUse
            ? Fill("Defense.OnUseEvidence", data.Uses) + (data.IsReference ? loc.Get("Defense.Reference") : string.Empty)
            : Fill(data.IsReference ? "Defense.ReferenceEvidence" : "Defense.Evidence", data.Uses, Seconds(data.First.MinMs), Seconds(data.First.MaxMs))));

        var defensive = data.DefensiveStatuses.ToList();
        if (defensive.Count > 1)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, Fill("Defense.Effects", string.Join(loc.Get("Area.ListSeparator"), defensive.Select(StatusName)))));
        }

        lines.AddRange(Targets().Select(t => TooltipLine.Of(TooltipInfoKind.Supplement, t)));
        if (data.IsArea)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, loc.Get("Defense.AreaNote")));
        }

        lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, loc.Get("Defense.Hit")));
        if (!defense.VersionMatches)
        {
            lines.Add(TooltipLine.Required(Fill("Defense.VersionDiffers", defense.MeasuredVersion, defense.CurrentVersion ?? "-")));
        }

        if (mode == TooltipDisplayMode.Developer)
        {
            var separator = loc.Get("Area.ListSeparator");
            lines.Add(TooltipLine.Required(Line("Defense.DevStatuses", string.Join(separator, defensive.Select(Status)))));
            if (data.Statuses.Where(s => !s.IsDefensive).Select(Status).ToList() is { Count: > 0 } other)
            {
                lines.Add(TooltipLine.Required(Line("Defense.DevOther", string.Join(separator, other))));
            }

            lines.Add(TooltipLine.Required(Line("Defense.DevSource", $"{defense.Source} [{defense.MeasuredVersion}]")));
            lines.Add(TooltipLine.Required(Line("Defense.DevUnverified", string.Join(separator, defense.Unverified.Select(c => loc.Get($"Defense.Condition.{c}"))))));
        }

        return lines;

        string Headline()
        {
            var mark = defense.VersionMatches ? string.Empty : loc.Get("Area.UnverifiedMark");
            if (data.Onset == DefenseOnsetKind.OnUse)
            {
                return Line("Defense.OnsetLabel", loc.Get("Defense.OnUse") + mark);
            }

            var first = Value() + (data.IsReference ? loc.Get("Defense.Reference") : string.Empty);
            var text = data.Recipients switch
            {
                DefenseRecipients.Enemies when data.StepMs > 0 => first + loc.Get("Defense.FirstEnemy"),
                DefenseRecipients.Party when defense.LastTarget(FullParty) is { } last =>
                    Fill("Defense.PartyValue", first, last.Order, Fill("Defense.Value", Seconds(last.MedianMs)) + (last.IsMeasured ? string.Empty : loc.Get("Defense.Computed"))),
                _ => first,
            };
            return Line("Defense.DelayLabel", text + mark);
        }

        string Value() => data.IsRange
            ? Fill("Defense.RangeValue", Seconds(data.First.MinMs), Seconds(data.First.MaxMs))
            : Fill("Defense.Value", Seconds(data.First.MedianMs));

        IEnumerable<string> Targets()
        {
            if (data.Recipients == DefenseRecipients.Enemies && data.StepMs is { } enemyStep)
            {
                yield return Fill("Defense.EnemyStep", Seconds(enemyStep), data.Orders.Count == 0 ? 1 : data.Orders.Max(o => o.Order));
            }

            if (data.Recipients != DefenseRecipients.Party)
            {
                yield break;
            }

            if (data.StepMs == null)
            {
                yield return loc.Get("Defense.OtherMembersUnknown");
            }
            else if (data.StepMs == 0)
            {
                yield return loc.Get("Defense.PartySimultaneous");
            }
            else
            {
                yield return Fill("Defense.PartyStep", Seconds(data.StepMs.Value));
                foreach (var last in new[] { defense.LastTarget(FullParty), defense.LastTarget(LightParty) }.OfType<DefenseLastTarget>())
                {
                    var measured = data.Orders.FirstOrDefault(o => o.Order == last.Order)?.Timing.Count ?? 0;
                    var key = last.Order == FullParty ? (last.IsMeasured ? "Defense.LastMeasured" : "Defense.LastComputed") : "Defense.FewerMembers";
                    yield return Fill(key, last.Order, Seconds(last.MedianMs), last.IsMeasured ? last.Count : measured,
                        loc.Get(last.IsMeasured ? "Defense.LastMeasuredMark" : "Defense.Computed").Trim().Trim('(', ')', '（', '）'));
                }
            }
        }

        string StatusName(DefenseStatusOnset s) => loc.Get("Defense.NameLanguage") == "en" ? s.NameEn : s.NameJa;
        string Status(DefenseStatusOnset s) => Fill(
            "Defense.DevStatusValue", $"0x{s.StatusId:X} {StatusName(s)}", s.Onset == DefenseOnsetKind.OnUse ? loc.Get("Defense.OnUse") : Fill("Defense.Value", Seconds(s.Timing.MedianMs)),
            s.Timing.Count);
        string Line(string key, string text) => $"{loc.Get(key)}: {text}";
        string Fill(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), values);
        static string Seconds(double ms) => (Math.Round(ms / 10, MidpointRounding.AwayFromZero) / 100).ToString("0.00", CultureInfo.InvariantCulture);
    }
}
