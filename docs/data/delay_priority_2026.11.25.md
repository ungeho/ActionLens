# 効果適用遅延を標準で表示する技(2026.11.25.0000.0000)

`tools/ActionEffectReport` が生成する。手で編集しない。有効レベル100の英語の説明文による。

- 分類で対象になる技: 101 件
- そのうち、遅延の固定値があり、設定「重要な技のみ」で表示する技: 18 件
- 遅延の固定値がある技: 171 件

遅延は EffectResult までの1つの値。「個々の時刻」が「未確認」の技は、ほかの効果もあり、バリアや軽減がそれぞれ付く時刻は分からない。

## 標準で表示する技

| ID | 名称 | ジョブ | 遅延 | 分類 | 根拠 | ほかの効果 | 個々の時刻 |
|---:|---|---|---:|---|---|---|---|
| 22 | ブルワーク | ナイト | 0.53秒 | DamageTakenDown(ID指定) | Block incoming attacks | AvoidanceUp |  |
| 24 | シールドロブ | 剣術士、ナイト | 0.89秒 | TankRanged(ID指定) | Delivers a ranged attack | Damage |  |
| 30 | インビンシブル | ナイト | 0.62秒 | Invulnerability | Renders you impervious to most attacks. |  |  |
| 46 | トマホーク | 斧術士、戦士 | 0.71秒 | TankRanged(ID指定) | Delivers a ranged attack | Damage |  |
| 185 | 鼓舞激励の策 | 学者 | 0.98秒 | Barrier、Barrier(条件付き) | Additional Effect: Grants Galvanize…. | Heal | 未確認 |
| 188 | 野戦治療の陣 | 学者 | 0.62秒 | DamageTakenDown | Creates a designated area…. | HealOverTime、ResourceGain | 未確認 |
| 3624 | アンメンド | 暗黒騎士 | 0.98秒 | TankRanged(ID指定) | Deals unaspected damage | Damage |  |
| 7432 | ディヴァインベニゾン | 白魔道士 | 0.80秒 | Barrier | Creates a barrier around…. |  |  |
| 7549 | 牽制 | 格闘士、槍術士、モンク、竜騎士、双剣士、忍者、侍、リーパー、ヴァイパー | 0.53秒 | EnemyDamageDown | Lowers target's physical damage…%. |  |  |
| 16139 | ブルータルシェル | ガンブレイカー | 1.07秒 | Barrier(条件付き) | Combo Bonus: Creates a… | Damage、Heal | 未確認 |
| 16143 | サンダーバレット | ガンブレイカー | 0.71秒 | TankRanged(ID指定) | Delivers a ranged attack | Damage |  |
| 16536 | テンパランス | 白魔道士 | 0.62秒 | DamageTakenDown | Increases healing magic potency…%. | HealingPotencyUp | 未確認 |
| 24291 | エウクラシア・ディアグノシス | 賢者 | 0.67秒 | Barrier、Barrier(条件付き) | Additional Effect: Erects a…. | Heal | 未確認 |
| 25751 | 原初の血気 | 戦士 | 0.58秒 | DamageTakenDown、Barrier | Reduces damage taken by 10%. / Stem the Flow Effect…% / Stem the Tide Effect… | Heal | 未確認 |
| 25758 | ハート・オブ・コランダム | ガンブレイカー | 0.67秒 | DamageTakenDown | Reduces damage taken by…%. / Clarity of Corundum Effect…% | Heal | 未確認 |
| 25861 | アクアヴェール | 白魔道士 | 0.62秒 | DamageTakenDown | Reduces damage taken by…%. |  |  |
| 36920 | エクストリームガード | ナイト | 0.53秒 | DamageTakenDown、Barrier | Reduces damage taken by 40%. / Additional Effect: Erects a… |  | 未確認 |
| 36923 | ダムネーション | 戦士 | 0.62秒 | DamageTakenDown | Reduces damage taken by…. | Damage、HealOverTime | 未確認 |

## 対象だが、固定値がないので表示しない技

値は推定しない。測定して採用条件を満たせば、分類を変えなくても表示の対象になる。

| ID | 名称 | ジョブ | 値がない理由 | 分類 | 根拠 |
|---:|---|---|---|---|---|
| 17 | センチネル | 剣術士、ナイト | NoRecord | DamageTakenDown | Reduces damage taken by 30%. |
| 43 | ホルムギャング | 斧術士、戦士 | NotObserved | Invulnerability(DeathPrevention) | Brace yourself for an…. |
| 44 | ヴェンジェンス | 斧術士、戦士 | NoRecord | DamageTakenDown | Reduces damage taken by…. |
| 157 | マバリア | 呪術士、黒魔道士 | TooFew | Barrier | Creates a barrier that…. |
| 186 | 士気高揚の策 | 学者 | NoRecord | Barrier | Additional Effect: Erects a… |
| 805 | フェイイルミネーション | 学者 | TooFew | DamageTakenDown | Increases healing magic potency…%. |
| 2241 | 残影 | 双剣士、忍者 | TooFew | Barrier | Create shadows that nullify…. |
| 2887 | ウェポンブレイク | 機工士 | TooFew | EnemyDamageDown | Lowers target's damage dealt by 10%. |
| 3540 | ディヴァインヴェール | ナイト | TwoAdjacent | Barrier | Creates a barrier around…. |
| 3542 | シェルトロン | ナイト | NoRecord | DamageTakenDown | Reduces damage taken by 15%. |
| 3551 | 原初の直感 | 戦士 | NoRecord | DamageTakenDown | Reduces damage taken by 10%. |
| 3613 | 運命の輪 | 占星術師 | TooFew | DamageTakenDown | Additional Effect: Reduces damage… |
| 3634 | ダークマインド | 暗黒騎士 | NoRecord | DamageTakenDown | Reduces physical damage taken…%. |
| 3636 | シャドウウォール | 暗黒騎士 | NoRecord | DamageTakenDown | Reduces damage taken by 30%. |
| 3638 | リビングデッド | 暗黒騎士 | NoRecord | Invulnerability(DeathPrevention)(条件付き) | While under the effect…. |
| 7382 | インターベンション | ナイト | TooFew | DamageTakenDown、DamageTakenDown(条件付き) | Reduces target party member's…%. / Additional Effect: Increases damage… / Knight's Resolve Effect: Reduces…% |
| 7385 | パッセージ・オブ・アームズ | ナイト | TooFew | DamageTakenDown | Increases block rate to…. |
| 7388 | シェイクオフ | 戦士 | HeldForOtherTargets | Barrier | Creates a barrier around…. |
| 7393 | ブラックナイト | 暗黒騎士 | TooFew | Barrier | Creates a barrier around…. |
| 7394 | 金剛の極意 | モンク | TooFew | DamageTakenDown | Reduces damage taken by 20%. |
| 7405 | トルバドゥール | 吟遊詩人 | NoRecord | DamageTakenDown | Reduces damage taken by…%. |
| 7433 | インドゥルゲンティア | 白魔道士 | HeldForOtherTargets | DamageTakenDown | Grants Confession to self…%. |
| 7498 | 心眼 | 侍 | NoRecord | DamageTakenDown | Reduces the amount of…%. |
| 7531 | ランパート | 剣術士、斧術士、ナイト、戦士、暗黒騎士、ガンブレイカー | TwoAdjacent | DamageTakenDown | Reduces damage taken by 20%. |
| 7535 | リプライザル | 剣術士、斧術士、ナイト、戦士、暗黒騎士、ガンブレイカー | TwoAdjacent | EnemyDamageDown | Reduces damage dealt by…%. |
| 7560 | アドル | 呪術士、黒魔道士、巴術士、召喚士、赤魔道士、青魔道士、ピクトマンサー | TooFew | EnemyDamageDown | Lowers target's physical damage…%. |
| 11388 | 臭い息 | 青魔道士 | NoRecord | EnemyDamageDown | Additional Effect: Damage dealt reduced 10% |
| 11417 | マイティガード | 青魔道士 | NoRecord | DamageTakenDown | Reduces damage taken by…. |
| 11424 | 超硬化 | 青魔道士 | NoRecord | DamageTakenDown | Reduces damage taken by…. |
| 16012 | 守りのサンバ | 踊り子 | TooFew | DamageTakenDown | Reduces damage taken by…%. |
| 16140 | カモフラージュ | ガンブレイカー | TwoAdjacent | DamageTakenDown | Increases parry rate by…%. |
| 16148 | ネビュラ | ガンブレイカー | NoRecord | DamageTakenDown | Reduces damage taken by 30%. |
| 16152 | ボーライド | ガンブレイカー | TooFew | Invulnerability | Reduces HP by 50…. |
| 16160 | ハート・オブ・ライト | ガンブレイカー | TooFew | DamageTakenDown | Reduces physical damage taken…. |
| 16161 | ハート・オブ・ストーン | ガンブレイカー | NoRecord | DamageTakenDown | Reduces damage taken by…%. |
| 16464 | 原初の猛り | 戦士 | TooFew | DamageTakenDown、Barrier | Nascent Glint Effect: Restores…% / Additional Effect: Grants Stem…% / Additional Effect: Grants Stem… |
| 16471 | ダークミッショナリー | 暗黒騎士 | TooFew | DamageTakenDown | Reduces physical damage taken…. |
| 16538 | フェイイルミネーション | 学者 | NotObserved | DamageTakenDown | Fey Illumination/Seraphic Illumination…% |
| 16546 | コンソレイション | 学者 | NotObserved | Barrier | Additional Effect: Erects a… |
| 16547 | コンソレイション | 学者 | TooFew | Barrier | Additional Effect: Erects a… |
| 16548 | セラフィックヴェール | 学者 | TooFew | Barrier | Additional Effect: Erects a… |
| 16551 | セラフィックイルミネーション | 学者 | TooFew | DamageTakenDown | Increases healing magic potency…%. |
| 16556 | 星天交差 | 占星術師 | TooFew | Barrier | Additional Sect Effect: Erects… |
| 16559 | ニュートラルセクト | 占星術師 | NoRecord | Barrier(条件付き) | Additional Effect: When casting… |
| 16889 | タクティシャン | 機工士 | TwoAdjacent | DamageTakenDown | Reduces damage taken by…%. |
| 18304 | ゴブスキン | 青魔道士 | NoRecord | Barrier | Creates a barrier around…. |
| 18315 | カクトガード | 青魔道士 | NoRecord | DamageTakenDown、DamageTakenDown(条件付き) | Reduces target party member's…%. / Increases damage reduction to…. |
| 23273 | 玄結界 | 青魔道士 | NoRecord | DamageTakenDown | Summons a chelonian gate…%. |
| 23280 | ドラゴンフォース | 青魔道士 | NoRecord | DamageTakenDown、DamageTakenDown(条件付き) | Reduces damage taken by 20%. / Increases damage reduction to…. |
| 24292 | エウクラシア・プログノシス | 賢者 | NoRecord | Barrier | Additional Effect: Erects a… |
| 24298 | ケーラコレ | 賢者 | HeldForOtherTargets | DamageTakenDown | Reduces damage taken by…%. |
| 24303 | タウロコレ | 賢者 | TooFew | DamageTakenDown | Additional Effect: Reduces target's…% |
| 24305 | ハイマ | 賢者 | TooFew | Barrier | Erects a magicked barrier…. |
| 24310 | ホーリズム | 賢者 | TooFew | Barrier、DamageTakenDown | Additional Effect: Erects a… / Additional Effect: Reduces damage…% |
| 24311 | パンハイマ | 賢者 | TooFew | Barrier | Erects a magicked barrier…. |
| 24404 | アルケインクレスト | リーパー | NoRecord | Barrier | Grants Crest of Time…. |
| 25746 | ホーリーシェルトロン | ナイト | NotObserved | DamageTakenDown | Reduces damage taken by 15%. / Knight's Resolve Effect: Reduces…% |
| 25754 | オブレーション | 暗黒騎士 | NoRecord | DamageTakenDown | Reduces damage taken by…%. |
| 25789 | インプロビゼーション・フィニッシュ | 踊り子 | NoRecord | Barrier | Creates a barrier around…. |
| 25799 | 守りの光 | 巴術士、召喚士 | NotObserved | Barrier | Radiant Aegis Effect: Creates… |
| 25841 | 守りの光 | 巴術士、召喚士 | TooFew | Barrier | Creates a barrier around…. |
| 25857 | バマジク | 赤魔道士 | TooFew | DamageTakenDown | Reduces magic damage taken…%. |
| 25868 | 疾風怒濤の計 | 学者 | TooFew | DamageTakenDown | Desperate Measures Effect: Reduces…% |
| 25873 | エクザルテーション | 占星術師 | NoRecord | DamageTakenDown | Reduces damage taken by…%. |
| 34575 | フォースフィールド | 青魔道士 | NoRecord | DamageTakenDown | Physical Vulnerability Down Effect…% |
| 34685 | テンペラコート | ピクトマンサー | NotObserved | Barrier | Creates a barrier around…. |
| 34686 | テンペラグラッサ | ピクトマンサー | NoRecord | Barrier | Removes Tempera Coat to…. |
| 36927 | シャドウヴィジル | 暗黒騎士 | NoRecord | DamageTakenDown | Reduces damage taken by 40%. |
| 36935 | グレートネビュラ | ガンブレイカー | TooFew | DamageTakenDown | Reduces damage taken by 40%. |
| 36962 | 天眼通 | 侍 | TwoAdjacent | DamageTakenDown、DamageTakenDown(条件付き) | Reduces the amount of…%. / Tengentsu's Foresight Effect: Gradually…% |
| 37011 | ディヴァインカレス | 白魔道士 | TwoAdjacent | Barrier | Creates a barrier around…. |
| 37013 | 意気軒昂の策 | 学者 | HeldForOtherTargets | Barrier | Additional Effect: Erects a… |
| 37015 | マニフェステーション | 学者 | NoRecord | Barrier、Barrier(条件付き) | Additional Effect: Grants Galvanize…. |
| 37016 | アクセッション | 学者 | NoRecord | Barrier | Additional Effect: Erects a… |
| 37025 | ビエルゴの塔 | 占星術師 | TooFew | Barrier | Creates a barrier around…. |
| 37027 | 世界樹の幹 | 占星術師 | TooFew | DamageTakenDown | Reduces damage taken by…%. |
| 37031 | サンサイン | 占星術師 | NoRecord | DamageTakenDown | Reduces damage taken by…%. |
| 37034 | エウクラシア・プログノシスII | 賢者 | HeldForOtherTargets | Barrier | Additional Effect: Erects a… |
| 44886 | 魔獣技 | 魔獣使い | NoRecord | DamageTakenDown、Barrier | Beast Kinship Effect: Action reduces physical vulnerability / Scale Kinship Effect: Action absorbs magic damage |
| 44896 | ビーストスキン | 魔獣使い | NoRecord | DamageTakenDown | Reduces physical damage taken…%. |
| 44897 | ヴァイルスキン | 魔獣使い | NoRecord | DamageTakenDown(ID指定) | increases block rate to 100% |
| 44899 | シードサワー | 魔獣使い | NoRecord | EnemyDamageDown | Seeds Sown Effect: Reduces… |
| 44901 | スケイルスキン | 魔獣使い | NoRecord | Barrier | Creates a barrier around…. |

## 防御に関わるが、対象にしない技

ダメージそのものを減らす、または防ぐ効果ではないもの。最大HPの上昇、かばう、回避など。

| ID | 名称 | ジョブ | 遅延 | 効果 |
|---:|---|---|---|---|
| 27 | かばう | ナイト | TooFew | Cover |
| 40 | スリル・オブ・バトル | 斧術士、戦士 | TwoAdjacent | MaximumHpUp、HealingReceivedUp |
| 7389 | 原初の解放 | 戦士 | TwoAdjacent | CriticalHitUp、DirectHitUp、KnockbackImmunity、StatusImmunity |
| 7548 | アームズレングス | 剣術士、格闘士、斧術士、槍術士、弓術士、ナイト、モンク、戦士、竜騎士、吟遊詩人、双剣士、忍者、機工士、暗黒騎士、侍、ガンブレイカー、踊り子、リーパー、ヴァイパー | TooFew | KnockbackImmunity、Slow |
| 7559 | 堅実魔 | 幻術士、呪術士、白魔道士、黒魔道士、巴術士、召喚士、学者、占星術師、赤魔道士、青魔道士、賢者、ピクトマンサー | TooFew | CastProtection、KnockbackImmunity |
| 11410 | ガマの脂 | 青魔道士 | NoRecord | AvoidanceUp |
| 18306 | 防御指示 | 青魔道士 | NoRecord | Cover |
| 18320 | 捕食 | 青魔道士 | NoRecord | Damage、MaximumHpUp、Heal |
| 25867 | 生命回生法 | 学者 | Adopted | MaximumHpUp、HealingReceivedUp |
| 44898 | クラウドスキム | 魔獣使い | NoRecord | AvoidanceUp |
| 46751 | ひきつけろ | 魔獣使い | NoRecord | Cover |

## 検出漏れの確認

対象にならなかったが、説明文に、軽減・バリア・無敵で使う語がある技。内容は人が確かめる。

| ID | 名称 | 遅延 | 該当する文 |
|---:|---|---|---|
| 20 | ファイト・オア・フライト | TwoAdjacent | Increases damage dealt by 25%. |
| 38 | バーサク | NoRecord | Increases damage dealt when…. |
| 45 | シュトルムブレハ | Adopted | Combo Bonus: Grants Surging…% |
| 83 | ライフサージ | TooFew | Increases damage dealt when…. / Additional Effect: Absorbs a… |
| 85 | ランスチャージ | TooFew | Increases damage dealt by 10%. |
| 87 | ディセムボウル | NoRecord | Power Surge Effect: Increases…% |
| 101 | 猛者の撃 | NoRecord | Increases damage dealt by 15%. |
| 114 | 賢人のバラード | NoRecord | Grants Mage's Ballad to…%. |
| 167 | エナジードレイン | TwoAdjacent | Additional Effect: Absorbs a… |
| 2248 | ぶんどる | NoRecord | Additional Effect: Increases target's…% |
| 2876 | 整備 | TwoAdjacent | Increases damage dealt when…. |
| 3555 | ゲイルスコグル | TooFew | Life of the Dragon…% |
| 3560 | アイアンジョー | NoRecord | Additional Effect: If the… |
| 3561 | 時神のピーアン | NoRecord | Removes one select detrimental…. |
| 3586 | 応急戦術 | TooFew | Transforms the next Galvanize…. |
| 7389 | 原初の解放 | TwoAdjacent | Increases damage dealt when…. / Additional Effect: Grants Inner… |
| 7395 | 紅蓮の極意 | TwoAdjacent | Increases damage dealt by 15%. |
| 7396 | 桃園結義 | TooFew | Brotherhood Effect: Increases damage dealt by 5% |
| 7397 | ソニックスラスト | NotObserved | Power Surge Effect: Increases…% |
| 7478 | 陣風 | TwoAdjacent | Fugetsu Effect: Increases damage dealt by 13% |
| 7484 | 満月 | NoRecord | Fugetsu Effect: Increases damage dealt by 13% |
| 7520 | エンボルデン | HeldForOtherTargets | Increases own magic damage…%. |
| 7542 | ブラッドバス | TwoAdjacent | Converts a portion of…. |
| 7553 | フットグレイズ | NoRecord | Target unbound if damage taken. |
| 7571 | 救出 | NoRecord | Instantly draws target party…. |
| 11411 | ガードオファ | NoRecord | Increases target's damage taken by 5%. |
| 11415 | 月の笛 | NoRecord | Grants the effect of…%. |
| 11418 | アイススパイク | NoRecord | Counters enemies with ice…. |
| 11421 | 不思議な光 | NoRecord | Increases magic damage taken…%. |
| 11431 | 水神のヴェール | NoRecord | Counters enemies with water…. |
| 16138 | ノー・マーシー | TwoAdjacent | Increases damage dealt by 20%. |
| 16462 | ミスリルテンペスト | TooFew | Combo Bonus: Grants Surging…% |
| 16466 | 暗黒の波動 | NoRecord | Additional Effect: Grants Darkside…% |
| 16467 | 暗黒の剣 | NoRecord | Additional Effect: Grants Darkside…% |
| 16469 | 漆黒の波動 | TooFew | Additional Effect: Grants Darkside…% |
| 16470 | 漆黒の剣 | Adopted | Additional Effect: Grants Darkside…% |
| 16545 | サモン・セラフィム | NotObserved | Summons Seraph to fight…. |
| 16552 | ディヴィネーション | TooFew | Increases damage dealt by…%. |
| 17215 | サモン・エオス | NotObserved | Summons the faerie Eos…. |
| 18320 | 捕食 | NoRecord | Additional Effect: Restores an… |
| 18321 | プチライブラ | NoRecord | Physical Attenuation Effect: Increases…% / Astral Attenuation Effect: Increases…% / Umbral Attenuation Effect: Increases…% |
| 23276 | 闘争本能 | NoRecord | Increases movement speed by…. |
| 23279 | マスタードボム | NoRecord | Additional Effect: Enemies affected… |
| 23283 | 水脈の呪詛 | NoRecord | Cannot be used outside…. |
| 24405 | アルケインサークル | NoRecord | Increases damage dealt by…%. |
| 25785 | 光神のフィナーレ | NoRecord | Increases damage dealt by…. |
| 25801 | シアリングライト | TooFew | Increases damage dealt by…%. |
| 25874 | マクロコスモス | TooFew | For the effect's duration…. |
| 34564 | 大回転 | NoRecord | Cannot be used outside…. |
| 34565 | スキルトロン | NoRecord | Counters enemies with unaspected…. |
| 34608 | 弐の牙【猛襲】 | Adopted | Hunter's Instinct Effect: Increases…% |
| 34616 | 弐の大牙【猛襲】 | NoRecord | Hunter's Instinct Effect: Increases…% |
| 34621 | 弐の蛇【猛襲】 | Adopted | Hunter's Instinct Effect: Increases…% |
| 34624 | 弐の大蛇【猛襲】 | NoRecord | Hunter's Instinct Effect: Increases…% |
| 34675 | イマジンスカイ | TooFew | Render a star streaming…%. |
| 36925 | ルイネーター | TwoAdjacent | Increases damage dealt when…. |
| 36955 | スパイラルブロウ | TooFew | Power Surge Effect: Increases…% |
| 36957 | 毒盛の術 | TooFew | Additional Effect: Increases target's…% |
| 36984 | フィニシングムーブ | TooFew | Standard Finish Effect: Increases…% |
| 37023 | アーゼマの均衡 | TooFew | Increases damage dealt by…. |
| 37026 | ハルオーネの槍 | TooFew | Increases damage dealt by…. |
| 37037 | 応急戦術 | NoRecord | Transforms the next Galvanize…. |

## 固定値があるが、標準では表示しない技

設定「測定済みの全アクション」、開発者表示、診断JSON では確認できる。

ファストブレード(9)、ライオットソード(15)、サークル・オブ・ドゥーム(23)、ヘヴィスウィング(31)、シュトルムヴィント(42)、シュトルムブレハ(45)、ウォークライ(52)、双掌打(61)、破砕拳(66)、双竜脚(74)、ピアシングタロン(90)、レイズ(125)、神速魔(136)、リジェネ(137)、ベネディクション(140)、ファイガ(152)、ブリザガ(154)、エーテルフロー(166)、光の癒し(802)、双刃旋(2240)、風断ち(2242)、ゴアブレード(3538)、ロイヤルアソリティ(3539)、陰陽闘気斬(3547)、アサイラム(3569)、テトラグラマトン(3570)、ブリザジャ(3576)、ファイジャ(3577)、ライトスピード(3606)、ハードスラッシュ(3617)、サイフォンストライク(3623)、ホーリースピリット(7384)、ブラッドスピラー(7392)、ヒートスラッグショット(7412)、ヒートクリーンショット(7413)、三連魔(7421)、深謀遠慮の策(7434)、連環計(7436)、士風(7479)、雪風(7480)、燕飛(7486)、必殺剣・暁天(7492)、明鏡止水(7499)、ヴァルファイア(7510)、ヴァルストーン(7511)、ヴァルケアル(7514)、フレッシュ(7517)、アクセラレーション(7518)、コントルシクスト(7519)、マナフィケーション(7521)、ヴァルフレア(7525)、ヴァルホーリー(7526)、トゥルーノース(7546)、迅速魔(7561)、ルーシッドドリーム(7562)、カスケード(15989)、ファウンテン(15990)、ファウンテンフォール(15992)、剣の舞い(16005)、ソリッドバレル(16145)、ソニックブレイク(16153)、ジャギュラーリップ(16156)、アイガウジ(16158)、バーストストライク(16162)、ホーリーサークル(16458)、コンフィテオル(16459)、インターヴィーン(16461)、インナーカオス(16465)、漆黒の剣(16470)、竜眼雷電(16479)、必殺剣・閃影(16481)、意気衝天(16482)、照破(16487)、エアアンカー(16500)、クイーン・パイルバンカー(16503)、デスペア(16505)、アンガジェマン(16527)、スコーチ(16530)、ハート・オブ・ソラス(16531)、ハート・オブ・ミゼリ(16535)、秘策(16542)、クイーン・ローラーダッシュ(17206)、ルインラ(17870)、エゲイロー(24287)、ドシスIII(24312)、フレグマIII(24313)、エウクラシア・ドシスIII(24314)、トキシコンII(24316)、プネウマ(24318)、ダブルダウン(25760)、マウンテンバスター(25836)、レゾリューション(25858)、極炎法(25865)、生命回生法(25867)、フォールマレフィク(25871)、壱の牙【咬創】(34606)、弐の牙【猛襲】(34608)、弐の牙【疾速】(34609)、参の牙【側撃】(34610)、参の牙【側裂】(34611)、参の牙【背撃】(34612)、参の牙【背裂】(34613)、壱の蛇【強砕】(34620)、弐の蛇【猛襲】(34621)、弐の蛇【疾速】(34622)、祖霊降ろし(34626)、祖霊の牙【弐】(34628)、祖霊の牙【参】(34629)、祖霊の牙【肆】(34630)、祖霊の大蛇牙(34631)、飛蛇の牙(34632)、飛蛇の尾(34633)、蛇尾撃(34634)、双牙乱撃(34637)、祖霊の蛇【壱】(34640)、祖霊の蛇【弐】(34641)、祖霊の蛇【参】(34642)、祖霊の蛇【肆】(34643)、飛蛇乱尾撃(34645)、蛇の霊気(34647)、レッドファイア(34650)、グリーンエアロ(34651)、ブルーウォータ(34652)、ホワイトホーリー(34662)、イマジンハンマー(34674)、ハンマースタンプ(34678)、ゲベート(36918)、インペラトル(36921)、ブレード・オブ・オナー(36922)、ルーラー・オブ・ハート(36938)、エンド・オブ・ハート(36939)、猿舞連撃(36945)、竜頷正拳撃(36946)、虎襲崩拳(36947)、乾坤闘気弾(36950)、雲蒸竜変(36952)、暁風(36963)、残心(36964)、天道返し雪月花(36968)、ブレイズショット(36978)、チェックメイト(36980)、エクスカベーター(36981)、フルメタルバースト(36982)、ラストダンス(36983)、アンブラルインパルス(36994)、ジョルガ(37004)、ブライヤー・クロゼ(37005)、ノーブルインパクト(37006)、プリフルジェンス(37007)、グレアジャ(37009)、埋伏の毒(37012)、プシュケー(37033)、エンツヴェルクハウ(45961)

## レベルで対象かどうかが変わる技

| ID | 名称 | ジョブ | 対象になるレベル |
|---:|---|---|---|
| 16139 | ブルータルシェル | ガンブレイカー | 52〜100 |
