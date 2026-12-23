// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// 通常の範囲攻撃(または基本の範囲コンボの1GCDの平均)を 1.00 とした相対威力の行。通常表示は基準の名前と倍率だけ、詳細表示は対象数ごとの値、倍率の読み方を決める条件、根拠、詳しい条件の順、
/// 開発者表示はさらに全対象数の値と1次式を書く。基準の技自身と、範囲攻撃でない技には何も書かない。
/// </summary>
public sealed class RelativePotencyTooltipFormatter(ILocalizer loc, Func<uint, string> actionName)
{
    /// <summary>通常表示で、倍率が対象数で変わるときに代表として示す対象数。</summary>
    public static IReadOnlyList<int> RepresentativeTargets { get; } = [3, 5];

    /// <summary>詳細表示で、対象数ごとの値を示す範囲。</summary>
    public const int DetailedTargets = 5;

    /// <summary>
    /// そろえるまとまり。関連する数値と短い項目名だけを同じまとまりにする。条件名の付く長い項目名を同じまとまりに入れると、
    /// 注記や根拠の値の開始位置まで右へ押し出し、長い文が狭い列で折り返される。
    /// </summary>
    private const string Group = "perf:relative";

    /// <summary>倍率の読み方を決める注記(短い項目名だけ)。</summary>
    private const string NoteGroup = Group + ":note";

    /// <summary>資料別の推定値。注意は、短い項目名の別のまとまりにする。</summary>
    private const string EstimateGroup = Group + ":estimate";

    /// <summary>条件名の付く式。項目名が長い。</summary>
    private const string FormulaGroup = Group + ":formula";

    /// <summary>条件名の付く「多数の対象」。項目名が長い。</summary>
    private const string AsymptoteGroup = Group + ":asymptote";

    /// <summary>基準のコンボと攻撃の内訳。</summary>
    private const string BaselineGroup = Group + ":baseline";

    /// <summary>詳しい条件と、条件名の付かない根拠(短い項目名だけ)。長い文が多いので、項目名の長い「基準の平均威力」とは分ける。</summary>
    private const string DetailGroup = Group + ":detail";

    /// <summary>名前が長く、項目名にすると値の開始位置を押し出す条件。詳細表示の項目名は短くし、技の正式名は値の側に書く。</summary>
    private static readonly string[] ShortNamed = ["starEarly", "starGrown"];

    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Enum.GetNames<RelativeTimeBasis>().Select(n => $"Perf.Relative.Label.{n}"),
        .. Enum.GetNames<RelativeTimeBasis>().Select(n => $"Perf.Relative.Method.{n}"),
        .. Enum.GetNames<RelativeScenarioKind>().Select(n => $"Perf.Relative.Scenario.{n}"),
        .. Enum.GetNames<ValueBasis>().Select(n => $"Perf.Relative.Channel.{n}"),
        .. Enum.GetNames<RelativeConstraint>().Select(n => $"Perf.Relative.Constraint.{n}"),
        .. Enum.GetValues<RelativeConstraint>().Where(c => ConstraintNote.Of(c).HasBrief).Select(c => $"Perf.Relative.ConstraintBrief.{c}"),
        .. Enum.GetNames<ConstraintTopic>().Select(n => $"Perf.Relative.Topic.{n}"),
        .. Enum.GetNames<RelativeTimeBasis>().Select(n => $"Perf.Relative.MethodBrief.{n}"),
        "Perf.Relative.MethodBrief.SameGcdCombo", "Perf.Relative.MethodBrief.OffGcdCombo", "Perf.Relative.MethodBrief.PerUseOnlyCombo", "Perf.Relative.MethodBrief.State",
        "Perf.Relative.PremiseBrief", "Perf.Relative.PremiseStateBrief",
        .. Enum.GetNames<RelativeReason>().Select(n => $"Perf.Relative.Reason.{n}"),
        .. Enum.GetNames<RelativeTimeSource>().Select(n => $"Perf.Relative.Source.{n}"),
        .. Enum.GetNames<RelativeBaselineLabel>().Select(n => $"Perf.Relative.Baseline.{n}"),
        .. Enum.GetNames<RelativeBaselineNote>().Select(n => $"Perf.Relative.BaselineNote.{n}"),
        .. Enum.GetNames<ComboAssumption>().Select(n => $"Perf.Combo.Assumption.{n}"),
        .. RelativeRuleSet.LoadEmbedded().Conditions.Select(c => $"Perf.Relative.Condition.{c.Id}").Distinct(),
        "Perf.Relative.Baseline.AverageGcd", "Perf.Relative.BaselineLabel", "Perf.Relative.BaselineSteps", "Perf.Relative.AverageLabel", "Perf.Relative.Average",
        "Perf.Relative.BaselineNoteLabel", "Perf.Relative.Qualified", "Perf.Relative.QualifierList", "Perf.Relative.After", "Perf.Relative.Or", "Perf.Relative.Arrow",
        .. Enum.GetValues<RelativeBaselineLabel>().Where(StatesAverage).Select(n => $"Perf.Relative.BaselineAverage.{n}"),
        "Perf.Relative.Label.OffGcdAverage", "Perf.Relative.StateList", "Perf.Relative.NotAfter", "Perf.Relative.OmittedLabel", "Perf.Relative.Omitted", "Perf.Relative.OmittedDiffers",
        "Perf.Practical.StatePrefix", "Perf.Practical.Condition.Without",
        .. RelativeRuleSet.LoadEmbedded().States.Select(s => $"Perf.Relative.State.{s.Id}"),
        .. RelativeRuleSet.LoadEmbedded().States.SelectMany(s => s.Levels.Select(l => l.Trait).Append(s.SharedTrait)).Distinct().Select(t => $"Perf.Relative.Trait.{t}"),
        .. Enum.GetNames<SpellAspect>().Select(n => $"Perf.Relative.Aspect.{n}"),
        "Perf.Relative.StateBaseline", "Perf.Relative.StateQualifier", "Perf.Relative.StateQualifierMaximum", "Perf.Relative.SharedHeading", "Perf.Relative.Method.State",
        "Perf.Relative.StacksOne", "Perf.Relative.Stacks", "Perf.Relative.StacksRange", "Perf.Relative.StacksMaximum", "Perf.Relative.AtStacks", "Perf.Relative.StackFactor", "Perf.Relative.StackTime",
        "Perf.Relative.NamedValue", "Perf.Relative.AnyTargets", "Perf.Relative.FactorLabel", "Perf.Relative.Factor", "Perf.Relative.FactorSame", "Perf.Relative.FactorNone",
        "Perf.Relative.FactorSource", "Perf.Relative.FactorSourceLabel", "Perf.Relative.FactorShared", "Perf.Relative.TraitName", "Perf.Relative.ActionTimeLabel", "Perf.Relative.ActionTime",
        "Perf.Relative.CastSeconds", "Perf.Relative.CastHalved", "Perf.Relative.CastInstant", "Perf.Relative.PremiseState",
        .. Enum.GetNames<PetKind>().Select(n => $"Perf.Relative.PetQualifier.{n}"),
        .. RelativeRuleSet.LoadEmbedded().Pets.SelectMany(p => p.Estimates.Select(e => $"Perf.Relative.PetSource.{e.Id}")).Distinct(),
        .. Enum.GetNames<PetEstimateCondition>().Select(n => $"Perf.Relative.PetEstimate.{n}"),
        .. ShortNamed.Select(id => $"Perf.Relative.ConditionShort.{id}"), "Perf.Relative.ShortQualifier",
        "Perf.Relative.PetEstimateLabel", "Perf.Relative.PetUnknownLabel", "Perf.Relative.PetUnknown", "Perf.Relative.HitsLabel", "Perf.Relative.OrderLabel", "Perf.Relative.DevPet",
        "Perf.Relative.Unconditional", "Perf.Relative.Minimum", "Perf.Relative.UseLabel", "Perf.Relative.DevBaseline",
        "Perf.Relative.Label.OffGcdCombo", "Perf.Relative.Label.PerUsePreparation", "Perf.Relative.Method.SameGcdCombo", "Perf.Relative.Method.OffGcdCombo", "Perf.Relative.Method.PerUseOnlyCombo",
        "Perf.Relative.Line", "Perf.Relative.Heading", "Perf.Relative.Ratio", "Perf.Relative.At", "Perf.Relative.AtOne", "Perf.Relative.AtRow", "Perf.Relative.AtList", "Perf.Relative.Constant",
        "Perf.Relative.Indeterminate", "Perf.Relative.DetailHeading", "Perf.Relative.Values", "Perf.Relative.Formula", "Perf.Relative.FormulaLabel",
        "Perf.Relative.MethodLabel", "Perf.Relative.TimeLabel", "Perf.Relative.Time.Channel", "Perf.Relative.Time.Gcd", "Perf.Relative.Time.Corrected",
        "Perf.Relative.Time.Assumed", "Perf.Relative.Time.OffGcd", "Perf.Relative.Time.OffGcdCharges", "Perf.Relative.Label.ChannelUnmeasured", "Perf.Relative.PremiseShort", "Perf.Relative.DevConstraints",
        "Perf.Relative.Asymptote", "Perf.Relative.AsymptoteLabel", "Perf.Relative.PremiseLabel", "Perf.Relative.Premise",
        "Perf.Relative.ReasonLabel", "Perf.Relative.Uses", "Perf.Relative.Ticks", "Perf.Relative.AsymptoteLabelOf", "Perf.Relative.DevRows", "Perf.Relative.DevLinear",
    ];

    /// <summary>詳細表示で、ほかの行と同じ内容になるので書かない制約(値は開発者表示と診断 JSON に残す)。</summary>
    private static readonly RelativeConstraint[] StatedElsewhere = [RelativeConstraint.CurrentRecast]; // 時間の行の出どころに書く

    /// <summary>通常表示で、スタック数ごとの行を並べる上限。超えるなら、最大のスタック数だけを書く。</summary>
    private const int MaximumNormalStacks = 2;

    /// <param name="premiseStated">同じ Tooltip の比較条件に、バフなどを含めない理論値だと書いてあるか。書いてあれば繰り返さない。</param>
    /// <param name="included">同じ Tooltip の実戦向けの比較が含めた追加攻撃。相対威力が含めないなら、計算範囲が違うことを書く。</param>
    public IReadOnlyList<TooltipLine> Lines(
        TooltipDisplayMode mode, IReadOnlyList<RelativePotencyResult> results, bool premiseStated = false, IReadOnlySet<uint>? included = null)
    {
        var lines = new List<TooltipLine>();
        var shown = results.Where(r => !r.Reasons.Contains(RelativeReason.NotArea)).ToList();
        if (mode != TooltipDisplayMode.Normal && shown.Count > 0 && shown.All(r => r is { State: not null, Computed: true }))
        {
            return [.. StateDetailed(shown, mode == TooltipDisplayMode.Developer)];
        }

        foreach (var result in shown)
        {
            if (mode == TooltipDisplayMode.Normal)
            {
                lines.AddRange(Normal(result));
            }
            else
            {
                lines.AddRange(Detailed(result, mode == TooltipDisplayMode.Developer, premiseStated, included));
            }
        }

        return lines;
    }

    /// <summary>
    /// 「スキャッターガン比：3体 4.23倍、5体 4.06倍」。比べ方(1回あたり、時間あたり、アビリティの換算)は項目名に書く。
    /// 条件で倍率が変わるなら、条件ごとの行に分ける。
    /// </summary>
    private IEnumerable<TooltipLine> Normal(RelativePotencyResult result)
    {
        var label = Label(result);
        var after = After(result) ?? (result.State is { } state ? StateName(state, result.StackGroups.Count > 1) : null);
        if (result.Pet is { } pet && result.Computed)
        {
            // 倍率が説明文の威力だけの比で、補正を含まないことを、項目名に必ず書く。
            after = string.Join(loc.Get("Perf.Relative.QualifierList"), new[] { after, loc.Get($"Perf.Relative.PetQualifier.{pet.Kind}") }.OfType<string>());
        }

        if (!result.Computed)
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.Line", Qualified(label, after, null), loc.Get("Perf.Relative.Indeterminate")));
            yield break;
        }

        var scenarios = result.Scenarios;
        if (scenarios.Count > MaximumNormalStacks && scenarios.All(s => s.Condition?.Kind == PotencyConditionKind.StackCount))
        {
            scenarios = [scenarios.MaxBy(s => s.Condition!.Count)!];
        }

        if (scenarios is [var only])
        {
            // 1つだけでも、条件付きの値なら条件を項目名に書く。
            var condition = only.Condition != null || only.Kind is RelativeScenarioKind.FullDuration or RelativeScenarioKind.FullSequence ? ScenarioName(result, only) : null;
            yield return TooltipLine.Required(Fill("Perf.Relative.Line", Qualified(label, after, condition), Brief(only)));
            yield break;
        }

        yield return TooltipLine.Required(Fill("Perf.Relative.Heading", Qualified(label, after, null)));
        foreach (var scenario in scenarios)
        {
            yield return TooltipLine.Required(TooltipRow.Item(Group, ScenarioName(result, scenario), Brief(scenario)));
        }
    }

    /// <summary>「基本範囲コンボ比（ブレード・オブ・フェイスの後）」。</summary>
    private string Qualified(string label, params string?[] qualifiers)
    {
        if (string.Join(loc.Get("Perf.Relative.QualifierList"), qualifiers.OfType<string>()) is not { Length: > 0 } text)
        {
            return label;
        }

        // 比べ方の括弧がすでにあれば、括弧を2つ並べずに1つにまとめる。
        return label[^1] is ')' or '）' ? $"{label[..^1]}{loc.Get("Perf.Relative.QualifierList")}{text}{label[^1]}" : Fill("Perf.Relative.Qualified", label, text);
    }

    private string? After(RelativePotencyResult result) => result.After.Count == 0
        ? null
        : Fill("Perf.Relative.After", string.Join(loc.Get("Perf.Relative.Or"), result.After.Select(actionName)));

    /// <summary>基準の名前。コンボが1手だけのレベルでは、技の名前。</summary>
    private string BaselineName(RelativePotencyResult result) => result.BaselineCombo == null && (result.Computed || result.Rule.Baseline.Kind == RelativeBaselineKind.Action)
        ? actionName(result.BaselineActionId)
        : loc.Get($"Perf.Relative.Baseline.{result.Rule.Baseline.Label}");

    /// <summary>名前だけでは何手分の威力が 1.00 か分からない基準。倍率の項目名に、1GCDの平均だと書く。</summary>
    private static bool StatesAverage(RelativeBaselineLabel label) => label == RelativeBaselineLabel.Dualcast;

    /// <summary>倍率の項目名と見出しに書く、1.00 とした量の名前。</summary>
    private string RatioName(RelativePotencyResult result) => StatesAverage(result.Rule.Baseline.Label)
        ? loc.Get($"Perf.Relative.BaselineAverage.{result.Rule.Baseline.Label}")
        : BaselineName(result);

    /// <summary>「アストラルファイアの効果中」。スタック数で倍率が変わるなら、最大の値だと分かるように「アストラルファイア最大3スタック時」。</summary>
    private string StateName(RelativeStateInfo state, bool stackDependent) =>
        Fill(stackDependent ? "Perf.Relative.StateQualifierMaximum" : "Perf.Relative.StateQualifier", loc.Get($"Perf.Relative.State.{state.Id}"), state.Stacks);

    /// <summary>
    /// 属性状態ごとの詳細。基準・倍率・式・補正・行動時間は状態ごとに書き、どの状態でも同じ文になる行(比べ方、根拠、制約、前提)は、最後に一度だけ書く。
    /// 状態が1つだけなら、分けずに続けて書く。
    /// </summary>
    private IEnumerable<TooltipLine> StateDetailed(IReadOnlyList<RelativePotencyResult> results, bool developer)
    {
        var notes = results.Select(r => StateNotes(r).ToList()).ToList();
        // TooltipLine は行の区切りをリストで持ち、record の比較では同じ文でも一致しないので、文で比べる。
        var shared = results.Count > 1 ? notes[0].Where(n => notes.All(o => o.Any(l => l.Text == n.Text))).ToList() : [];
        foreach (var (result, own) in results.Zip(notes))
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.DetailHeading", Fill("Perf.Relative.StateBaseline", loc.Get($"Perf.Relative.State.{result.State!.Id}"), RatioName(result))));
            foreach (var line in StateRows(result).Concat(own.ExceptBy(shared.Select(l => l.Text), l => l.Text)))
            {
                yield return line;
            }

            if (developer)
            {
                foreach (var line in Asymptotes(result).Concat(result.LowerStacks.Prepend(result).SelectMany(DeveloperRows)))
                {
                    yield return line;
                }
            }
        }

        if (shared.Count > 0)
        {
            yield return TooltipLine.Required(loc.Get("Perf.Relative.SharedHeading"));
            foreach (var line in shared)
            {
                yield return line;
            }
        }
    }

    /// <summary>スタック数ごとの倍率(同じ倍率はまとめる)と、最大スタックでの式・補正・行動時間。</summary>
    private IEnumerable<TooltipLine> StateRows(RelativePotencyResult result)
    {
        var (s, groups) = (result.State!, result.StackGroups);
        foreach (var group in groups)
        {
            var name = StackName(group.Stacks);
            var maximum = group.Results[0] == result;
            yield return TooltipLine.Required(TooltipRow.Item(Group, maximum && group.Stacks.Count == 1 ? Fill("Perf.Relative.StacksMaximum", name) : name, StackValues(result, group, maximum)));
        }

        // 式と補正は最大スタックの値で書く。補正がどちらにも掛からなければ、どのスタック数でも同じ式になる。
        var fixedFormula = s is { ActionFactor: 1, BaselineFactor: 1 } && groups.Count == 1;
        string At(string label) => fixedFormula ? label : Fill("Perf.Relative.AtStacks", label, StackName([s.Stacks]));
        foreach (var scenario in result.Scenarios)
        {
            var label = Named(result, scenario) ? Fill("Perf.Relative.FormulaLabel", ScenarioName(result, scenario)) : loc.Get("Perf.Relative.Formula");
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(fixedFormula && !Named(result, scenario) ? DetailGroup : FormulaGroup, At(label), Formula(result, scenario)));
        }

        string Aspect(SpellAspect a) => loc.Get($"Perf.Relative.Aspect.{a}");
        var (action, baseline) = (actionName(result.ActionId), actionName(result.BaselineActionId));
        yield return s.ActionAspect == s.BaselineAspect && s.ActionFactor != 1
            ? TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(DetailGroup, loc.Get("Perf.Relative.FactorLabel"), Fill("Perf.Relative.FactorSame", Aspect(s.ActionAspect))))
            : TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(fixedFormula ? DetailGroup : FormulaGroup, fixedFormula ? loc.Get("Perf.Relative.FactorLabel") : At(loc.Get("Perf.Relative.FactorLabel")),
                fixedFormula ? loc.Get("Perf.Relative.FactorNone") : Fill("Perf.Relative.Factor", action, Aspect(s.ActionAspect), Number(s.ActionFactor), baseline, Aspect(s.BaselineAspect), Number(s.BaselineFactor))));

        string Cast(decimal seconds, bool halved) => seconds == 0 ? loc.Get("Perf.Relative.CastInstant") : Fill(halved ? "Perf.Relative.CastHalved" : "Perf.Relative.CastSeconds", Number(seconds));
        var sameTime = result.LowerStacks.All(r => (r.ActionSeconds, r.BaselineGcdSeconds) == (result.ActionSeconds, result.BaselineGcdSeconds));
        yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(sameTime ? DetailGroup : FormulaGroup, sameTime ? loc.Get("Perf.Relative.ActionTimeLabel") : At(loc.Get("Perf.Relative.ActionTimeLabel")),
            Fill("Perf.Relative.ActionTime", action, Number(result.ActionSeconds ?? 0), Cast(s.ActionCastSeconds, s.ActionCastHalved),
                baseline, Number(result.BaselineGcdSeconds ?? 0), Cast(s.BaselineCastSeconds, false), loc.Get($"Perf.Relative.Source.{result.TimeSource}"))));
        if (result.Rule.Baseline.Note is { } note)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(DetailGroup, loc.Get("Perf.Relative.BaselineNoteLabel"), loc.Get($"Perf.Relative.BaselineNote.{note}")));
        }
    }

    /// <summary>ほかの属性状態と同じ文になることがある行。比べ方、補正の根拠、制約、前提。</summary>
    private IEnumerable<TooltipLine> StateNotes(RelativePotencyResult result)
    {
        var s = result.State!;
        yield return Method("State", string.Empty);
        // スタック数で変わることは倍率の行に、詠唱が GCD より長いことは行動時間の行に書く。
        var constraints = result.Constraints.Except(StatedElsewhere).Except([RelativeConstraint.StackDependent, RelativeConstraint.CastLongerThanGcd]).ToList();
        foreach (var constraint in constraints.Where(IsImportant))
        {
            yield return Constraint(NoteGroup, constraint);
        }

        var traits = result.LowerStacks.Reverse().Append(result).Select(r => loc.Get($"Perf.Relative.Trait.{r.State!.Trait}"));
        yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(NoteGroup, loc.Get("Perf.Relative.FactorSourceLabel"),
            Fill("Perf.Relative.FactorSource", string.Join(loc.Get("Perf.Relative.AtList"), traits.Select(t => Fill("Perf.Relative.TraitName", t))))
            + (s.SharedTrait is { } shared ? Fill("Perf.Relative.FactorShared", loc.Get($"Perf.Relative.Trait.{shared}")) : string.Empty)));

        foreach (var constraint in constraints.Where(c => !IsImportant(c)))
        {
            yield return Constraint(NoteGroup, constraint);
        }

        yield return Premise(NoteGroup, "Perf.Relative.PremiseState", "Perf.Relative.PremiseStateBrief");
    }

    /// <summary>
    /// 比べ方。時間あたりか1回あたりか、GCD の換算かで倍率の意味が変わるので、詳しい条件を隠しても短い注記を残す。
    /// </summary>
    private TooltipLine Method(string method, string baseName) => TooltipLine.WithBrief(
        TooltipInfoKind.Conditions,
        TooltipRow.Item(NoteGroup, loc.Get("Perf.Relative.MethodLabel"), Fill($"Perf.Relative.Method.{method}", baseName)),
        TooltipRow.Item(NoteGroup, loc.Get("Perf.Relative.MethodLabel"), loc.Get($"Perf.Relative.MethodBrief.{method}")));

    /// <summary>含めないもの。説明文の威力だけの理論値であることは、同じ Tooltip のほかの行に必須の注記がなければ、短い注記で残す。</summary>
    private TooltipLine Premise(string group, string key, string? brief)
    {
        string Row(string name, string text) => TooltipRow.Item(name, loc.Get("Perf.Relative.PremiseLabel"), loc.Get(text));
        return brief == null
            ? TooltipLine.Of(TooltipInfoKind.Conditions, Row(group, key))
            : TooltipLine.WithBrief(TooltipInfoKind.Conditions, Row(group, key), Row(NoteGroup, brief));
    }

    /// <summary>結果の読み方を変える制約か。倍率のすぐ後に書き、詳しい説明を隠しても必須の文を残す。</summary>
    private static bool IsImportant(RelativeConstraint constraint) => ConstraintNote.Of(constraint) is { Kind: TooltipInfoKind.Required } or { HasBrief: true };

    /// <summary>制約の1行。項目名は、何についての制約かを書く(「制約」を行ごとに繰り返さない)。</summary>
    private TooltipLine Constraint(string group, RelativeConstraint constraint)
    {
        var note = ConstraintNote.Of(constraint);
        string Row(string key) => TooltipRow.Item(group, loc.Get($"Perf.Relative.Topic.{note.Topic}"), loc.Get($"Perf.Relative.{key}.{constraint}"));
        return note.HasBrief ? TooltipLine.WithBrief(note.Kind, Row("Constraint"), Row("ConstraintBrief")) : TooltipLine.Of(note.Kind, Row("Constraint"));
    }

    /// <summary>「3スタック」「1〜3スタック」「1・3スタック」。</summary>
    private string StackName(IReadOnlyList<int> stacks) => stacks switch
    {
        [1] => loc.Get("Perf.Relative.StacksOne"),
        [var only] => Fill("Perf.Relative.Stacks", only),
        _ when stacks[^1] - stacks[0] == stacks.Count - 1 => Fill("Perf.Relative.Stacks", Fill("Perf.Relative.StacksRange", stacks[0], stacks[^1])),
        _ => Fill("Perf.Relative.Stacks", string.Join(loc.Get("Perf.Relative.Or"), stacks)),
    };

    /// <summary>1行にまとめた倍率。最大でないスタック数には、最大のときと違う補正と行動時間を短く添える。</summary>
    private string StackValues(RelativePotencyResult maximum, RelativeStackGroup group, bool isMaximum)
    {
        var result = group.Results[0];
        var constant = result.Scenarios.All(s => s.IsConstant);
        var separator = loc.Get("Perf.Relative.AtList");
        string Values(RelativeScenario s) => s.IsConstant ? Ratio(s.RatioAt(1)) : TargetValues(s);
        var values = result.Scenarios is [var only]
            ? Values(only)
            : string.Join(separator, result.Scenarios.Select(s => Fill("Perf.Relative.NamedValue", ScenarioName(result, s), Values(s))));
        var remarks = new List<string>();
        if (isMaximum && constant)
        {
            remarks.Add(loc.Get("Perf.Relative.AnyTargets"));
        }

        var state = result.State!;
        if (!isMaximum && group.Results.All(r => (r.State!.ActionFactor, r.State.BaselineFactor) == (state.ActionFactor, state.BaselineFactor)))
        {
            remarks.Add(TooltipRow.Unbroken(Fill("Perf.Relative.StackFactor", Number(state.ActionFactor), Number(state.BaselineFactor))));
        }

        if (!isMaximum && (result.ActionSeconds, result.BaselineGcdSeconds) != (maximum.ActionSeconds, maximum.BaselineGcdSeconds))
        {
            remarks.Add(Fill("Perf.Relative.StackTime", Number(result.ActionSeconds ?? 0), Number(result.BaselineGcdSeconds ?? 0)));
        }

        return remarks.Count == 0 ? values : Fill("Perf.Relative.Qualified", values, string.Join(loc.Get("Perf.Relative.QualifierList"), remarks));
    }

    /// <summary>「1体 4.00、2体 3.50、…」。対象数と倍率の間では折り返さない。</summary>
    private string TargetValues(RelativeScenario scenario) => string.Join(
        loc.Get("Perf.Relative.AtList"), Enumerable.Range(1, DetailedTargets).Select(n => TooltipRow.Unbroken(Fill(n == 1 ? "Perf.Relative.AtOne" : "Perf.Relative.AtRow", n, Ratio(scenario.RatioAt(n))))));

    private IEnumerable<TooltipLine> Detailed(RelativePotencyResult result, bool developer, bool premiseStated, IReadOnlySet<uint>? included)
    {
        var baseName = BaselineName(result);
        yield return TooltipLine.Required(Fill("Perf.Relative.DetailHeading", RatioName(result)));
        if (!result.Computed)
        {
            foreach (var reason in result.Reasons)
            {
                yield return TooltipLine.Required(TooltipRow.Item(Group, loc.Get("Perf.Relative.ReasonLabel"), loc.Get($"Perf.Relative.Reason.{reason}")));
            }

            yield break;
        }

        if (After(result) is { } after)
        {
            yield return TooltipLine.Required(TooltipRow.Item(result.Scenarios.Any(s => Named(result, s)) ? Group : NoteGroup, loc.Get("Perf.Relative.UseLabel"), after));
        }

        foreach (var scenario in result.Scenarios)
        {
            var values = scenario.IsConstant
                ? Fill("Perf.Relative.Constant", Ratio(scenario.RatioAt(1)))
                : TargetValues(scenario);
            if (IsShortNamed(scenario))
            {
                values = Fill("Perf.Relative.ShortQualifier", actionName(scenario.Condition!.ActionId), values);
            }

            var label = Named(result, scenario) ? DetailName(result, scenario) : loc.Get("Perf.Relative.Values");
            yield return TooltipLine.Required(TooltipRow.Item(Named(result, scenario) ? Group : NoteGroup, label, values));
        }

        // 倍率の意味を決めるもの(比べ方、結果の読み方を変える制約、含めない効果)を、倍率のすぐ後に書く。
        // コンボが基準なら、1回ではなく1GCDの平均と比べることを書く。
        var method = result.BaselineCombo != null && result.Basis is (RelativeTimeBasis.SameGcd or RelativeTimeBasis.OffGcd or RelativeTimeBasis.PerUseOnly)
            ? $"{result.Basis}Combo"
            : result.Basis.ToString();
        yield return Method(method, baseName);
        var constraints = result.Constraints.Except(StatedElsewhere).ToList();
        foreach (var constraint in constraints.Where(IsImportant))
        {
            yield return Constraint(NoteGroup, constraint);
        }

        if (result.Pet is { Estimates.Count: 0 })
        {
            yield return TooltipLine.Required(TooltipRow.Item(NoteGroup, loc.Get("Perf.Relative.PetUnknownLabel"), loc.Get("Perf.Relative.PetUnknown")));
        }

        foreach (var omitted in result.Omitted)
        {
            var (action, requires) = (actionName(omitted.ActionId), actionName(omitted.RequiresActionId));
            yield return TooltipLine.Required(TooltipRow.Item(NoteGroup, loc.Get("Perf.Relative.OmittedLabel"),
                Fill("Perf.Relative.Omitted", action, requires) + (included?.Contains(omitted.ActionId) == true ? Fill("Perf.Relative.OmittedDiffers", action, requires) : string.Empty)));
        }

        // 資料別の推定値と、その読み方の注意は、離さずに続けて書く。
        foreach (var line in Estimates(result).Concat(constraints.Where(IsAboutEstimate).Select(c => Constraint($"{EstimateGroup}:note", c))))
        {
            yield return line;
        }

        foreach (var scenario in result.Scenarios)
        {
            var label = Named(result, scenario)
                ? Fill("Perf.Relative.FormulaLabel", DetailName(result, scenario))
                : loc.Get("Perf.Relative.Formula");
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(Named(result, scenario) ? FormulaGroup : result.BaselineCombo != null ? BaselineGroup : DetailGroup, label, Formula(result, scenario)));
        }

        // 場合が多い技(ステップの成功回数など)では、行が増えすぎるので開発者表示だけに書く。
        if (developer || result.Scenarios.Count <= MaximumNormalStacks)
        {
            foreach (var line in Asymptotes(result))
            {
                yield return line;
            }
        }

        foreach (var line in PetEvidence(result))
        {
            yield return line;
        }

        if (result.BaselineCombo is { } combo)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(BaselineGroup, loc.Get("Perf.Relative.BaselineLabel"),
                Fill("Perf.Relative.BaselineSteps", string.Join(loc.Get("Perf.Relative.Arrow"), combo.Steps.Select(actionName)), combo.GcdCount)));
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(BaselineGroup, loc.Get("Perf.Relative.AverageLabel"),
                Fill("Perf.Relative.Average", LinearText(combo.Cycle), combo.GcdCount, LinearText(result.BaselinePerUse))));
            foreach (var assumption in combo.Assumptions)
            {
                yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(BaselineGroup, loc.Get("Perf.Relative.BaselineNoteLabel"), loc.Get($"Perf.Combo.Assumption.{assumption}")));
            }
        }

        if (result.Rule.Baseline.Note is { } note)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(DetailGroup, loc.Get("Perf.Relative.BaselineNoteLabel"), loc.Get($"Perf.Relative.BaselineNote.{note}")));
        }

        if (Time(result, baseName) is { } time)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(DetailGroup, loc.Get("Perf.Relative.TimeLabel"), time));
        }

        foreach (var constraint in constraints.Where(c => !IsImportant(c) && !IsAboutEstimate(c)))
        {
            yield return Constraint(DetailGroup, constraint);
        }

        yield return premiseStated ? Premise(DetailGroup, "Perf.Relative.PremiseShort", null) : Premise(DetailGroup, "Perf.Relative.Premise", "Perf.Relative.PremiseBrief");

        if (developer)
        {
            foreach (var line in DeveloperRows(result))
            {
                yield return line;
            }
        }
    }

    /// <summary>資料別の推定値についての注意か。</summary>
    private static bool IsAboutEstimate(RelativeConstraint constraint) => ConstraintNote.Of(constraint).Topic == ConstraintTopic.Estimate;

    /// <summary>
    /// 補正込みの推定。資料ごとに分けて書く(平均しない)。確定した結果ではないので補足とし、出典と推定の条件は同じ行に書いて離さない。
    /// 隠しても、倍率が補正を反映していないことは必須の注記(攻撃の主体)に残る。
    /// </summary>
    private IEnumerable<TooltipLine> Estimates(RelativePotencyResult result)
    {
        foreach (var estimate in result.Pet?.Estimates ?? [])
        {
            var values = string.Join(loc.Get("Perf.Relative.AtList"), result.Scenarios.Select(s => s with { Action = s.Action.Scale(estimate.Factor) })
                .Select(s => s.IsConstant ? Ratio(s.RatioAt(1)) : TargetValues(s)));
            yield return TooltipLine.Of(TooltipInfoKind.Supplement, TooltipRow.Item(EstimateGroup, loc.Get("Perf.Relative.PetEstimateLabel"),
                Fill($"Perf.Relative.PetEstimate.{estimate.Condition}", values, Number(estimate.Factor), loc.Get($"Perf.Relative.PetSource.{estimate.Id}"))));
        }
    }

    /// <summary>指示で実行される攻撃と、自動的に続く攻撃の内訳。</summary>
    private IEnumerable<TooltipLine> PetEvidence(RelativePotencyResult result)
    {
        if (result.Pet != null && result.OrderedActionId != 0)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(BaselineGroup, loc.Get("Perf.Relative.OrderLabel"), actionName(result.OrderedActionId)));
        }

        foreach (var scenario in result.Scenarios.Where(s => result.Pet != null && s.Hits.Count > 0))
        {
            yield return TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(BaselineGroup, loc.Get("Perf.Relative.HitsLabel"),
                string.Join(loc.Get("Perf.Relative.Arrow"), scenario.Hits.Select(h => $"{actionName(h.ActionId)} "
                    + (h.Additional == 0 ? Number(h.Main) : LinearText(new(h.Main - h.Additional, h.Additional)))))));
        }
    }

    /// <summary>対象が多いときに近づく倍率。</summary>
    private IEnumerable<TooltipLine> Asymptotes(RelativePotencyResult result)
    {
        foreach (var scenario in result.Scenarios.Where(s => !s.IsConstant && s.Asymptote != null))
        {
            var label = Named(result, scenario)
                ? Fill("Perf.Relative.AsymptoteLabelOf", ScenarioName(result, scenario))
                : loc.Get("Perf.Relative.AsymptoteLabel");
            yield return TooltipLine.Of(TooltipInfoKind.Supplement, TooltipRow.Item(Named(result, scenario) ? AsymptoteGroup : result.BaselineCombo != null ? BaselineGroup : DetailGroup, label, Fill("Perf.Relative.Asymptote", Ratio(scenario.Asymptote!.Value))));
        }
    }

    /// <summary>開発者表示の行。1次式、全対象数の値、制約、基準のコンボ。</summary>
    private IEnumerable<TooltipLine> DeveloperRows(RelativePotencyResult result)
    {
        yield return TooltipLine.Required(Fill("Perf.Relative.DevLinear", result.State is { } state ? $"{result.Rule.Id}({state.Stacks})" : result.Rule.Id, result.BaselineUses.ToString("0.####", CultureInfo.InvariantCulture),
            loc.Get($"Perf.Relative.Source.{result.TimeSource}"),
            string.Join(" / ", result.Scenarios.Select(s => $"{DevName(s)}: {Number(s.Action.Intercept)}+{Number(s.Action.Slope)}N ÷ {Number(s.Baseline.Intercept)}+{Number(s.Baseline.Slope)}N"))));
        foreach (var scenario in result.Scenarios)
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.DevRows", DevName(scenario),
                string.Join(", ", scenario.Rows.Select(r => $"{r.Targets}:{Number(r.Action)}/{Number(r.Baseline)}={r.Ratio.ToString("0.0000", CultureInfo.InvariantCulture)}"))));
        }

        if (result.Constraints.Count > 0)
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.DevConstraints", string.Join(", ", result.Constraints)));
        }

        if (result.Pet is { } pet)
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.DevPet", pet.Id, pet.Kind, string.Join(" / ", pet.Estimates.Select(e => $"{e.Id} ×{Number(e.Factor)} ({e.Patch}, Lv{e.MinimumLevel}+, {e.Condition})")), pet.Evidence));
        }

        if (result.BaselineCombo is { } used)
        {
            yield return TooltipLine.Required(Fill("Perf.Relative.DevBaseline", used.ComboId, string.Join(", ", used.Steps), used.GcdCount,
                $"{Number(used.Cycle.Intercept)}+{Number(used.Cycle.Slope)}N"));
        }
    }

    /// <summary>通常表示の倍率。一定なら1つ、変わるなら代表の対象数(3体・5体)。</summary>
    private string Brief(RelativeScenario scenario) => scenario.IsConstant
        ? Fill("Perf.Relative.Ratio", Ratio(scenario.RatioAt(1)))
        : string.Join(loc.Get("Perf.Relative.AtList"), RepresentativeTargets.Select(n => Fill("Perf.Relative.At", n, Fill("Perf.Relative.Ratio", Ratio(scenario.RatioAt(n))))));

    /// <summary>場合の名前。構え続ける技は「10回（時間から推定）」のように、回数と根拠で区別する。</summary>
    private string ScenarioName(RelativePotencyResult result, RelativeScenario scenario) => scenario switch
    {
        { TickBasis: { } basis, Ticks: { } ticks } => Fill($"Perf.Relative.Channel.{basis}", ticks),
        { Condition: { Kind: PotencyConditionKind.State, ActionId: 0 } c } => Fill("Perf.Practical.StatePrefix", loc.Get($"Perf.Relative.Condition.{c.Id}")),
        { Condition: { } c } => Fill($"Perf.Relative.Condition.{c.Id}", c.ActionId != 0 ? actionName(c.ActionId) : string.Empty, c.Count),
        { Kind: RelativeScenarioKind.Direct } when result.Scenarios.Any(s => s.Condition?.Kind == PotencyConditionKind.ScalingMaximum) => loc.Get("Perf.Relative.Minimum"),
        { Kind: RelativeScenarioKind.Direct } when result.Scenarios.Count > 1 => WithoutConditions(result),
        _ => loc.Get($"Perf.Relative.Scenario.{scenario.Kind}"),
    };

    private static bool IsShortNamed(RelativeScenario scenario) => scenario.Condition is { } c && ShortNamed.Contains(c.Id);

    /// <summary>詳細表示の項目名。長い条件名は、短い名前にする。</summary>
    private string DetailName(RelativePotencyResult result, RelativeScenario scenario) =>
        IsShortNamed(scenario) ? loc.Get($"Perf.Relative.ConditionShort.{scenario.Condition!.Id}") : ScenarioName(result, scenario);

    /// <summary>
    /// どの条件も満たさない場合の名前。「条件なし」は、いつでもその威力になるように読めるので、満たしていない条件を書く
    /// (「乱れ撃ちの効果なし」「祖霊降ろしの後以外」)。状態の書き方は、逆転する対象数の比較とそろえる。
    /// </summary>
    private string WithoutConditions(RelativePotencyResult result)
    {
        var conditions = result.Scenarios.Select(s => s.Condition).OfType<RelativeScenarioCondition>().ToList();
        return conditions.All(c => c is { Kind: PotencyConditionKind.State, ActionId: 0 })
            ? Fill("Perf.Practical.Condition.Without", string.Join(loc.Get("Perf.Relative.StateList"), conditions.Select(c => loc.Get($"Perf.Relative.Condition.{c.Id}"))))
            : conditions.All(c => c.Id == "after") ? Fill("Perf.Relative.NotAfter", string.Join(loc.Get("Perf.Relative.Or"), conditions.Select(c => actionName(c.ActionId))))
            : loc.Get("Perf.Relative.Unconditional");
    }

    /// <summary>「倍率」ではなく、場合の名前を書くか。</summary>
    private static bool Named(RelativePotencyResult result, RelativeScenario scenario) =>
        result.Scenarios.Count > 1 || scenario.Condition != null || scenario.Kind is RelativeScenarioKind.FullDuration or RelativeScenarioKind.FullSequence;

    private static string DevName(RelativeScenario scenario) => scenario.TickBasis is { } basis ? $"{scenario.Kind}({scenario.Ticks}, {basis})"
        : scenario.Condition is { } c ? $"{scenario.Kind}({c.Id}{(c.Count > 0 ? $" {c.Count}" : string.Empty)}{(c.ActionId != 0 ? $" {c.ActionId}" : string.Empty)})"
        : scenario.Kind.ToString();

    private string Label(RelativePotencyResult result) => Fill(
        result.Constraints.Contains(RelativeConstraint.TicksUnmeasured)
            ? "Perf.Relative.Label.ChannelUnmeasured"
            : result.Constraints.Contains(RelativeConstraint.PreparationNotIncluded) ? "Perf.Relative.Label.PerUsePreparation"
            : result.Basis == RelativeTimeBasis.OffGcd && result.Computed && StatesAverage(result.Rule.Baseline.Label) ? "Perf.Relative.Label.OffGcdAverage"
            : result.Basis == RelativeTimeBasis.OffGcd && result.BaselineCombo != null ? "Perf.Relative.Label.OffGcdCombo"
            : $"Perf.Relative.Label.{(result.Computed ? result.Basis : RelativeTimeBasis.SameGcd)}",
        RatioName(result), Number(result.ActionSeconds ?? 0));

    /// <summary>「(660 + 495×(N-1)) ÷ (130×N)」。継続効果は1体あたりの回数を書く。基準を複数回使う時間なら回数を掛ける。</summary>
    private string Formula(RelativePotencyResult result, RelativeScenario scenario)
    {
        var parts = new List<string>();
        if (scenario.DirectMain is { } main)
        {
            var additional = scenario.DirectAdditional ?? main;
            parts.Add(additional == main ? $"{Number(main)}×N" : $"{Number(main)} + {Number(additional)}×(N-1)");
        }

        if (scenario.PerTick is { } per && scenario.Ticks is { } ticks)
        {
            parts.Add($"{Number(per)}×{Fill("Perf.Relative.Ticks", ticks)}×N");
        }

        // コンボの平均が割り切れなければ、丸めた値ではなく合計÷GCD数で書く。
        var baseText = result.BaselineCombo is { } combo && (!IsShort(result.BaselinePerUse.Intercept) || !IsShort(result.BaselinePerUse.Slope))
            ? combo.Cycle.Intercept == 0 ? $"{Number(combo.Cycle.Slope)}÷{combo.GcdCount}×N" : $"({LinearText(combo.Cycle)})÷{combo.GcdCount}"
            : LinearText(result.State?.BaselineRaw ?? result.BaselinePerUse);
        var actionText = string.Join(" + ", parts);
        if (result.State is { } state)
        {
            // 補正は威力と分けて書く。両方に同じ値が掛かるなら、相殺されることが式から分かる。
            actionText = state.ActionFactor == 1 ? actionText : $"{(parts.Count > 1 || actionText.Contains('+') ? $"({actionText})" : actionText)}×{Number(state.ActionFactor)}";
            baseText = state.BaselineFactor == 1 ? baseText : $"{(baseText.Contains('+') ? $"({baseText})" : baseText)}×{Number(state.BaselineFactor)}";
        }

        if (result.BaselineUses != 1)
        {
            baseText += $"×{Fill("Perf.Relative.Uses", result.BaselineUses.ToString("0.##", CultureInfo.InvariantCulture))}";
        }

        return $"({actionText}) ÷ ({baseText})";
    }

    /// <summary>「170×N」「660 + 495×(N-1)」。</summary>
    private static string LinearText(LinearTotal t) => t.Intercept == 0 ? $"{Number(t.Slope)}×N" : $"{Number(t.First)} + {Number(t.Slope)}×(N-1)";

    /// <summary>小数第2位までで正確に書けるか。</summary>
    private static bool IsShort(decimal value) => decimal.Round(value, 2) == value;

    /// <summary>時間の行。1回あたりだけの比較では、書ける時間がない(理由は制約の行に書く)。</summary>
    private string? Time(RelativePotencyResult result, string baseName)
    {
        var name = actionName(result.ActionId);
        var source = loc.Get($"Perf.Relative.Source.{result.TimeSource}");
        return result.Basis switch
        {
            RelativeTimeBasis.Channel => Fill("Perf.Relative.Time.Channel", name, Number(result.ActionSeconds!.Value), baseName, Number(result.BaselineGcdSeconds!.Value),
                result.BaselineUses.ToString("0.##", CultureInfo.InvariantCulture), source),
            RelativeTimeBasis.GcdIntervalCorrected => Fill("Perf.Relative.Time.Corrected", name, Number(result.ActionSeconds!.Value),
                result.BaselineCombo == null ? baseName : Fill("Perf.Relative.Baseline.AverageGcd", baseName), Number(result.BaselineGcdSeconds!.Value), source),
            RelativeTimeBasis.OffGcd when result.OwnRecast100ms is { } own => Fill(
                result.MaxCharges > 1 ? "Perf.Relative.Time.OffGcdCharges" : "Perf.Relative.Time.OffGcd", Number(own / 10m), result.MaxCharges),
            RelativeTimeBasis.OffGcd or RelativeTimeBasis.PerUseOnly => null,
            _ when result.TimeSource == RelativeTimeSource.SameGroupAssumed => Fill(
                "Perf.Relative.Time.Assumed", Number((result.OwnRecast100ms ?? 0) / 10m)),
            _ => Fill("Perf.Relative.Time.Gcd", Number(result.BaselineGcdSeconds ?? 0), source),
        };
    }

    /// <summary>小数第2位まで(四捨五入)。</summary>
    public static string Ratio(decimal ratio) => decimal.Round(ratio, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), args);

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
