// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

/// <summary>
/// テスト用の説明文の文型。解析規則ごとに、規則が照合する語句(「with a potency of N」など)だけを使い、残りは自分で書いた文にする。
/// 公式の説明文を写したり、短くしたりして追加しないこと。追加の手順は tools/PublicTestData/README.md を参照。
/// </summary>
/// <remarks>{1} は数値、{A} は名前や属性。先に書いたものから順に使われる。</remarks>
internal static partial class TestDescriptions
{
    public static readonly IReadOnlyDictionary<string, string> Templates = Build();

    private static Dictionary<string, string> Build()
    {
        var all = new Dictionary<string, string>
        {
            // 関係のない文。数値や名前があっても解析に影響しないことを、すべてのテストで同時に確かめる。
            ["noise.weather"] = "The weather report for the practice yard is on page 12.",
            ["noise.tea"] = "Tea is served at 3 bells, and biscuits cost 25 coins.",
            ["noise.color"] = "The handle is painted green on odd days.",
            ["noise.shelf"] = "Shelf 7 holds 140 spare ribbons.",
            ["noise.bird"] = "A sparrow once watched 2 rehearsals from the roof.",
            ["noise.names"] = "The notebook has a chapter about {A}.",
            ["noise.names2"] = "The notebook has chapters about {A}, then {B}.",
            ["noise.names3"] = "The notebook has chapters about {A}, then {B}, then {C}.",
            ["noise.names4"] = "The notebook has chapters about {A}, then {B}, then {C}, then {D}.",
            ["noise.names5"] = "The notebook has chapters about {A}, then {B}, then {C}, then {D}, then {E}.",
            ["note.weaponskill"] = "The word weaponskill is written on the last page.",
            ["note.weaponskillName"] = "The word weaponskill is written next to {A}.",
            ["note.change"] = "※{A} may turn into {B} later on",
            ["note.hotbar"] = "※{A} has no slot of its own",

            // 値だけの行(「見出し: 数値」)。
            ["value"] = "{1}",
            ["seconds"] = "{1}s",
            ["name"] = "{A}",
            ["value.falloff"] = "{1} at first, then {2}% less for all remaining enemies",
            ["value.perStack"] = "{1} for every remaining stack",
            ["positional.rear"] = "{1} when executed from a target's rear",
            ["positional.flank"] = "{1} when executed from a target's flank",

            // 使うための条件。
            ["requires.effect"] = "Can only be executed while under the effect of {A}",
            ["requires.effectThen"] = "Can only be executed while under the effect of {A}. The mark is gone afterwards",
            ["requires.effectAnd"] = "Can only be executed while under the effect of {A} with {B} around",
            ["requires.effectNot"] = "Can only be executed while under the effect of {A} and not under the effect of {B}",
            ["requires.effectThree"] = "Can only be executed while under the effect of {A} and {B} with three {C} around",
            ["requires.effectWhen"] = "Can only be executed when under the effect of {A}",
            ["requires.when"] = "Can only be executed when {A}",
            ["requires.combo"] = "Can only be used right behind {A}",

            // 状態やスタックの付与。
            ["grants"] = "Grants {A}",
            ["grants.stacks"] = "Grants {1} stacks of {A}",
            ["grants.stack"] = "Grants a stack of {A}",
            ["grants.itemMaximum"] = "Grants a {A}, up to a maximum of {1}",
            ["grants.stackMaximum"] = "Grants a stack of {A}, up to a maximum of {1}",
            ["grants.one"] = "Grants a {A}",
            ["grants.chance"] = "{1}% chance of granting {A}",
            ["grants.chanceOne"] = "{1}% chance of granting a {A}",
            ["grants.chanceBecoming"] = "{1}% chance of becoming {A}",
            ["grants.after"] = "Grants {A} when executed after {B}",
            ["grants.expires"] = "Grants {A} when the effect expires",
            ["grants.hit"] = "Grants {A} upon taking a hit",
            ["grants.self"] = "Grants {A} to self and nobody else",
            ["grants.target"] = "Grants {A} to one drill target",
            ["grants.near"] = "Grants {A} to self plus all nearby party members",
            ["grants.radius"] = "Grants {A} to self plus party members within {1} yalms",
            ["grants.radiusTwo"] = "Grants {A} and {B} to self plus party members within {1} yalms",
            ["grants.partner"] = "Grants {A} to self plus the chosen {B}",
            ["grants.partnerTwo"] = "Grants {A} and {B} to self plus the chosen {C}",
            ["grants.selfAndAlly"] = "Grants {A} to self and {B} to one drill target",
            ["grants.damageUp"] = "Grants {A}, increasing damage dealt by {1}%",
            ["grants.mitigation"] = "Grants {A} to one drill target, reducing damage taken by {1}%",
            ["grants.mitigationNear"] = "Grants {A} to self plus nearby party members, reducing damage taken by {1}%",
            ["grants.barrierPotency"] = "Grants {A} to one drill target, nullifying damage equivalent to a heal of {1} potency",
            ["grants.uses"] = "Grants {1} stacks of {A}, one for each try at {B}",

            // ゲージなどのリソース。
            ["gauge.up"] = "Increases {A} by {1}",
            ["gauge.upBoth"] = "Increases both {A} by {1}",
            ["gauge.cost"] = "{1}",

            // 威力の上昇。
            ["potency.after"] = "Potency is increased to {1} when executed after {A}",
            ["potency.under"] = "Potency is increased to {1} when the user still has {A}",
            ["potency.bare"] = "Potency is increased to {1}",
            ["potency.additive"] = "Potencies are increased by {1} while under the effect of {A}",
            ["potency.other"] = "Increases potency of {A} by {1}",
            ["potency.otherThe"] = "Increases the potency of {A} by {1}",
            ["potency.otherTwo"] = "Increases potency of {A} by {1} and {B} by {2}",
            ["potency.maximum"] = "Potency increases up to {1} as {A} exceeds minimum cost",
            ["potency.maximumStacks"] = "Potency increases up to {1} as stacks of {A} exceed minimum cost",

            // リキャスト。
            ["recast.reduce"] = "Reduces the recast time of {A} by {1}s",
            ["recast.reduceBoth"] = "Reduces the recast time of both {A} and {B} by {1}s",
            ["recast.shared"] = "The recast timer for this action will be applied to all other weaponskills in the drill",
            ["recast.sharedAfter"] = "After {A}, the recast timer for this action will be applied to all other weaponskills in the drill",
            ["recast.resets"] = "Resets {A} before the next round",
            ["recast.weaponskill"] = "This weaponskill keeps a clock of its own",
            ["extends"] = "Extends {A} time by {1}s to a maximum of {2}s",

            // 移動。
            ["move.toGround"] = "Move quickly to the specified location on the practice floor",
            ["move.selected"] = "Move quickly in the selected direction across the yard",
            ["move.forward"] = "Quickly dash {1} yalms forward along the chalk line",
            ["move.backward"] = "Quickly dash {1} yalms backward along the chalk line",
            ["move.behind"] = "A jump to a location {1} yalms behind you",
            ["move.backstep"] = "A {1}-yalm backstep",
            ["move.away"] = "Jump {1} yalms away from current target and land softly",
            ["move.toEnemy"] = "Rush to a targeted enemy's chalk mark",
            ["move.toAlly"] = "Rush to a chalk mark by a drill partner's side",
            ["move.toPlaced"] = "Move instantly to the {A} left behind by you",
            ["move.pull"] = "Instantly draws target party member to your side of the yard",

            // ペットなど。
            ["pet.familiar"] = "Orders your familiar to sit by the gate",
            ["pet.execute"] = "Calls {A} over and orders it to try {B}",
            ["pet.faerie"] = "Orders faerie to execute {A}",
            ["pet.seraph"] = "Orders Seraph to execute {A}",
            ["pet.faerieOrSeraph"] = "Orders faerie to execute {A}. If Seraph is summoned, orders her to execute {B}",

            // 敵への妨害と弱体。
            ["enemy.knockback"] = "A {1}-yalm knockback",
            ["enemy.damageDown"] = "Damage dealt reduced, {1}% in all",
            ["enemy.damageDownNear"] = "Reduces damage dealt by nearby enemies, {1}% in all",
            ["enemy.attributes"] = "Lowers both practice attributes by {1}%",
            ["enemy.vulnerable"] = "Increases damage taken by the dummy by {1}%",
            ["enemy.vulnerableYou"] = "Increases damage you deal target dummies by {1}%",
            ["enemy.vulnerableNear"] = "Increases damage taken by nearby enemies by {1}%",
            ["enemy.criticalTaken"] = "Raises the rate at which target takes critical hits by {1}%",
            ["enemy.sleep"] = "Lulls the drill dummy and nearby enemies to sleep",
            ["enemy.dispel"] = "Removes one beneficial effect from nearby enemies",
            ["enemy.dotName"] = "Inflicts {A}, a slow damage over time",

            // 回復。
            ["mp.restore"] = "Restores some MP",
            ["mp.gradual"] = "Gradually restores some MP",
            ["mp.percent"] = "Restores {1}% of the MP pool",
            ["mp.free"] = "Next try is made without MP cost",
            ["heal.area"] = "Marks a designated area, granting healing over time to party members inside",
            ["note.area"] = "A paper star hangs in the designated area.",
            ["heal.weaponskill"] = "Restores HP with each weaponskill that lands",
            ["heal.end"] = "A last bit restores HP at the end of the effect's duration",
            ["heal.toState"] = "Restores some HP to targets under the effect of {A} given by the user",
            ["heal.toSelf"] = "Restores to self {1}% of the HP given, if the drill target is one of the allies",
            ["heal.low"] = "Restores HP when HP drops under {1}%, or upon expiration",
            ["heal.absorb"] = "Absorbs a portion of damage dealt as HP",
            ["heal.regen"] = "Grants Regen to one drill target",
            ["heal.delayed"] = "Once the time expires, a healing effect follows",
            ["heal.trigger"] = "Any stack left of {A} will trigger an additional healing effect when time expires",
            ["heal.received"] = "Party members with {A} will receive additional healing upon a cure via {B}",
            ["heal.taking"] = "Taking damage uses {1} stack of {A} to heal self and party members within {2} yalms",
            ["heal.increased"] = "Cure potency is increased to {1} when you are under the effect of {A}",

            // 防御。
            ["defense.impervious"] = "The user is impervious to most attacks during the drill",
            ["defense.lastHp"] = "Blows of the drill will not lower your HP below {1}",
            ["defense.knockback"] = "Nullifies the push of most knockback drills",
            ["defense.block"] = "Increases the block rate by {1}%",
            ["defense.evasion"] = "Increases the evasion of the user by {1}%",
            ["defense.cover"] = "Takes all damage intended for the drill partner",
            ["defense.enmityTop"] = "Whistles loudly, placing yourself at the top of the enmity list",
            ["defense.enmityUp"] = "Loudly increases enmity generation",
            ["defense.enmityTo"] = "Diverts {1}% of enmity to target party member of the drill",
            ["defense.maximumHp"] = "Increases maximum HP by {1}%",
            ["defense.area"] = "Marks an area where party members only suffer {1}% of all damage",
            ["defense.areaDesignated"] = "Creates a designated area where party members only suffer {1}% of all damage",
            ["defense.cleanse"] = "Removes one detrimental effect from the drill target",
            ["defense.cleanseNear"] = "Removes one detrimental effect from nearby party members",
            ["defense.casting"] = "Practice spells are cast without interruption",
            ["barrier.healing"] = "Erects a test barrier equaling {1}% of HP restored",
            ["barrier.healingAll"] = "Erects a test barrier equaling HP restored",
            ["barrier.healingNullify"] = "Nullifies damage equaling {1}% of HP restored",
            ["barrier.criticalSelf"] = "Erects a test barrier which nullifies damage equaling {1}% of HP restored. When critical HP is restored, also grants {A}, nullifying damage equaling {2}% more",
            ["barrier.critical"] = "Grants {A} to one drill target, nullifying damage equaling {1}% of HP restored. When critical HP is restored, also grants {B}, nullifying damage equaling {2}% more",

            ["barrier.magicHealing"] = "Erects a test barrier which nullifies damage equaling {1}% of HP restored",
            ["barrier.potency"] = "Erects a test barrier which nullifies damage equivalent to a heal of {1} potency",

            // 自分の攻撃の強化。
            ["buff.critical"] = "Guarantees a critical hit",
            ["buff.criticalDirect"] = "Guarantees a critical direct hit for the next weaponskill",
            ["buff.criticalFirst"] = "Ensures critical damage for one weaponskill",
            ["buff.instant"] = "The next spell is cast immediately",
            ["buff.instantUp"] = "The next {A} is cast immediately with increased potency",
            ["buff.speed"] = "Reduces every cast time and auto-attack delay by {1}%",
            ["buff.speedWeaponskill"] = "Reduces weaponskill cast time and auto-attack delay by {1}%",
            ["buff.steps"] = "Damage bonus of {A} grows with the number of steps",

            // 継続ダメージ。
            ["dot.plain"] = "Test damage over time",
            ["dot.element"] = "Mild {A} damage over time",
            ["dot.deals"] = "Deals {A} damage over time",
            ["dot.dealsPotency"] = "Deals {A} damage over time with a potency of {1}",
            ["dot.delivers"] = "Hands out test damage over time",
            ["dot.deliversPotency"] = "Hands out test damage over time with a potency of {1}",
            ["dot.groundPlain"] = "Marks a spot, dealing damage with a potency of {1} to any enemies who enter",

            // 分類が変わる特殊な文。
            ["attack.fold"] = "Delivers a threefold attack with a potency of {1}",
            ["attack.steps"] = "Delivers a test attack on nearby enemies. Potency varies with number of steps, then {1}% less for all remaining enemies",
            ["attack.stepsRadius"] = "Delivers a test attack on nearby enemies within {1} yalms. Potency varies with number of steps, then {2}% less for all remaining enemies",
            ["attack.stacks"] = "Delivers a test attack on a whole group. Potency varies with number of stacks, then {1}% less for all remaining enemies",
            ["attack.noValue"] = "Delivers a test attack on a whole group",
            ["attack.jumpBack"] = "Delivers a test attack with a potency of {1}. Returns you to your original position",
            ["attack.rush"] = "Rushes target and delivers a test attack with a potency of {1}",
            ["attack.rushForward"] = "Rushes forward and delivers a test attack with a potency of {1}",
            ["attack.rushForwardFalloff"] = "Rushes forward and delivers a test attack with a potency of {1} at first, then {2}% less for all remaining enemies",
            ["attack.jumpTo"] = "Jumps to the target and delivers a critical direct hit with a potency of {1} at first, then {2}% less for all remaining enemies",

            // 複数の効果を1行に書くもの。
            ["mix.changes"] = "Action effect changes, restoring HP for nearby party members when you are under the effect of {A}",
            ["mix.criticalHeal"] = "{1}% chance the next {A} will restore critical HP",
            ["mix.weaponskillHelp"] = "Grants {A}, which helps with any weaponskill",
            ["mix.strong"] = "Grants {A}, nullifying Stun along with most knockback drills",
            ["mix.potencyUp"] = "Grants {A}, increasing potency of {B} by {1}%",
            ["mix.gaugeWhenHit"] = "Grants {A} and increases {B} by {1} when hit",
            ["mix.stackUpon"] = "Grants a stack of {A} upon a good {B}, up to a maximum of {1}",
            ["mix.hotUnder"] = "Grants healing over time when you are under the effect of {A}",
            ["mix.oneStack"] = "Grants one stack of {A}",
            ["mix.oneStackPer"] = "Grants one stack of {A} for each enemy afflicted with {B}, then wipes the mark",
            ["mix.oneStackCount"] = "Grants {1} stack of {A}",
            ["mix.healSpells"] = "Grants self and nearby party members the {A} charm, restoring HP after landing spells",
            ["mix.receivedArea"] = "Increases HP recovery via healing actions for party members in the designated area by {1}%",
            ["mix.gaugeIf"] = "Increases {A} by {1} if target falls before effect expires",
            ["mix.reductionIf"] = "Increases damage reduction by {1}% if {A} holds",
            ["mix.nextPotency"] = "Increases the potency of the next physical try by {1}",
            ["mix.partnerHeal"] = "The chosen Dance Partner will also heal nearby party members",
            ["mix.wheel"] = "Reduces damage taken by {1}% for party members within {2} yalms and applies {A} to party members within {3} yalms",
            ["mix.focus"] = "Sharpens the {A} by {1}",
            ["mix.whenCasting"] = "When casting {A}, erects a test barrier which nullifies damage",
            ["mix.barrierUnder"] = "Barrier strength rises, now equivalent to a heal of {1} potency, but only when you are under the effect of {A}",
            ["mix.cleanse"] = "Removes one detrimental effect",
            ["mix.vulnerability"] = "Training reduces physical vulnerability",
            ["mix.block"] = "Block incoming attacks with the training shield",
            ["mix.stackGaugeMp"] = "Each stack increases {A} by {1} and restores MP upon landing weaponskills",
            ["mix.stackMp"] = "Each stack pays for {A}, restoring MP when landing either weaponskill",
            ["mix.grantStackGaugeMp"] = "Grants {1} stacks of {A}, each increasing {B} by {2} and restoring MP upon landing weaponskills",
            ["mix.grantStackMp"] = "Grants {1} stacks of {A}, each restoring MP upon landing weaponskills",
            ["mix.grantStackCritical"] = "Grants {1} stacks of {A}, each guaranteeing a critical and direct hit for {B}",
            ["mix.grantStackWeaponskill"] = "Grants {1} stacks of {A}, one for each weaponskill tried",
            ["mix.grantStackCure"] = "Grants {1} stacks of {A}, each increasing the cure potency of {B} by {2}%",
            ["mix.strikes"] = "Grants {A}. In the drill {B} will strike the selected target three times, while {C}'s potency will be increased to {1}",
            ["mix.grantBarrier"] = "Grants {A} to self, creating a test barrier worth {1}% of maximum HP",
            ["mix.grantWhenBarrier"] = "Grants {A} to self plus party members within {1} yalms when barrier is gone",
            ["mix.grantNearTwo"] = "Grants {A} and {B} to every one of the nearby party members",
            ["mix.grantRestoring"] = "Grants one of the party members the effect of {A}, restoring HP when HP falls to {1}%, or upon expiration",
            ["mix.grantRestoringAfter"] = "Grants self the {A} mark and a chosen ally {B}, restoring HP after landing a few good blows",
            ["mix.guarantee"] = "Guarantees that one weaponskill is a critical direct hit",
            ["mix.ifRole"] = "If the partner is a DPS, grants {A}, increasing both critical hit rate and direct hit rate by {1}%",
            ["mix.ifRoleHealing"] = "If the partner is a healer, grants {A}, increasing healing potency by {1}%",
            ["mix.blockArea"] = "Increases block rate to {1}% and marks a designated area where party members only suffer {2}% of all damage",
            ["mix.damageByParty"] = "Increases damage dealt by self or one of the party members by {1}%",
            ["mix.damageByNear"] = "Increases damage dealt by self plus nearby party members by {1}%",
            ["mix.healingMitigation"] = "Increases healing magic potency by {1}%, while reducing damage taken by party members within {2} yalms by {3}%",
            ["mix.healingMitigationNear"] = "Increases healing magic potency of nearby party members by {1}%, and by the way reduces damage taken by nearby party members by {2}%",
            ["mix.castOf"] = "Reduces cast time and recast time of {A} by {1}%",
            ["mix.instantRecast"] = "The next try is cast immediately, and the recast timer of {A} drops by {1}s",
            ["mix.healMitigation"] = "Restores HP, a share of that recovered by {A}, while also reducing damage taken by {1}%",
            ["mix.knockbackBlock"] = "Nullifies most knockback drills and increases block rate to {1}%",
            ["mix.healingUpAlso"] = "Sends the helper home with {A}. Also increases healing magic potency by {1}%",
            ["mix.singleTarget"] = "Increases the potency of single-target weaponskills by {1} during the drill",
            ["mix.impervious"] = "Leaves you impervious to most attacks for a while",
            ["mix.counter"] = "Reduces damage taken by {1}% and delivers a test attack with a potency of {2} every time you suffer a hit",
            ["mix.counters"] = "Counters enemies with {A} damage every time you suffer a hit",
            ["mix.diamond"] = "Reduces damage taken by {1}% while reducing damage dealt by {2}%, then increasing enmity generation and preventing casting interruptions all drill long",
            ["mix.mitigationKnockback"] = "Reduces damage taken by {1}% and nullifies most knockback drills",
            ["mix.mitigationReceived"] = "Reduces damage taken by self plus nearby party members by {1}%, while increasing HP recovered by healing actions by {2}%",
            ["mix.mitigationCritical"] = "Reduces damage taken by {1}%, then also increases critical hit rate by {2}%",
            ["mix.mitigationHeal"] = "Gradually restores your HP bit by bit and reduces damage taken by {1}%",
            ["mix.hotLow"] = "Healing over time begins when HP is under {1}%, or upon expiration",
            ["mix.cleanseThen"] = "Removes one detrimental effect from one of the party members. If there is none, a charm nullifies the next detrimental effect on the drill target",
            ["mix.potencyNoCast"] = "Increases the potency of {A}, and spells need no cast time",
            ["mix.compiled"] = "Restores HP from all the compiled damage when the effect expires",
            ["mix.compiling"] = "In the drill, {1}% of damage taken is compiled",
            ["mix.healAndMp"] = "Softly restores HP and MP of one drill target",
            ["mix.healAll"] = "Restores all of a drill target's HP",
            ["mix.linked"] = "Each time one ally is healed, a linked party member will also recover HP",
            ["mix.enmityBoth"] = "Whistles loudly, placing yourself at the top of the enmity list and increasing enmity generation",
            ["mix.enmityNear"] = "Whistles at nearby enemies, placing yourself at the top of the enmity list",
            ["mix.damageDownNear"] = "Reduces damage dealt by nearby enemies in the yard by {1}%",
            ["mix.convert"] = "Each seal turned in increases your {A} by {1}",
            ["mix.intoHp"] = "Turns some of the damage dealt into HP",
            ["mix.shadows"] = "Paper shadows nullify damage up to {1}% of maximum HP",
            ["mix.knockbackRadius"] = "A {1}-yalm knockback within {2} yalms",
            ["mix.lowersTwo"] = "Lowers the dummy's damage dealt by {1}%, later by {2}%",
            ["mix.healCleanse"] = "Softly restores HP of one drill target while also removing Stun, Sleep, or both",
            ["mix.healClearing"] = "Softly restores HP for nearby party members while {A} and {B} wear off",
            ["mix.resurrect"] = "Resurrects one fallen drill target",
            ["mix.absorbs"] = "Training absorbs magic damage",
            ["mix.damageDownDot"] = "Reduces damage dealt by {1}% and inflicts a slow damage over time",
            ["mix.interrupts"] = "Training delivers a test attack that interrupts one dummy",
            ["mix.coverRadius"] = "Take all damage intended for a party member within {1} yalms",
            ["mix.trainingBlock"] = "Training increases the block rate",
            ["mix.lastHpUnder"] = "While under the effect of {A}, blows of the drill will not lower your HP below {1}",
            ["mix.potencyOf"] = "Increases the potency of {A}",
            ["mix.ownMp"] = "Gradually restores own MP",

            // 使うための条件のうち、名前以外の語も照合するもの。
            ["requires.firearm"] = "Can only be executed when firearm is {A}",
            ["requires.form"] = "Can only be executed when in {A} form",
            ["requires.full"] = "Can only be executed when the {A} is full",
            ["requires.playing"] = "Can only be executed when the {A} still plays with one {B} left",
            ["requires.distinct"] = "Can only be executed while under the effect of three distinct {A}",
            ["ends.other"] = "The effect ends upon using an action other than {A}",
            ["ends.any"] = "The effect ends upon using another action",

            // 条件付きの威力。
            ["when.has"] = "Potency is increased to {1} when the practice dummy still has {A}",
            ["when.hasRemoved"] = "Potency is increased to {1} when the practice dummy still has {A}. The {A} effect is also removed",
            ["when.underRemoved"] = "Potency is increased to {1} when the practice dummy is under the effect of {A}. The {A} effect is also removed",
            ["when.againstRemoved"] = "Potency is increased to {1} against most dummies with {A}. The {A} effect is also removed",
            ["when.heldRemoved"] = "Potency is increased to {1} when the practice dummy is held. The {A} effect is also removed",
            ["when.day"] = "Potency is increased to {1} on a day with clear skies",
            ["when.low"] = "Potency increases up to {1} while the dummy's HP drops toward {2}% of its bar",
            ["when.stacks"] = "Cure potency increases up to {1} with the stacks of {A} gathered so far",
            ["when.double"] = "Cure potency is doubled on good days",
            ["when.gauge"] = "Potency increases as {A} exceeds its usual cost, up to a maximum of {1}",
            ["when.climbs"] = "With {1} stacks the potency climbs to {2}",
            ["when.determined"] = "Potency is determined by the cards on the table",
            ["when.determinedFalloff"] = "Potency is determined by the songs collected, then {1}% less for all remaining enemies",
            ["trigger.inside"] = "All dummies inside {A} take additional {B} damage with a potency of {1}",
            ["trigger.insideFalloff"] = "All dummies inside {A} take additional {B} damage with a potency of {1}, then {2}% less for all remaining enemies",
            ["trigger.again"] = "Executing {A} once more deals {B} damage with a potency of {1} at first, then {2}% less for all remaining enemies",
            ["trigger.star"] = "Executing {A} with {B} up makes a {C}, dealing {D} damage to nearby enemies with a potency of {1}. Also restores HP for nearby party members",
            ["trigger.starWait"] = "Waiting {1}s or trying {A} with {B} up makes a {C}, dealing {D} damage to nearby enemies with a potency of {2}. Also restores HP for nearby party members",
            ["trigger.starUnder"] = "While under the spell of {A}, the user's {B} makes a {C} that deals {D} damage to nearby enemies with a potency of {1}",

            ["dot.bare"] = "Damage over time",
            ["dot.enter"] = "Marks a spot, dealing damage to any enemies who enter",
            ["dot.near"] = "Deals {A} damage over time to nearby enemies",
            ["dot.notAffected"] = "The drill bonus does not affect damage over time",
            ["damage.radius.falloff"] = "Deals {A} damage to dummies within {1} yalms with a potency of {2} at first, then {3}% less for all remaining enemies",
            ["damage.radius"] = "Deals {A} damage to dummies within {1} yalms with a potency of {2}",
            ["damage.rush"] = "Rushes forward and deals {A} damage with a potency of {1}",
            ["damage.rush.falloff"] = "Rushes forward and deals {A} damage with a potency of {1} at first, then {2}% less for all remaining enemies",
            ["damage.rush.radius.falloff"] = "Rushes forward and deals {A} damage to dummies within {1} yalms with a potency of {2} at first, then {3}% less for all remaining enemies",

            // 日本語の説明文。
            ["ja.damage"] = "試し打ちの威力は次のとおり。威力：{1}",
            ["ja.damage.range"] = "試し打ちの威力は次のとおり。威力：{1}～{2}",
            ["ja.heal"] = "手当ての効き目は次のとおり。回復力：{1}",
            ["ja.heal.range"] = "手当ての効き目は次のとおり。回復力：{1}～{2}",
            ["ja.falloffBy"] = "2体目以降の対象への威力は{1}％減少",
            ["ja.falloffTo"] = "2体目以降の対象への威力は{1}％に減少",
        };

        // 攻撃。属性、対象の数、減衰、確定クリティカルなどの組み合わせ。
        foreach (var (id, lead) in new[]
        {
            ("attack", "Delivers a test attack"), ("critical", "Delivers a critical hit"), ("criticalDirect", "Delivers a critical direct hit"),
            ("damage", "Deals {A} damage"), ("damageAsCritical", "Deals {A} damage as a critical direct hit"), ("damagePlain", "Deals damage"),
            ("multi", "Delivers a {A} test attack, each hit landing"),
        })
        {
            foreach (var (to, who) in new[] { ("one", ""), ("group", " on a whole group"), ("around", " on all the nearby enemies") })
            {
                all[$"{id}.{to}"] = $"{lead}{who} with a potency of {{1}}";
                all[$"{id}.{to}.falloff"] = $"{lead}{who} with a potency of {{1}} at first, then {{2}}% less for all remaining enemies";
            }
        }

        // 味方への効果。受ける側の書き方との組み合わせ。
        foreach (var (id, lead, rest) in new[]
        {
            ("heal", "Restores HP", ""), ("healSoft", "Softly restores HP", ""), ("hot", "Gradually restores HP", ""), ("hotGrant", "Grants healing over time", ""), ("hotWords", "Healing over time", ""),
            ("mitigation", "Reduces damage taken", " by {1}%"), ("damageUp", "Increases damage dealt", " by {1}%"),
            ("critical", "Increases critical hit rate", " by {1}%"), ("speed", "Increases movement speed", ""),
            ("received", "Increases HP recovery via healing actions", " by {1}%"), ("receivedBy", "Increases HP recovered by healing actions", " by {1}%"),
            ("healingUp", "Increases healing magic potency", " by {1}%"),
            ("barrierPotency", "Creates a test barrier", ", equivalent to a heal of {1} potency"),
            ("barrierHp", "Creates a test barrier", ", worth {1}% of maximum HP"), ("barrierYourHp", "Creates a test barrier", ", worth {1}% of your maximum HP"),
            ("barrierTargetHp", "Creates a test barrier", ", worth {1}% of target's maximum HP"),
        })
        {
            foreach (var (to, who) in new[]
            {
                ("any", ""), ("self", " for self alone"), ("target", " for one drill target"), ("near", " for self plus nearby party members"),
                ("party", " for self plus one of the party members"),
            })
            {
                all[$"ally.{id}.{to}"] = lead + who + rest;
            }
        }

        foreach (var (id, lead) in new[] { ("heal", "Restores HP"), ("hot", "Gradually restores HP") })
        {
            all[$"ally.{id}.radius"] = lead + " for party members within {1} yalms";
        }

        return all;
    }
}
