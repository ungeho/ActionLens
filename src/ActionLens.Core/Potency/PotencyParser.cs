// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Text;

namespace ActionLens.Core.Potency;

/// <summary>英語の説明文から、威力・回復力・バリアを構造化する。</summary>
/// <remarks>
/// <para>
/// 英語版の説明文は日本語クライアントのデータにも含まれ、書き方がそろっている。
/// 常に英語版を解析するので、クライアントの言語で結果が変わらない。
/// </para>
/// <para>
/// 1行ずつ構文に当てはめ、当てはまらない威力関連の行は <see cref="LineClass.Unsupported"/> として残す。
/// 数値だけを拾って推測することはしない。詳細は docs/D-1_威力解析と比較エンジン.md。
/// </para>
/// </remarks>
public static partial class PotencyParser
{
    private const string Num = @"(?<v>\d[\d,]*)";

    /// <param name="macroDescription">ActionTransient.Description(英語)の ToMacroString()。</param>
    /// <param name="hitTotal">多段攻撃の値を合計とみなす、このアクションの例外。なければ null。</param>
    public static PotencyProfile Parse(uint actionId, string macroDescription, int classJobId, int level, HitTotalData? hitTotal = null)
    {
        var evaluated = DescriptionMacroEvaluator.Evaluate(macroDescription, classJobId, level);
        var state = new State { HitTotal = hitTotal };
        foreach (var unknown in evaluated.UnknownMacros)
        {
            state.Lines.Add(new DescriptionLine(unknown, LineClass.Unsupported, UnsupportedReason.UnknownMacro));
        }

        foreach (var line in evaluated.Text.Replace('％', '%').Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            state.Lines.Add(ParseLine(line, state));
        }

        return new PotencyProfile(
            actionId, classJobId, level, macroDescription, evaluated.Text.Trim(), InheritFalloff(state), state.Lines);
    }

    private static DescriptionLine ParseLine(string line, State s)
    {
        if (line[0] == '※')
        {
            return new(line, LineClass.Note);
        }

        // 継続時間は、直前の行が継続効果かバリアのときだけ、その効果に結び付ける。
        if (DurationRegex().Match(line) is { Success: true } duration)
        {
            if (s.AwaitingDuration is { } index)
            {
                // 「50～300」のように上限を別の行で書く継続効果では、両方に同じ継続時間を付ける。
                var kind = s.Components[index].Kind;
                for (var i = index; i >= 0 && s.Components[i].Kind == kind && s.Components[i].DurationSeconds == null; i--)
                {
                    s.Components[i] = s.Components[i] with { DurationSeconds = ToInt(duration) };
                }
            }

            s.AwaitingDuration = null;
            return new(line, LineClass.Duration);
        }

        s.AwaitingDuration = null;
        var header = s.Header;
        s.Header = null;

        // 発動条件のある効果の直後に続く「Additional Effect」は、同じ条件で発生する。
        s.InheritedCondition = s.LastLineAddedComponent && s.Components[^1].Condition is { Kind: PotencyConditionKind.Triggered } trigger
            ? trigger
            : null;
        s.LastLineAddedComponent = false;

        if (ParseValueLine(line, header, s) is { } value)
        {
            return value;
        }

        if (ParseStackLine(line, s) is { } stack)
        {
            return stack;
        }

        return ParseSentence(line, s);
    }

    /// <summary>「Cure Potency: 200」「Combo Potency: 340」「180 when executed from a target's flank.」の形。</summary>
    private static DescriptionLine? ParseValueLine(string line, Header? header, State s)
    {
        if (PositionalRegex().Match(line) is { Success: true } positional)
        {
            return Add(s, line, new PotencyComponent
            {
                Kind = PotencyKind.Damage,
                Value = ToInt(positional),
                Condition = positional.Groups["while"].Success
                    ? new(PotencyConditionKind.State, positional.Groups["when"].Value)
                    : new(PotencyConditionKind.Positional, positional.Groups["when"].Value),
                SourceLine = line,
            });
        }

        if (LabelRegex().Match(line) is not { Success: true } match)
        {
            return null;
        }

        var label = match.Groups["label"].Value.Trim();
        var rest = match.Groups["rest"].Value.Trim();
        if (FalloffParser.IsUnparsed(rest))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.UnparsedFalloff);
        }

        var falloff = FalloffParser.Parse(rest);
        if (rest.Length > 0 && falloff == null)
        {
            // 「200 for every remaining stack」のように、値に個数を掛ける。
            return new(line, LineClass.Unsupported, UnsupportedReason.PerStackFormula);
        }

        // 見出しのない「Potency: N」「Cure Potency: N」は、直前の見出しが示す効果の値。
        if (label is "" or "Cure")
        {
            if (header is { Kind: null })
            {
                return new(line, LineClass.Resource);
            }

            var isHealHeader = header?.Kind is PotencyKind.Heal or PotencyKind.HealOverTime;
            if (header == null || isHealHeader != (label == "Cure"))
            {
                return new(line, LineClass.Unsupported, UnsupportedReason.ValueWithoutContext);
            }

            return Add(s, line, new PotencyComponent
            {
                Kind = header.Kind!.Value,
                Value = ToInt(match),
                Condition = header.Condition,
                IsAdditional = header.IsAdditional,
                Falloff = falloff,
                SourceLine = line,
            });
        }

        // 「Horoscope Potency: 200」のように、回復だけのアクションでは Cure を省くことがある。
        var isCure = label.EndsWith(" Cure", StringComparison.Ordinal);
        var isHeal = isCure || (s.SawHeal && !s.Components.Any(c => c.Kind is PotencyKind.Damage or PotencyKind.DamageOverTime));
        return Add(s, line, new PotencyComponent
        {
            Kind = isHeal ? PotencyKind.Heal : PotencyKind.Damage,
            Value = ToInt(match),
            Condition = LabelCondition(isCure ? label[..^5] : label),
            Falloff = falloff,
            SourceLine = line,
        });
    }

    private static PotencyCondition LabelCondition(string label)
    {
        var positional = label.StartsWith("Rear ", StringComparison.Ordinal) || label.StartsWith("Flank ", StringComparison.Ordinal);
        var kind = label == "Combo" ? PotencyConditionKind.Combo
            : label is "Rear Combo" or "Flank Combo" ? PotencyConditionKind.ComboPositional
            : positional ? PotencyConditionKind.Positional
            : PotencyConditionKind.State;
        return new PotencyCondition(kind, label);
    }

    /// <summary>「Potency varies with number of …」に続く「2 Steps: 720」の形。</summary>
    private static DescriptionLine? ParseStackLine(string line, State s)
    {
        if (s.VariesFalloff is not { } varies || StackRegex().Match(line) is not { Success: true } match)
        {
            return null;
        }

        return Add(s, line, new PotencyComponent
        {
            Kind = PotencyKind.Damage,
            Value = ToInt(match),
            Condition = new(PotencyConditionKind.StackCount, match.Groups["count"].Value),
            Falloff = varies.Falloff,
            SourceLine = line,
        });
    }

    private static DescriptionLine ParseSentence(string line, State s)
    {
        var isCombo = line.StartsWith("Combo Bonus:", StringComparison.Ordinal);
        var isAdditional = isCombo || line.StartsWith("Additional ", StringComparison.Ordinal);
        var condition = isCombo ? new PotencyCondition(PotencyConditionKind.Combo, "Combo")
            : SentenceCondition(line) ?? (isAdditional ? s.InheritedCondition : null);

        // 対象ごとに威力が違うと書いてあるのに読めないときは、均一威力とみなさない。値も採用しない。
        if (FalloffParser.IsUnparsed(line))
        {
            s.VariesFalloff = null;
            return new(line, LineClass.Unsupported, UnsupportedReason.UnparsedFalloff);
        }

        if (VariesRegex().IsMatch(line))
        {
            s.VariesFalloff = new(FalloffParser.Parse(line));
            return new(line, LineClass.Header);
        }

        // 威力と紛らわしい「効果量」を、先に除く。
        if (HealingModifierRegex().IsMatch(line) || OtherActionModifierRegex().IsMatch(line))
        {
            return new(line, LineClass.Modifier);
        }

        if (ParseBarrier(line, condition, isAdditional, s) is { } barrier)
        {
            return barrier;
        }

        if (line.Contains("chance potency", StringComparison.OrdinalIgnoreCase))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.Probabilistic);
        }

        if (line.Contains("compiled damage", StringComparison.OrdinalIgnoreCase))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.AccumulatedAmount);
        }

        if (AdditiveBonusRegex().IsMatch(line))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.AdditiveBonus);
        }

        if (PerStackRegex().IsMatch(line))
        {
            // 「威力780。1スタックごとに80上昇」のように、基本の値が同じ行にあれば、それだけを読み取る。
            if (WithPotencyRegex().Match(line) is { Success: true } basePotency)
            {
                ParseDamage(line, basePotency, condition, isAdditional, s);
            }

            return new(line, LineClass.Unsupported, UnsupportedReason.PerStackFormula);
        }

        if (IncreasedToRegex().Match(line) is { Success: true } increased)
        {
            return ParseIncreased(line, increased, s);
        }

        if (WithPotencyRegex().Match(line) is { Success: true } potency)
        {
            return ParseDamage(line, potency, condition, isAdditional, s);
        }

        if (line.Contains("potenc", StringComparison.OrdinalIgnoreCase) || ValueWhenRegex().IsMatch(line))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.UnrecognizedPotencyText);
        }

        // 威力と別の行に書かれた減衰。どの威力に掛かるか分からないので、割合を読めても結び付けない。
        if (FalloffParser.IsMentioned(line))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.UnparsedFalloff);
        }

        if (ParseHeader(line, condition, isAdditional) is { } header)
        {
            s.Header = header;
            s.SawHeal |= header.Kind is PotencyKind.Heal or PotencyKind.HealOverTime;
            return new(line, LineClass.Header);
        }

        return new(line, ClassifyPlain(line));
    }

    private static DescriptionLine ParseDamage(string line, Match match, PotencyCondition? condition, bool isAdditional, State s)
    {
        if (line.Contains("turret", StringComparison.OrdinalIgnoreCase))
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.PetOrDeployable);
        }

        var hits = 1;
        int? hitsInTotal = null;
        if (FoldRegex().Match(line) is { Success: true } fold)
        {
            var count = FoldCount(fold.Groups["n"].Value);
            if (line.Contains("each hit", StringComparison.OrdinalIgnoreCase))
            {
                hits = count;
            }
            else if (s.HitTotal is { } total && total.Hits == count && total.ExpectedLines.Contains(line))
            {
                hitsInTotal = count;
            }
            else
            {
                return new(line, LineClass.Unsupported, UnsupportedReason.AmbiguousHitCount);
            }
        }

        var periodic = line.Contains("damage over time", StringComparison.OrdinalIgnoreCase)
            || line.Contains("to any enemies who enter", StringComparison.OrdinalIgnoreCase);

        // 攻撃の威力に続けて「Also restores own HP…」とある行の、次の行が回復力。
        if (RestoresHpRegex().IsMatch(line))
        {
            s.Header = new(PotencyKind.Heal, condition, true);
            s.SawHeal = true;
        }

        return Add(s, line, new PotencyComponent
        {
            Kind = periodic ? PotencyKind.DamageOverTime : PotencyKind.Damage,
            Value = ToInt(match),
            Condition = condition,
            IsAdditional = isAdditional,
            Hits = hits,
            HitsInTotal = hitsInTotal,
            Falloff = FalloffParser.Parse(line),
            SourceLine = line,
        });
    }

    /// <summary>「Potency is increased to 500 when …」「Potency increases up to 900 as …」。</summary>
    private static DescriptionLine ParseIncreased(string line, Match match, State s)
    {
        // 何の値が増えるのかは、直前までに読み取った直接効果で決まる。
        var target = line.StartsWith("Cure potency", StringComparison.Ordinal)
            ? s.Components.LastOrDefault(c => c.Kind is PotencyKind.Heal or PotencyKind.HealOverTime)
            : s.Components.LastOrDefault(c => !c.IsPeriodic && c.Kind != PotencyKind.Barrier);
        if (target == null)
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.ValueWithoutContext);
        }

        // 「Meisui Bonus: Potency is increased to 850」のように、条件が行の先頭だけにあることがある。
        var when = match.Groups["when"].Value.Trim().TrimEnd('.');
        if (when.Length == 0)
        {
            when = line.Split(':')[0];
        }

        // 合計とみなした値(個別の例外)が上がる場合、上がった値も合計かどうかは確かめていないので、推測しない。
        if (target.HitsInTotal != null)
        {
            return new(line, LineClass.Unsupported, UnsupportedReason.AmbiguousHitCount);
        }

        return Add(s, line, new PotencyComponent
        {
            Kind = target.Kind,
            Value = ToInt(match),
            Condition = new(
                match.Groups["upto"].Success ? PotencyConditionKind.ScalingMaximum : PotencyConditionKind.State,
                when),
            Hits = target.Hits,
            Falloff = FalloffParser.Parse(line),
            SourceLine = line,
        });
    }

    private static DescriptionLine? ParseBarrier(string line, PotencyCondition? condition, bool isAdditional, State s)
    {
        if (!BarrierWordRegex().IsMatch(line))
        {
            return null;
        }

        (int Value, BarrierBasis Basis)? amount =
            BarrierPotencyRegex().Match(line) is { Success: true } p ? (ToInt(p), BarrierBasis.EquivalentPotency)
            : BarrierHealingRegex().Match(line) is { Success: true } h
                ? (h.Groups["v"].Success ? ToInt(h) : 100, BarrierBasis.PercentOfHealing)
            : BarrierHpRegex().Match(line) is { Success: true } m ? (ToInt(m), BarrierBasis.PercentOfMaximumHp)
            : null;
        if (amount is not { } a)
        {
            // 「バリアが切れたとき」などの説明。量を表す言葉があるのに読めない場合だけ、未対応にする。
            return line.Contains("barrier", StringComparison.OrdinalIgnoreCase)
                && CreatesBarrierRegex().IsMatch(line)
                ? new(line, LineClass.Unsupported, UnsupportedReason.UnrecognizedPotencyText)
                : null;
        }

        return Add(s, line, new PotencyComponent
        {
            Kind = PotencyKind.Barrier,
            Value = a.Value,
            BarrierBasis = a.Basis,
            Condition = condition,
            IsAdditional = isAdditional,
            SourceLine = line,
        });
    }

    private static Header? ParseHeader(string line, PotencyCondition? condition, bool isAdditional)
    {
        if (RestoresMpRegex().IsMatch(line))
        {
            return new(null, null, isAdditional);
        }

        if (DamageOverTimeRegex().IsMatch(line))
        {
            return new(PotencyKind.DamageOverTime, condition, isAdditional);
        }

        if (HealOverTimeRegex().IsMatch(line))
        {
            return new(PotencyKind.HealOverTime, condition, isAdditional);
        }

        if (HealTriggerRegex().IsMatch(line))
        {
            return new(PotencyKind.Heal, new(PotencyConditionKind.Triggered, line.TrimEnd('.')), true);
        }

        if (RestoringHpRegex().Match(line) is { Success: true } restoring)
        {
            return new(
                PotencyKind.Heal,
                new(line.Contains("under the effect of", StringComparison.Ordinal) && line.Contains("effect changes", StringComparison.Ordinal)
                    ? PotencyConditionKind.State : PotencyConditionKind.Triggered, restoring.Value.TrimEnd('.')),
                isAdditional);
        }

        return RestoresHpRegex().IsMatch(line) ? new(PotencyKind.Heal, condition, isAdditional) : null;
    }

    /// <summary>文の形から、無条件には発生しない効果を見分ける。</summary>
    private static PotencyCondition? SentenceCondition(string line)
    {
        if (NamedEffectRegex().Match(line) is { Success: true } named && named.Groups["name"].Value is not ("Additional" or "Additional Sect"))
        {
            return new(PotencyConditionKind.State, named.Groups["name"].Value);
        }

        if (TriggerRegex().IsMatch(line))
        {
            return new(PotencyConditionKind.Triggered, line.TrimEnd('.'));
        }

        return TargetStateRegex().Match(line) is { Success: true } target
            ? new(PotencyConditionKind.State, target.Value)
            : null;
    }

    private static LineClass ClassifyPlain(string line) =>
        RequirementRegex().IsMatch(line) ? LineClass.Requirement
        : ResourceRegex().IsMatch(line) ? LineClass.Resource
        : NoteRegex().IsMatch(line) ? LineClass.Note
        : line.Contains('%') ? LineClass.Modifier
        : StatusRegex().IsMatch(line) ? LineClass.StatusEffect
        : LineClass.Other;

    private static DescriptionLine Add(State s, string line, PotencyComponent component)
    {
        s.Components.Add(component);
        s.LastLineAddedComponent = true;
        s.SawHeal |= component.Kind is PotencyKind.Heal or PotencyKind.HealOverTime;
        s.AwaitingDuration = component.IsPeriodic || component.Kind == PotencyKind.Barrier ? s.Components.Count - 1 : null;
        return new(line, LineClass.Component);
    }

    /// <summary>「Combo Potency: 340」などは減衰を書かないので、主効果の減衰を引き継ぐ。</summary>
    private static IReadOnlyList<PotencyComponent> InheritFalloff(State s)
    {
        var main = s.Components.Where(c => c is { Kind: PotencyKind.Damage, Condition: null, IsAdditional: false }).ToList();
        if (main.Count != 1 || main[0].Falloff is not { } falloff)
        {
            return s.Components;
        }

        return s.Components
            .Select(c => c is { Kind: PotencyKind.Damage, Falloff: null, Condition: not null, IsAdditional: false }
                ? c with { Falloff = falloff, FalloffInherited = true }
                : c)
            .ToList();
    }

    private static int ToInt(Match match) =>
        int.Parse(match.Groups["v"].Value.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);

    private static int FoldCount(string word) => word.ToLowerInvariant() switch
    {
        "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, _ => 1,
    };

    /// <summary>回数の英語(説明文の書き方)。2〜8回以外は空文字。</summary>
    public static string CountWord(int count) => count switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", _ => string.Empty,
    };

    private sealed class State
    {
        public HitTotalData? HitTotal { get; init; }

        public List<PotencyComponent> Components { get; } = [];

        public List<DescriptionLine> Lines { get; } = [];

        public Header? Header { get; set; }

        public int? AwaitingDuration { get; set; }

        public Varies? VariesFalloff { get; set; }

        public bool SawHeal { get; set; }

        public bool LastLineAddedComponent { get; set; }

        public PotencyCondition? InheritedCondition { get; set; }
    }

    /// <param name="Kind">null なら、MP の回復など、性能として扱わない値の見出し。</param>
    private sealed record Header(PotencyKind? Kind, PotencyCondition? Condition, bool IsAdditional);

    private sealed record Varies(FalloffExpression? Falloff);

    [GeneratedRegex(@"^Duration: (?<v>\d+)s$")]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"^" + Num + @" when executed (?<when>(?:from a target's (?:rear|flank)|in front of a target)(?<while> while .+?)?)\.?$")]
    private static partial Regex PositionalRegex();

    [GeneratedRegex(@"^(?<label>[^:.]*?) ?[Pp]otency: " + Num + @"(?<rest>.*)$")]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"^(?<count>\d+ [A-Z][A-Za-z ]+): " + Num + "$")]
    private static partial Regex StackRegex();

    [GeneratedRegex(@"Potency (?:varies with (?:the )?number of|is determined by)")]
    private static partial Regex VariesRegex();

    [GeneratedRegex(@"healing (?:magic )?potency|potency of (?:your next|the next)|potency of Kardion|the cure potency of", RegexOptions.IgnoreCase)]
    private static partial Regex HealingModifierRegex();

    [GeneratedRegex(@"(?:Increases|increasing)(?: the)? potency of|\w's potency will be increased|the potency of .+ (?:is|are) increased|Damage absorbed increases|with increased potency|^Potency of .+ actions", RegexOptions.IgnoreCase)]
    private static partial Regex OtherActionModifierRegex();

    [GeneratedRegex(@"^Potencies are increased by \d+ ")]
    private static partial Regex AdditiveBonusRegex();

    [GeneratedRegex(@"^\d[\d,]* when |Absorbs a portion of damage dealt as HP|Deals damage when time expires")]
    private static partial Regex ValueWhenRegex();

    [GeneratedRegex(@"[Pp]otency (?:is increased|increases|increased) by " + Num + "|Potency increases as|Potency increases by")]
    private static partial Regex PerStackRegex();

    [GeneratedRegex(@"[Pp]otency (?:is increased|increases|increased) (?<upto>up )?to (?:a maximum of )?" + Num + @"\b(?!%)(?<when>.*)$")]
    private static partial Regex IncreasedToRegex();

    [GeneratedRegex(@"with a potency of " + Num)]
    private static partial Regex WithPotencyRegex();

    [GeneratedRegex(@"\b(?<n>two|three|four|five|six|seven|eight)fold\b", RegexOptions.IgnoreCase)]
    private static partial Regex FoldRegex();

    [GeneratedRegex(@"barrier|nullif(?:ies|ying) damage|absorbs damage", RegexOptions.IgnoreCase)]
    private static partial Regex BarrierWordRegex();

    [GeneratedRegex(@"equivalent to a heal of " + Num + " potency")]
    private static partial Regex BarrierPotencyRegex();

    [GeneratedRegex(@"equaling (?:(?<v>\d+)% (?:of )?)?(?:the amount of )?HP restored")]
    private static partial Regex BarrierHealingRegex();

    [GeneratedRegex(@"(?<v>\d+)% of (?:your |target's )?maximum HP")]
    private static partial Regex BarrierHpRegex();

    [GeneratedRegex(@"\b(?:creates?|creating|erects?)\b.*barrier", RegexOptions.IgnoreCase)]
    private static partial Regex CreatesBarrierRegex();

    [GeneratedRegex(@"damage over time(?: to .*)?\.?$|^(?:Additional Effect|Combo Bonus): (?:Venom|Poison)$|damage to any enemies who enter", RegexOptions.IgnoreCase)]
    private static partial Regex DamageOverTimeRegex();

    [GeneratedRegex(@"(?:^|: )Regen$|^Grants Regen to|healing over time|Gradually restores .*HP", RegexOptions.IgnoreCase)]
    private static partial Regex HealOverTimeRegex();

    [GeneratedRegex(@"will receive additional healing upon|to heal self|will trigger an additional healing effect")]
    private static partial Regex HealTriggerRegex();

    [GeneratedRegex(@"[Rr]estores? own MP")]
    private static partial Regex RestoresMpRegex();

    [GeneratedRegex(@"restoring .*HP .*(?:when|after|upon) .+$")]
    private static partial Regex RestoringHpRegex();

    [GeneratedRegex(@"[Rr]estores? (?!MP|\d).*\bHP\b")]
    private static partial Regex RestoresHpRegex();

    [GeneratedRegex(@"^(?<name>[^:]+?) Effect: ")]
    private static partial Regex NamedEffectRegex();

    [GeneratedRegex(@"every time|with each weaponskill|^Executing |^Waiting |^While under|^When |^If |additional (?:earth |unaspected )?damage with")]
    private static partial Regex TriggerRegex();

    [GeneratedRegex(@"to targets under the effect of .+$")]
    private static partial Regex TargetStateRegex();

    [GeneratedRegex(@"^(?:Combo Action:|Can(?:not| only) be|Can be |Requires|Must )")]
    private static partial Regex RequirementRegex();

    [GeneratedRegex(@"Cost: |Maximum (?:Charges|Stacks): |Gauge by|Restores .*MP|Mana by|recast (?:time|timer) (?:by|of)", RegexOptions.IgnoreCase)]
    private static partial Regex ResourceRegex();

    [GeneratedRegex(@"recast timer|Cancels auto-attack|Effect cannot be stacked|Effect ends upon|Triggers the cooldown|Conversely,|Only one |Cast immediately|will be prioritized|Any additional effects")]
    private static partial Regex NoteRegex();

    [GeneratedRegex(@"Grants?|Changes form|Stun|Bind|Slow|Heavy|Sleep|Silence|enmity|Removes|Afflicts|Extends", RegexOptions.None)]
    private static partial Regex StatusRegex();
}
