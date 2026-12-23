// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Effects;

/// <summary>威力解析の結果(英語の説明文)から、効果の種類、受ける側、条件の有無を見つける。</summary>
/// <remarks>
/// 説明文に明記された効果だけを扱う。状態の名前だけからは推測しない。
/// 当てはまる書き方がなければ、その行は無視する。
/// </remarks>
public static partial class EffectClassifier
{
    /// <summary>1つの文の中の言い回しと、効果の種類。</summary>
    private static readonly (EffectKind Kind, Regex Pattern)[] Simple =
    [
        (EffectKind.MpRestore, new(@"\b[Rr]estor(?:es|ing) [^.]*\bMP\b")),
        (EffectKind.MpCostDown, new(@"\bwithout MP cost\b")),

        // 名称で探すのは、ほかのアクションの「○○ Cost」の行で、消費するリソースだと確かめたものだけ。
        (EffectKind.ResourceGain, new(
            @"[Ii]ncreas(?:es?|ing) (?:your |the )?(?:[A-Z][\w']* )+Gauge\b|[Aa]dd(?:s|ing) \w+ Cartridges? to your|^Opens a chakra"
            + @"|[Gg]rants (?:\w+ stacks? of )?(?:Addersgall|Anguine Tribute|Polyglot|Rattling Coil)\b")),
        (EffectKind.Barrier, new(@"\b(?:[Cc]reat(?:es?|ing)|[Ee]rects?)\b.*\bbarrier|nullif(?:y|ies|ying) damage|absorbs (?:magic )?damage")),
        (EffectKind.HealingReceivedUp, new(@"[Ii]ncreas\w+ .*\bHP recover(?:y via|ed by) healing actions")),
        (EffectKind.Invulnerability, new(@"impervious to most attacks")),
        (EffectKind.DeathPrevention, new(@"not lower your HP below|reducing your HP to less than")),
        (EffectKind.EnmityUp, new(@"placing yourself at the top of .*\benmity list")),
        (EffectKind.EnmityTransfer, new(@"^Diverts \d+% of enmity to target party member")),
        (EffectKind.EnmityGenerationUp, new(@"[Ii]ncreas(?:es|ing) enmity generation")),
        (EffectKind.AvoidanceUp, new(@"[Ii]ncreas\w+ .*\b(?:block rate|parry rate|evasion)|^Block incoming attacks")),
        (EffectKind.Cover, new(@"[Tt]akes? all damage intended|^Direct damage intended")),
        (EffectKind.MaximumHpUp, new(@"[Ii]ncreas\w+ maximum HP")),
        (EffectKind.CastProtection, new(@"cast without interruption|preventing casting interruptions")),
        (EffectKind.CriticalHitUp, new(@"[Ii]ncreas\w+ .*\bcritical hit rate|[Gg]uarantee\w+ .*\bcritical|^Ensures critical damage")),
        (EffectKind.DirectHitUp, new(@"[Ii]ncreas\w+ .*\bdirect hit rate|[Gg]uarantee\w+ .*\bdirect hit")),
        (EffectKind.SpeedUp, new(@"[Rr]educ\w+ .*\b(?:cast times?|auto-attack delay)\b|no cast time|cast immediately")),
        (EffectKind.MovementSpeedUp, new(@"[Ii]ncreas\w+ movement speed")),
        (EffectKind.Resurrection, new(@"^Resurrects")),
    ];

    private static readonly (EffectKind Kind, Regex Pattern)[] Disruptions =
    [
        (EffectKind.Stun, new(@"\bStuns?\b")),
        (EffectKind.Sleep, new(@"\b[Ss]leep\b|\basleep\b")),
        (EffectKind.Bind, new(@"\bBinds?\b|\bbinds\b")),
        (EffectKind.Heavy, new(@"\bHeavy\b")),
        (EffectKind.Slow, new(@"\bSlow\b")),
        (EffectKind.Silence, new(@"\bSilence\b")),
        (EffectKind.Paralysis, new(@"\bParalysis\b")),
        (EffectKind.Petrification, new(@"\bPetrif")),
        (EffectKind.DeepFreeze, new(@"\bDeep Freeze\b")),
        (EffectKind.Blind, new(@"\bBlind\b")),
        (EffectKind.Interrupt, new(@"\b[Ii]nterrupts\b")),
        (EffectKind.Knockback, new(@"-yalm knockback\b|\bDraw-in\b")),
        (EffectKind.AttributeDown, new(@"\bLowers .*\battributes\b")),
        (EffectKind.EnemyBuffRemoval, new(@"\bRemoves .*\bbeneficial effect.*\benem")),
    ];

    public static IReadOnlyList<DetectedEffect> Detect(PotencyProfile profile)
    {
        var effects = new List<DetectedEffect>();
        void Add(DetectedEffect effect)
        {
            if (!effects.Any(e => e with { SourceText = "" } == effect with { SourceText = "" }))
            {
                effects.Add(effect);
            }
        }

        foreach (var line in profile.Lines)
        {
            if (line.Class is LineClass.Note or LineClass.Requirement or LineClass.Duration || IgnoredRegex().IsMatch(line.Text))
            {
                continue;
            }

            var context = FindContext(line.Text, profile.Lines);
            foreach (var sentence in SentenceRegex().Split(line.Text))
            {
                // 「Also restores …」は付加効果。「If …」で始まる文と、被弾のたびの反撃は、条件付き。
                var tier = sentence.StartsWith("Also ", StringComparison.Ordinal) ? EffectTier.Additional : context.Tier;
                var conditional = context.IsConditional
                    || sentence.StartsWith("If ", StringComparison.Ordinal)
                    || (tier == EffectTier.Additional && ConditionRegex().IsMatch(sentence))
                    || OnLandingRegex().IsMatch(sentence);
                foreach (var (kind, clause) in DetectInSentence(sentence))
                {
                    // リビングデッドは、HP が 0 になった後の状態でだけ倒れない。
                    var isLaterState = kind == EffectKind.DeathPrevention && sentence.StartsWith("While under the effect of ", StringComparison.Ordinal);
                    // リソースの行は、MP とリソースの効果と、リキャストの記載と並ぶ詠唱の短縮だけを見る。
                    if (line.Class == LineClass.Resource
                        && kind is not (EffectKind.MpRestore or EffectKind.MpCostDown or EffectKind.ResourceGain or EffectKind.SpeedUp))
                    {
                        continue;
                    }

                    var recipient = FindRecipient(kind, clause);
                    if (recipient == EffectRecipient.Unspecified && context.Recipient == EffectRecipient.Unspecified && line.Class == LineClass.Resource)
                    {
                        // 自分のアクションの詠唱やリキャストの話なので、味方には及ばない(イマジンスカイの Rainbow Drip など)。
                        recipient = EffectRecipient.Self;
                    }

                    var isCounter = kind == EffectKind.Damage && sentence.Contains("every time you suffer", StringComparison.Ordinal);
                    if (recipient == EffectRecipient.Unspecified)
                    {
                        recipient = context.Recipient != EffectRecipient.Unspecified ? context.Recipient : FindGrantedRecipient(sentence, profile.Lines);
                    }

                    var isConditional = conditional || isCounter || isLaterState;
                    Add(new(kind, tier, recipient, isConditional, line.Text, FindTrigger(kind, line.Text, sentence, context.GrantText, isConditional)));
                }
            }
        }

        // 「Cure Potency: 500」のような値だけの行は、見出しの行から種類が分かる。
        // 見出しから分からなかったものだけを、威力解析の結果で補う。
        foreach (var component in profile.Components)
        {
            var kind = component.Kind switch
            {
                PotencyKind.Damage => EffectKind.Damage,
                PotencyKind.DamageOverTime => EffectKind.DamageOverTime,
                PotencyKind.Heal => EffectKind.Heal,
                PotencyKind.HealOverTime => EffectKind.HealOverTime,
                _ => EffectKind.Barrier,
            };
            if (effects.All(e => e.Kind != kind))
            {
                Add(new(
                    kind,
                    component.IsAdditional ? EffectTier.Additional : EffectTier.Main,
                    FindRecipient(kind, component.SourceLine),
                    component.Condition != null,
                    component.SourceLine,
                    FindTrigger(kind, component.SourceLine, component.SourceLine, "", component.Condition != null)));
            }
        }

        // 攻撃しないアクションの「与えたダメージを吸収」は、後の攻撃で出る(ライフサージ)。
        return effects.Any(e => e.Kind == EffectKind.Damage)
            ? effects
            : effects.Select(e => e.SourceText.Contains("damage dealt as HP", StringComparison.Ordinal) ? e with { Trigger = EffectTrigger.Conditional } : e).ToList();
    }

    private sealed record LineContext(EffectTier Tier, EffectRecipient Recipient = EffectRecipient.Unspecified, bool IsConditional = false, string GrantText = "");

    /// <summary>行の位置づけ。「○○ Effect: …」なら、○○を付与する行から、受ける側と条件を引き継ぐ。</summary>
    private static LineContext FindContext(string text, IReadOnlyList<DescriptionLine> lines)
    {
        if (AdditionalRegex().IsMatch(text))
        {
            return new(EffectTier.Additional);
        }

        if (NamedEffectRegex().Match(text) is not { Success: true } named)
        {
            return new(EffectTier.Main);
        }

        var name = named.Groups[1].Value;
        foreach (var line in lines)
        {
            var at = line.Text.IndexOf(name, StringComparison.Ordinal);
            if (line.Text == text || at < 0 || !GrantRegex().IsMatch(line.Text[..at]))
            {
                continue;
            }

            // 「Grants A to self and B to target party member」では、その状態に続く部分だけを見る。
            var rest = NextStatusRegex().Split(line.Text[(at + name.Length)..])[0];
            var isAdditional = AdditionalRegex().IsMatch(line.Text);
            return new(
                isAdditional ? EffectTier.Additional : EffectTier.Main,
                FindFriendlyRecipient(rest),
                isAdditional && ConditionRegex().IsMatch(line.Text),
                line.Text);
        }

        // 付与する行がなければ、アクション自身の効果の説明とみなす(「Whispering Dawn Effect:」など)。
        return new(EffectTier.Main);
    }

    /// <param name="line">行の全体。</param>
    /// <param name="sentence">行のうち、効果を書いた文。</param>
    /// <param name="grant">「○○ Effect: …」の行なら、○○を付与する行。</param>
    private static EffectTrigger FindTrigger(EffectKind kind, string line, string sentence, string grant, bool isConditional) =>
        !EffectCategories.IsSustain(kind) ? EffectTrigger.OnUse
        : ComboRegex().IsMatch(line) ? EffectTrigger.Combo
        : DelayedRegex().IsMatch(sentence) || DelayedRegex().IsMatch(grant) || DetonationRegex().IsMatch(line) ? EffectTrigger.Delayed
        : isConditional || TriggerRegex().IsMatch(sentence) || TriggerRegex().IsMatch(grant)
            || ConditionRegex().IsMatch(sentence) || ConditionRegex().IsMatch(grant) ? EffectTrigger.Conditional
        : EffectTrigger.OnUse;

    /// <summary>「Restores HP … when the effect expires」のように相手の記載がなければ、その状態を付与する行から探す(マクロコスモス)。</summary>
    private static EffectRecipient FindGrantedRecipient(string sentence, IReadOnlyList<DescriptionLine> lines) =>
        sentence.Contains("the effect expires", StringComparison.Ordinal)
        && lines.FirstOrDefault(l => GrantToRegex().IsMatch(l.Text)) is { } grant
            ? FindFriendlyRecipient(grant.Text)
            : EffectRecipient.Unspecified;

    private static EffectRecipient FindRecipient(EffectKind kind, string clause)
    {
        if (EffectCategories.AffectsEnemy(kind))
        {
            return EffectRecipient.Enemy;
        }

        // 「when you are under the effect of …」の you は条件で、効果を受ける相手ではない。
        var recipient = ToSelfRegex().IsMatch(clause) ? EffectRecipient.Self : FindFriendlyRecipient(OwnStateRegex().Replace(clause, ""));

        // 相手の記載がない MP やリソースの効果は、使った本人のもの。
        return kind is EffectKind.MpRestore or EffectKind.MpCostDown or EffectKind.ResourceGain && recipient == EffectRecipient.Unspecified ? EffectRecipient.Self : recipient;
    }

    private static EffectRecipient FindFriendlyRecipient(string text) =>
        SpecificAllyRegex().IsMatch(text) ? EffectRecipient.SpecificAlly
        : AllyRegex().IsMatch(text) ? EffectRecipient.Ally
        : SelfRegex().IsMatch(text) ? EffectRecipient.Self
        : EffectRecipient.Unspecified;

    private static IEnumerable<(EffectKind Kind, string Clause)> DetectInSentence(string sentence)
    {
        // 「Reduces damage taken by 40% while reducing damage dealt by 40%」の後半は、自分への不利な効果。
        var ownPenalty = OwnPenaltyRegex().IsMatch(sentence);
        return ClauseRegex().Split(sentence).SelectMany(clause => DetectInClause(clause, ownPenalty).Select(kind => (kind, clause)));
    }

    private static IEnumerable<EffectKind> DetectInClause(string clause, bool ownPenalty)
    {
        if (DamageOverTimeRegex().IsMatch(clause))
        {
            yield return EffectKind.DamageOverTime;
        }
        else if (DamageRegex().IsMatch(clause))
        {
            yield return EffectKind.Damage;
        }

        if (HealOverTimeRegex().IsMatch(clause))
        {
            yield return EffectKind.HealOverTime;
        }
        else if (HealRegex().IsMatch(clause))
        {
            yield return EffectKind.Heal;
        }

        if (HealingPotencyRegex().IsMatch(clause))
        {
            yield return EffectKind.HealingPotencyUp;
        }
        else if (PotencyUpRegex().IsMatch(clause))
        {
            yield return EffectKind.PotencyUp;
        }

        if (DamageTakenDownRegex().IsMatch(clause))
        {
            yield return EffectKind.DamageTakenDown;
        }
        else if (EnemyVulnerabilityRegex().IsMatch(clause))
        {
            yield return EffectKind.EnemyVulnerabilityUp;
        }

        if (EnemyDamageDownRegex().IsMatch(clause))
        {
            if (!ownPenalty)
            {
                yield return EffectKind.EnemyDamageDown;
            }
        }
        else if (DamageUpRegex().IsMatch(clause))
        {
            yield return EffectKind.DamageUp;
        }

        foreach (var (kind, pattern) in Simple)
        {
            if (pattern.IsMatch(clause))
            {
                yield return kind;
            }
        }

        // 「Stun」などの名前は、解除や無効化の文にも出てくる。
        if (StatusRemovalRegex().IsMatch(clause))
        {
            yield return EffectKind.StatusRemoval;
        }
        else if (ImmunityRegex().IsMatch(clause))
        {
            if (clause.Contains("knockback", StringComparison.Ordinal))
            {
                yield return EffectKind.KnockbackImmunity;
            }

            if (StatusImmunityRegex().IsMatch(clause))
            {
                yield return EffectKind.StatusImmunity;
            }
        }
        else if (!DisruptionMentionRegex().IsMatch(clause))
        {
            foreach (var (kind, pattern) in Disruptions)
            {
                if (pattern.IsMatch(clause))
                {
                    yield return kind;
                }
            }
        }
    }

    // 効果そのものではなく、ほかの効果の仕様や発動条件を説明する行。
    [GeneratedRegex(@"when under an effect that raises|not (?:affect|be applied to) damage over time|will not be healed|^When (?:the )?barrier|^Grants .+ when barrier|^When effect ends|^When effect expires")]
    private static partial Regex IgnoredRegex();

    [GeneratedRegex(@"^(?:Additional Effect|[^:.]*Bonus|[^:.]+ Duration): |^Damage bonus of |will receive additional healing upon|when you are under the effect of|^Action effect changes")]
    private static partial Regex AdditionalRegex();

    [GeneratedRegex(@"^([^:.]+?) Effect: ")]
    private static partial Regex NamedEffectRegex();

    [GeneratedRegex(@"\b(?:[Gg]rant|[Aa]ppl|[Aa]fflict|[Ii]nflict)")]
    private static partial Regex GrantRegex();

    [GeneratedRegex(@" and (?=[A-Z])")]
    private static partial Regex NextStatusRegex();

    // コンボ、確率、被弾、次のアクションだけへの効果など。
    [GeneratedRegex(@"\b(?:[Ww]hen|if|upon|after|next|only)\b|\b(?:every|each) time\b|\bwith each\b|% chance\b|Bonus: ")]
    private static partial Regex ConditionRegex();

    // 後のアクションを当てたときに出る効果(ブラッドウェポンなど)。
    [GeneratedRegex(@"\b(?:upon|when) landing\b")]
    private static partial Regex OnLandingRegex();

    [GeneratedRegex(@"\bCombo Bonus: ")]
    private static partial Regex ComboRegex();

    [GeneratedRegex(@"\bexpires?\b|\bexpiration\b|\beffect ends\b|at the end of the effect's duration")]
    private static partial Regex DelayedRegex();

    // 置いた後に爆発させるもの(アーサリースター)。
    [GeneratedRegex(@"^(?:Waiting \d+s|Executing [A-Z])")]
    private static partial Regex DetonationRegex();

    // ConditionRegex に当てはまらない、条件の書き方。
    [GeneratedRegex(@"^Taking damage |under the effect of Kardion|for each enemy afflicted with|^Each time |damage dealt into HP|of that recovered by")]
    private static partial Regex TriggerRegex();

    [GeneratedRegex(@"^(?:Additional Effect: )?Grants .+ to self\b")]
    private static partial Regex GrantToRegex();

    [GeneratedRegex(@"^(?:Additional Effect: )?Restores to self ")]
    private static partial Regex ToSelfRegex();

    [GeneratedRegex(@"\bwhen you are under the effect of .*")]
    private static partial Regex OwnStateRegex();

    [GeneratedRegex(@"Kardion|Dance Partner")]
    private static partial Regex SpecificAllyRegex();

    [GeneratedRegex(@"\bparty members?\b|\btarget(?:'s)?\b|\ballies\b")]
    private static partial Regex AllyRegex();

    [GeneratedRegex(@"\bown\b|\bself\b|\byour(?:self)?\b|\byou\b")]
    private static partial Regex SelfRegex();

    [GeneratedRegex(@"(?<=\.) ")]
    private static partial Regex SentenceRegex();

    [GeneratedRegex(@"\s*,? while (?:also )?(?=\w+ing\b)|, (?:and |as well as )?(?=increasing|reducing|preventing|nullifying)| and (?=increases|reduces|increasing|reducing|nullifies|inflicts)")]
    private static partial Regex ClauseRegex();

    [GeneratedRegex(@"[Rr]educes damage taken by \d+% while reducing damage dealt")]
    private static partial Regex OwnPenaltyRegex();

    [GeneratedRegex(@"damage over time|(?:^|: )(?:Venom|Poison)$|damage to any enemies who enter")]
    private static partial Regex DamageOverTimeRegex();

    [GeneratedRegex(@"\b[Dd]elivers? .*\b(?:attack|hit)\b|\b[Dd]eal(?:s|ing)? (?:(?!knockback).)*\bdamage\b(?! dealt)|^Counters enemies with .*damage")]
    private static partial Regex DamageRegex();

    [GeneratedRegex(@"[Gg]radually restor\w+ .*\bHP\b|[Hh]ealing over time|(?:^|: )Regen$|\bRegen to\b")]
    private static partial Regex HealOverTimeRegex();

    [GeneratedRegex(@"[Rr]estor(?:es|ing) [^.]*\bHP\b|\bto heal self|[Hh]ealing effect|will also heal|additional healing|will also recover HP|(?:into|as) HP\b")]
    private static partial Regex HealRegex();

    [GeneratedRegex(@"[Ii]ncreas\w+ .*\b(?:healing (?:magic )?potency|cure potency of)|ensuring critical HP is restored")]
    private static partial Regex HealingPotencyRegex();

    [GeneratedRegex(@"[Ii]ncreas\w+ (?:the )?potency of|potency will be increased")]
    private static partial Regex PotencyUpRegex();

    [GeneratedRegex(@"[Rr]educ\w+ .*\bdamage taken\b|only suffer \d+% of all damage|[Ii]ncreases damage reduction|reduces physical vulnerability")]
    private static partial Regex DamageTakenDownRegex();

    [GeneratedRegex(@"[Ii]ncreas\w+ .*\b(?:damage taken|damage you deal target)\b|rate at which target takes critical hits")]
    private static partial Regex EnemyVulnerabilityRegex();

    [GeneratedRegex(@"(?:[Ll]owers|[Rr]educ\w+) .*\bdamage dealt\b|Damage dealt reduced")]
    private static partial Regex EnemyDamageDownRegex();

    [GeneratedRegex(@"[Ii]ncreas\w+ .*\bdamage dealt\b|^Damage bonus of|[Ii]ncreases damage for the next")]
    private static partial Regex DamageUpRegex();

    [GeneratedRegex(@"[Rr]emov\w+ .*\b(?:detrimental effect|Stun, Sleep)")]
    private static partial Regex StatusRemovalRegex();

    [GeneratedRegex(@"[Nn]ullif\w+ .*\b(?:knockback|Stun|detrimental effect)")]
    private static partial Regex ImmunityRegex();

    [GeneratedRegex(@"\bStun\b|detrimental effect")]
    private static partial Regex StatusImmunityRegex();

    // 既に付いている状態を、条件や消費の対象として挙げているだけの文。
    [GeneratedRegex(@"effect is also removed|under the effect of|when .*afflicted with")]
    private static partial Regex DisruptionMentionRegex();
}
