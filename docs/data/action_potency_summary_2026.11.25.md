# 威力・回復力の解析の集計(2026.11.25.0000.0000)

`tools/ActionPotencyReport` が生成する。手で編集しない。有効レベル100の英語の説明文を解析した結果。

「構造化済み」は、説明文の威力に関わる行をすべて分類できたことを表す。実際のダメージや挙動と一致することは意味しない。

## 全体

| 状態 | 登録可能 | 変化先など | 合計 |
|---|---:|---:|---:|
| 構造化済み(Parsed) | 559 | 211 | 770 |
| 一部だけ構造化(Partial) | 14 | 12 | 26 |
| 未対応(Unsupported) | 7 | 0 | 7 |
| 威力・回復力の記載なし(NoPotency) | 245 | 39 | 284 |
| 説明文なし(NoDescription) | 0 | 0 | 0 |
| 合計 | 825 | 262 | 1087 |

直接攻撃の威力を持つ 665 件のうち、無条件の値を1つに決められる: 627 件。決められないものは比較に使わない。

レベル以外の習得条件(UnlockLink)を持つ: 333 件。

## ジョブ別

複数のジョブで使うものは、それぞれのジョブに数える。

| ID | ジョブ | 対象 | 構造化済み | 一部 | 未対応 | 記載なし |
|---:|---|---:|---:|---:|---:|---:|
| 1 | 剣術士 | 18 | 7 | 0 | 0 | 11 |
| 2 | 格闘士 | 16 | 9 | 0 | 0 | 7 |
| 3 | 斧術士 | 19 | 7 | 0 | 0 | 12 |
| 4 | 槍術士 | 14 | 7 | 0 | 1 | 6 |
| 5 | 弓術士 | 16 | 8 | 0 | 0 | 8 |
| 6 | 幻術士 | 15 | 8 | 0 | 0 | 7 |
| 7 | 呪術士 | 16 | 8 | 1 | 0 | 7 |
| 19 | ナイト | 46 | 30 | 0 | 0 | 16 |
| 20 | モンク | 47 | 29 | 1 | 0 | 17 |
| 21 | 戦士 | 40 | 26 | 0 | 0 | 14 |
| 22 | 竜騎士 | 39 | 29 | 0 | 1 | 9 |
| 23 | 吟遊詩人 | 40 | 24 | 0 | 0 | 16 |
| 24 | 白魔道士 | 44 | 28 | 3 | 0 | 13 |
| 25 | 黒魔道士 | 39 | 24 | 1 | 0 | 14 |
| 26 | 巴術士 | 30 | 20 | 0 | 0 | 10 |
| 27 | 召喚士 | 85 | 69 | 0 | 0 | 16 |
| 28 | 学者 | 58 | 34 | 2 | 0 | 22 |
| 29 | 双剣士 | 15 | 7 | 1 | 0 | 7 |
| 30 | 忍者 | 61 | 40 | 2 | 0 | 19 |
| 31 | 機工士 | 45 | 24 | 7 | 2 | 12 |
| 32 | 暗黒騎士 | 42 | 26 | 0 | 0 | 16 |
| 33 | 占星術師 | 55 | 30 | 3 | 1 | 21 |
| 34 | 侍 | 45 | 33 | 0 | 0 | 12 |
| 35 | 赤魔道士 | 51 | 41 | 0 | 0 | 10 |
| 36 | 青魔道士 | 136 | 92 | 1 | 0 | 43 |
| 37 | ガンブレイカー | 45 | 26 | 0 | 0 | 19 |
| 38 | 踊り子 | 47 | 29 | 0 | 0 | 18 |
| 39 | リーパー | 44 | 33 | 0 | 0 | 11 |
| 40 | 賢者 | 47 | 31 | 3 | 0 | 13 |
| 41 | ヴァイパー | 51 | 35 | 6 | 0 | 10 |
| 42 | ピクトマンサー | 48 | 27 | 0 | 0 | 21 |
| 43 | 魔獣使い | 43 | 18 | 0 | 3 | 22 |

## 構造化した値の種類と条件

| 種類 | 条件 | 値の数 | アクション数 | 例 |
|---|---|---:|---:|---|
| Damage | なし | 627 | 627 | ファストブレード (9) |
| Damage | Combo | 54 | 54 | ライオットソード (15) |
| Damage | Positional | 29 | 23 | 崩拳 (56) |
| Damage | ComboPositional | 8 | 8 | 桜華狂咲 (88) |
| Damage | State | 89 | 80 | 連撃 (53) |
| Damage | StackCount | 40 | 10 | ピッチパーフェクト (7404) |
| Damage | ScalingMaximum | 6 | 6 | エイペックスアロー (16496) |
| Damage | Triggered | 10 | 8 | ヴェンジェンス (44) |
| Heal | なし | 68 | 68 | ケアル (120) |
| Heal | Combo | 3 | 3 | シュトルムヴィント (42) |
| Heal | State | 31 | 28 | 原初の猛り (16464) |
| Heal | ScalingMaximum | 1 | 1 | ディグニティ (3614) |
| Heal | Triggered | 13 | 11 | 原初の直感 (3551) |
| DamageOverTime | なし | 46 | 46 | サークル・オブ・ドゥーム (23) |
| DamageOverTime | Combo | 2 | 2 | 桜華狂咲 (88) |
| DamageOverTime | State | 2 | 2 | 泥団子遊び (34569) |
| HealOverTime | なし | 23 | 23 | メディカラ (133) |
| HealOverTime | State | 12 | 12 | 運命の輪 (3613) |
| HealOverTime | ScalingMaximum | 1 | 1 | 大掃除 (34570) |
| Barrier | なし | 31 | 30 | マバリア (157) |
| Barrier | Combo | 1 | 1 | ブルータルシェル (16139) |
| Barrier | State | 4 | 3 | ニュートラルセクト (16559) |

## 追加対象への減衰

| 書き方 | 割合 | 追加対象に残る割合 | アクション数 |
|---|---:|---:|---:|
| ReducedBy | 15% | 85% | 1 |
| ReducedBy | 20% | 80% | 4 |
| ReducedBy | 25% | 75% | 9 |
| ReducedBy | 30% | 70% | 5 |
| ReducedBy | 35% | 65% | 8 |
| ReducedBy | 40% | 60% | 10 |
| ReducedBy | 50% | 50% | 84 |
| ReducedBy | 55% | 45% | 7 |
| ReducedBy | 60% | 40% | 30 |
| ReducedBy | 65% | 35% | 3 |
| ReducedBy | 70% | 30% | 10 |
| ReducedBy | 75% | 25% | 14 |
| ReducedBy | 85% | 15% | 1 |

## 複数回攻撃

1回の使用で同じ対象に複数回攻撃する値。全ジョブ・習得レベル以上の全レベルを調べ、値か回数が変わるレベルごとに載せる。合計は主対象への1回の使用の値。
「1回分×回数」は説明文が1回あたりの威力を書くもの(英語の each hit)、「合計とみなす」は個別の例外で説明文の値をそのまま合計とするもの、
「効果中」は別のアクションの効果の説明文が回数を書くもの。継続ダメージ、追加効果、派生技、範囲の対象数は攻撃回数に含めない。

| ID | 名称 | ジョブ | 有効レベル | 種類 | 条件 | 1回分 | 回数 | 合計 | 減衰 |
|---:|---|---|---|---|---|---:|---:|---:|---|
| 98 | ストレートショット | 弓術士 | 38〜100 | 効果中(乱れ撃ち) | State: Barrage | 200 | 3 | 600 | なし |
| 98 | ストレートショット | 吟遊詩人 | 38〜69 | 効果中(乱れ撃ち) | State: Barrage | 200 | 3 | 600 | なし |
| 3566 | 夢幻三段 | 忍者 | 56〜100 | 1回分×回数 | なし | 180 | 3 | 540 | なし |
| 3643 | カーヴ・アンド・スピット | 暗黒騎士 | 60〜93 | 合計とみなす | なし | — | 3 | 510 | なし |
| 3643 | カーヴ・アンド・スピット | 暗黒騎士 | 94〜100 | 合計とみなす | なし | — | 3 | 540 | なし |
| 7409 | リフルジェントアロー | 吟遊詩人 | 70〜93 | 効果中(乱れ撃ち) | State: Barrage | 260 | 3 | 780 | なし |
| 7409 | リフルジェントアロー | 吟遊詩人 | 94〜100 | 効果中(乱れ撃ち) | State: Barrage | 280 | 3 | 840 | なし |
| 23264 | 銛三段 | 青魔道士 | 1〜100 | 1回分×回数 | なし | 150 | 3 | 450 | なし |
| 23285 | マトラマジック | 青魔道士 | 1〜100 | 1回分×回数 | なし | 50 | 8 | 400 | なし |
| 23285 | マトラマジック | 青魔道士 | 1〜100 | 1回分×回数 | State: when you are under… | 100 | 8 | 800 | なし |

この説明文の値の攻撃回数としては読まなかった、回数を含む行(有効レベル100)。ほかのアクションや状態の名前に含まれる語、判定できない回数、
別の技の回数を変える効果(対象の技の「効果中」の値として上の表に載せたもの)。

- 107 乱れ撃ち(Modifier。ストレートショット・リフルジェントアローの効果中の値に使う): Grants Barrage, allowing the….
- 15991 リバースカスケード(Modifier): Additional Effect: 50% chance…
- 15992 ファウンテンフォール(Modifier): Additional Effect: 50% chance…
- 15995 ライジングウィンドミル(Modifier): Additional Effect: 50% chance…
- 15996 ブラッドシャワー(Modifier): Additional Effect: 50% chance…
- 16007 扇の舞い【序】(Modifier): Additional Effect: 50% chance…
- 16007 扇の舞い【序】(Requirement): Can only be executed….
- 16008 扇の舞い【破】(Modifier): Additional Effect: 50% chance…
- 16008 扇の舞い【破】(Requirement): Can only be executed….
- 16009 扇の舞い【急】(Requirement): Can only be executed….
- 16013 フラリッシュ(StatusEffect): Grants you the effects….
- 25791 扇の舞い【終】(Requirement): Can only be executed….

## 解釈できない行

| ID | 名称 | 理由 | 原文(英語) |
|---:|---|---|---|
| 83 | ライフサージ | UnrecognizedPotencyText | Additional Effect: Absorbs a… |
| 156 | コラプス | Probabilistic | Additional Effect: 20% chance potency will double |
| 167 | エナジードレイン | UnrecognizedPotencyText | Additional Effect: Absorbs a… |
| 1584 | 浄化 | UnrecognizedPotencyText | Cure potency is doubled…. |
| 2255 | 旋風刃 | AdditiveBonus | Potencies are increased by…. |
| 2864 | オートタレット・ルーク | PetOrDeployable | Deploys a single-target battle…. |
| 2864 | オートタレット・ルーク | PerStackFormula | Potency increases as Battery…. |
| 2878 | ワイルドファイア | UnrecognizedPotencyText | Deals damage when time…. |
| 2878 | ワイルドファイア | PerStackFormula | Potency is increased by…. |
| 7415 | オーバードライブ・ルーク | PerStackFormula | Potency increases as Battery…. |
| 7416 | オーバーロード・ルーク | PerStackFormula | Potency increases as Battery…. |
| 16476 | 六合星導脚 | PerStackFormula | Delivers an attack with…. |
| 16493 | 分身の術 | UnrecognizedPotencyText | Grants 5 stacks of…. |
| 16502 | オーバードライブ・クイーン | PerStackFormula | Potency increases as Battery…. |
| 16503 | クイーン・パイルバンカー | PerStackFormula | Potency increases as Battery…. |
| 16504 | クイーン・アームパンチ | PerStackFormula | Potency increases as Battery…. |
| 16559 | ニュートラルセクト | UnrecognizedPotencyText | Additional Effect: When casting… |
| 17206 | クイーン・ローラーダッシュ | PerStackFormula | Potency increases as Battery…. |
| 24305 | ハイマ | PerStackFormula | Cure Potency: 150 per… |
| 24311 | パンハイマ | PerStackFormula | Cure Potency: 100 per… |
| 25787 | クイーン・コレダー | PerStackFormula | Potency increases as Battery…. |
| 25862 | リタージー・オブ・ベル | PerStackFormula | Cure Potency: 200 for… |
| 25874 | マクロコスモス | AccumulatedAmount | Restores HP equal to…. |
| 25875 | ミクロコスモス | AccumulatedAmount | Triggers the healing effect…. |
| 28509 | リタージー・オブ・ベル | PerStackFormula | Cure Potency: 200 for… |
| 34576 | 断罪の飛翔 | UnrecognizedPotencyText | Execution at 3 stacks…. |
| 34610 | 参の牙【側撃】 | AdditiveBonus | Potencies are increased by…. |
| 34611 | 参の牙【側裂】 | AdditiveBonus | Potencies are increased by…. |
| 34612 | 参の牙【背撃】 | AdditiveBonus | Potencies are increased by…. |
| 34613 | 参の牙【背裂】 | AdditiveBonus | Potencies are increased by…. |
| 34618 | 参の大牙【乱撃】 | AdditiveBonus | Potencies are increased by…. |
| 34619 | 参の大牙【乱裂】 | AdditiveBonus | Potencies are increased by…. |
| 44881 | 壱の呼び笛 | UnknownMacro | gnum110 |
| 44892 | 弐の呼び笛 | UnknownMacro | gnum111 |
| 44894 | 参の呼び笛 | UnknownMacro | gnum112 |

## 日英の数値の照合

日本語の説明文は計算に使っていない。威力・回復力・残存割合の数値の集合を比べた。

- レベル100で一致: 1062 件、不一致: 25 件
- 構造化済み・記載なしのアクションを、全ジョブ・習得レベル以上の全レベルで照合した結果の不一致: 0 件

- 1584 浄化(Partial): 回復力: ja=[2,2000] en=[2000]
- 2255 旋風刃(Partial): 威力: ja=[100,220,280,400,460] en=[220,280,400,460]
- 2864 オートタレット・ルーク(Unsupported): 威力: ja=[35,70] en=[]
- 2878 ワイルドファイア(Unsupported): 威力: ja=[240] en=[]
- 7415 オーバードライブ・ルーク(Partial): 威力: ja=[160,320] en=[160]
- 7416 オーバーロード・ルーク(Partial): 威力: ja=[160,320] en=[160]
- 16476 六合星導脚(Partial): 威力: ja=[80,780] en=[780]
- 16502 オーバードライブ・クイーン(Partial): 威力: ja=[340,680] en=[340]
- 16503 クイーン・パイルバンカー(Partial): 威力: ja=[340,680] en=[340]
- 16504 クイーン・アームパンチ(Partial): 威力: ja=[120,240] en=[120]
- 17206 クイーン・ローラーダッシュ(Partial): 威力: ja=[240,480] en=[240]
- 24305 ハイマ(Partial): 回復力: ja=[150,300] en=[300]
- 24311 パンハイマ(Partial): 回復力: ja=[100,200] en=[200]
- 25787 クイーン・コレダー(Partial): 威力: ja=[390,780] en=[390]
- 25862 リタージー・オブ・ベル(Partial): 回復力: ja=[200,400] en=[400]
- 25874 マクロコスモス(Partial): 回復力: ja=[200] en=[]
- 25875 ミクロコスモス(Unsupported): 回復力: ja=[200] en=[]
- 28509 リタージー・オブ・ベル(Partial): 回復力: ja=[200,400] en=[400]
- 34576 断罪の飛翔(Partial): 威力: ja=[300,400] en=[300]
- 34610 参の牙【側撃】(Partial): 威力: ja=[100,340,400] en=[340,400]
- 34611 参の牙【側裂】(Partial): 威力: ja=[100,340,400] en=[340,400]
- 34612 参の牙【背撃】(Partial): 威力: ja=[100,340,400] en=[340,400]
- 34613 参の牙【背裂】(Partial): 威力: ja=[100,340,400] en=[340,400]
- 34618 参の大牙【乱撃】(Partial): 威力: ja=[40,180] en=[180]
- 34619 参の大牙【乱裂】(Partial): 威力: ja=[40,180] en=[180]

## 比較ルールの結果(レベルごと)

ジョブクエスト等は、すべて達成済みとして計算した。結果が変わるレベルだけを載せる。全ジョブの単体・範囲の比較は [comparison_summary](comparison_summary_2026.11.25.md) に分けた。

### whm-glare-holy

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜44 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ホーリガ |
| 45〜53 | ホーリー 140 | ストンラ 190 | 140 対 190 | 280 対 190 | 420 対 190 | なし | 2 | Comparable |
| 54〜63 | ホーリー 140 | ストンガ 220 | 140 対 220 | 280 対 220 | 420 対 220 | なし | 2 | Comparable |
| 64〜71 | ホーリー 140 | ストンジャ 260 | 140 対 260 | 280 対 260 | 420 対 260 | なし | 2 | Comparable |
| 72〜81 | ホーリー 140 | グレア 290 | 140 対 290 | 280 対 290 | 420 対 290 | なし | 3 | Comparable |
| 82〜93 | ホーリガ 150 | グレアガ 310 | 150 対 310 | 300 対 310 | 450 対 310 | なし | 3 | Comparable |
| 94〜100 | ホーリガ 150 | グレアガ 350 | 150 対 350 | 300 対 350 | 450 対 350 | なし | 3 | Comparable |

### whm-solace-rapture

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜51 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ソラス、NotLearnedAtLevel ハート・オブ・ラプチャー |
| 52〜75 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ラプチャー |
| 76〜84 | ハート・オブ・ラプチャー 300 | ハート・オブ・ソラス 700 | 300 対 700 | 600 対 700 | 900 対 700 | なし | 3 | Comparable |
| 85〜100 | ハート・オブ・ラプチャー 400 | ハート・オブ・ソラス 800 | 400 対 800 | 800 対 800 | 1200 対 800 | 2 | 3 | Comparable |

### whm-glare-misery

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜73 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ミゼリ |
| 74〜81 | ハート・オブ・ミゼリ 1240 | グレア 290 | 1240 対 290 | 1860 対 290 | 2480 対 290 | なし | 1 | Comparable |
| 82〜93 | ハート・オブ・ミゼリ 1240 | グレアガ 310 | 1240 対 310 | 1860 対 310 | 2480 対 310 | なし | 1 | Comparable |
| 94〜100 | ハート・オブ・ミゼリ 1400 | グレアガ 350 | 1400 対 350 | 2100 対 350 | 2800 対 350 | なし | 1 | Comparable |

### whm-glare-lily-cycle

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜51 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ソラス、NotLearnedAtLevel ハート・オブ・ミゼリ |
| 52〜73 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ミゼリ |
| 74〜81 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1240 | グレア 290×4回 | 1240 対 1160 | 1860 対 1160 | 2480 対 1160 | なし | 1 | Comparable |
| 82〜93 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1240 | グレアガ 310×4回 | 1240 対 1240 | 1860 対 1240 | 2480 対 1240 | 1 | 2 | Comparable |
| 94〜100 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1400 | グレアガ 350×4回 | 1400 対 1400 | 2100 対 1400 | 2800 対 1400 | 1 | 2 | Comparable |

### whm-misery-holy

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜44 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ミゼリ、NotLearnedAtLevel ホーリガ |
| 45〜73 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ミゼリ |
| 74〜81 | ホーリー 140 | ハート・オブ・ミゼリ 1240 | 140 対 1240 | 280 対 1860 | 420 対 2480 | なし | なし | Comparable |
| 82〜93 | ホーリガ 150 | ハート・オブ・ミゼリ 1240 | 150 対 1240 | 300 対 1860 | 450 対 2480 | なし | なし | Comparable |
| 94〜100 | ホーリガ 150 | ハート・オブ・ミゼリ 1400 | 150 対 1400 | 300 対 2100 | 450 対 2800 | なし | なし | Comparable |

### whm-lily-cycle-holy

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜44 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ソラス、NotLearnedAtLevel ハート・オブ・ミゼリ、NotLearnedAtLevel ホーリガ |
| 45〜51 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ソラス、NotLearnedAtLevel ハート・オブ・ミゼリ |
| 52〜73 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel ハート・オブ・ミゼリ |
| 74〜81 | ホーリー 140×4回 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1240 | 560 対 1240 | 1120 対 1860 | 1680 対 2480 | なし | なし | Comparable |
| 82〜93 | ホーリガ 150×4回 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1240 | 600 対 1240 | 1200 対 1860 | 1800 対 2480 | なし | なし | Comparable |
| 94〜100 | ホーリガ 150×4回 | ハート・オブ・ソラス 0×3回 + ハート・オブ・ミゼリ 1400 | 600 対 1400 | 1200 対 2100 | 1800 対 2800 | なし | なし | Comparable |

### whm-glare4-holy

| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |
|---|---|---|---|---|---|---|---|---|
| 1〜44 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel グレアジャ、NotLearnedAtLevel ホーリガ |
| 45〜91 | - | - | - | - | - | - | - | Indeterminate: NotLearnedAtLevel グレアジャ |
| 92〜100 | ホーリガ 150 | グレアジャ 640 | 150 対 640 | 300 対 1024 | 450 対 1408 | なし | なし | Comparable |

## 問題

0 件。
