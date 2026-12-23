# 範囲分類の集計(2026.11.25.0000.0000)

`tools/ActionAreaReport` が生成する。手で編集しない。有効レベル100で解決した結果。

## 全体

| 区分 | 登録可能 | 変化先など | 合計 |
|---|---:|---:|---:|
| 対象アクション | 825 | 262 | 1087 |
| 分類済み(Classified) | 785 | 253 | 1038 |
| 寸法の一部が不明(MissingDimension) | 36 | 8 | 44 |
| 特殊(Special) | 4 | 1 | 5 |
| 未分類(Unclassified) | 0 | 0 | 0 |
| うち補正を適用 | 35 | 13 | 48 |
| うち複数の範囲を持つ | 6 | 5 | 11 |
| 補正なしでは未分類 | 5 | 2 | 7 |

除外: ClassJobCategory が 0 の旧データ 228 件。PvP、採集・製作、特殊コンテンツ専用、リミットブレイクも含まない。

## 形状と発生位置(主効果)

| 形状 | 発生位置 | 件数 |
|---|---|---:|
| SingleTarget | Self | 196 |
| SingleTarget | Target | 428 |
| Circle | Self | 180 |
| Circle | Target | 171 |
| Circle | SelfPlaced | 6 |
| Circle | Ground | 7 |
| Circle | PetOrObject | 10 |
| Rectangle | SelfTowardTarget | 38 |
| Rectangle | SelfFront | 2 |
| Cone | SelfTowardTarget | 21 |
| Cone | SelfFront | 20 |
| Cone | SelfBack | 1 |
| Cone | PetOrObject | 1 |
| Donut | Self | 1 |
| Special | Ground | 5 |

## ジョブ別

ロールアクションなど複数のジョブで使うものは、それぞれのジョブに数える。

| ID | ジョブ | 対象 | 分類済み | 寸法不明 | 特殊 | 未分類 | 補正適用 |
|---:|---|---:|---:|---:|---:|---:|---:|
| 1 | 剣術士 | 18 | 18 | 0 | 0 | 0 | 0 |
| 2 | 格闘士 | 16 | 16 | 0 | 0 | 0 | 0 |
| 3 | 斧術士 | 19 | 19 | 0 | 0 | 0 | 0 |
| 4 | 槍術士 | 14 | 14 | 0 | 0 | 0 | 0 |
| 5 | 弓術士 | 16 | 15 | 1 | 0 | 0 | 0 |
| 6 | 幻術士 | 15 | 15 | 0 | 0 | 0 | 0 |
| 7 | 呪術士 | 16 | 16 | 0 | 0 | 0 | 0 |
| 19 | ナイト | 46 | 45 | 1 | 0 | 0 | 1 |
| 20 | モンク | 47 | 47 | 0 | 0 | 0 | 0 |
| 21 | 戦士 | 40 | 40 | 0 | 0 | 0 | 0 |
| 22 | 竜騎士 | 39 | 39 | 0 | 0 | 0 | 0 |
| 23 | 吟遊詩人 | 40 | 38 | 2 | 0 | 0 | 3 |
| 24 | 白魔道士 | 44 | 44 | 0 | 0 | 0 | 3 |
| 25 | 黒魔道士 | 39 | 38 | 0 | 1 | 0 | 1 |
| 26 | 巴術士 | 30 | 30 | 0 | 0 | 0 | 0 |
| 27 | 召喚士 | 85 | 84 | 1 | 0 | 0 | 9 |
| 28 | 学者 | 58 | 58 | 0 | 0 | 0 | 5 |
| 29 | 双剣士 | 15 | 15 | 0 | 0 | 0 | 0 |
| 30 | 忍者 | 61 | 59 | 1 | 1 | 0 | 5 |
| 31 | 機工士 | 45 | 40 | 5 | 0 | 0 | 1 |
| 32 | 暗黒騎士 | 42 | 42 | 0 | 0 | 0 | 2 |
| 33 | 占星術師 | 55 | 55 | 0 | 0 | 0 | 2 |
| 34 | 侍 | 45 | 41 | 4 | 0 | 0 | 0 |
| 35 | 赤魔道士 | 51 | 47 | 4 | 0 | 0 | 0 |
| 36 | 青魔道士 | 136 | 115 | 20 | 1 | 0 | 3 |
| 37 | ガンブレイカー | 45 | 45 | 0 | 0 | 0 | 0 |
| 38 | 踊り子 | 47 | 46 | 1 | 0 | 0 | 7 |
| 39 | リーパー | 44 | 38 | 5 | 1 | 0 | 2 |
| 40 | 賢者 | 47 | 47 | 0 | 0 | 0 | 1 |
| 41 | ヴァイパー | 51 | 51 | 0 | 0 | 0 | 0 |
| 42 | ピクトマンサー | 48 | 48 | 0 | 0 | 0 | 1 |
| 43 | 魔獣使い | 43 | 42 | 0 | 1 | 0 | 2 |

## 分類済み以外のアクション

| ID | 名称 | 区分 | 形状 / 発生位置 | 不明な項目 |
|---:|---|---|---|---|
| 106 | クイックノック | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 2262 | 縮地 | Special | Special / Ground |  |
| 2870 | スプレッドショット | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 7385 | パッセージ・オブ・アームズ | MissingDimension | Cone / SelfBack | ConeAngle |
| 7418 | フレイムスロアー | MissingDimension | Cone / SelfFront | ConeAngle |
| 7419 | ラインズステップ | Special | Special / Ground |  |
| 7483 | 風雅 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 7513 | ムーリネ | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 7530 | エンムーリネ・アン | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 11383 | 鼻息 | MissingDimension | Cone / SelfFront | ConeAngle |
| 11388 | 臭い息 | MissingDimension | Cone / SelfFront | ConeAngle |
| 11390 | アクアブレス | MissingDimension | Cone / SelfFront | ConeAngle |
| 11399 | 怪視線 | MissingDimension | Cone / SelfFront | ConeAngle |
| 11401 | ルーム | Special | Special / Ground |  |
| 11402 | 火炎放射 | MissingDimension | Cone / SelfFront | ConeAngle |
| 11403 | 猫だまし | MissingDimension | Cone / SelfFront | ConeAngle |
| 11414 | レベル5石化 | MissingDimension | Cone / SelfFront | ConeAngle |
| 11422 | インクジェット | MissingDimension | Cone / SelfFront | ConeAngle |
| 11428 | マウンテンバスター | MissingDimension | Cone / SelfFront | ConeAngle |
| 11430 | 氷雪乱舞 | MissingDimension | Cone / SelfFront | ConeAngle |
| 16497 | オートボウガン | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 16499 | バイオブラスト | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 18296 | プロティアンウェイブ | MissingDimension | Cone / SelfFront | ConeAngle |
| 18297 | 猛吹雪 | MissingDimension | Cone / SelfFront | ConeAngle |
| 18299 | カルトシュトラール | MissingDimension | Cone / SelfFront | ConeAngle |
| 18323 | 徹甲散弾 | MissingDimension | Cone / SelfFront | ConeAngle |
| 23288 | 鬼宿脚 | MissingDimension | Cone / SelfFront | ConeAngle |
| 23289 | 鬼宿脚 | MissingDimension | Cone / SelfFront | ConeAngle |
| 24384 | ギロティン | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 24392 | シーフスウェーズ | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 24397 | グリムリーパー | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 24400 | レムールサイズ | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 24403 | リターン | Special | Special / Ground |  |
| 25781 | 奥義波切 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 25782 | 返し波切 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 25783 | ラドンバイト | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 25786 | スキャッターガン | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 25791 | 扇の舞い【終】 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 25805 | サモン・イフリート | MissingDimension | Cone / PetOrObject | ConeAngle |
| 34567 | マジカルブレス | MissingDimension | Cone / SelfFront | ConeAngle |
| 34571 | ルビーダイナモ | MissingDimension | Cone / SelfFront | ConeAngle |
| 34572 | 魔のルーン | MissingDimension | Cone / SelfFront | ConeAngle |
| 34581 | アポカリュプシス | MissingDimension | Rectangle / SelfFront | Width |
| 36957 | 毒盛の術 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 36964 | 残心 | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 36972 | エクスギロティン | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 37002 | エンムーリネ・ドゥ | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 37003 | エンムーリネ・トロワ | MissingDimension | Cone / SelfTowardTarget | ConeAngle |
| 44898 | クラウドスキム | Special | Special / Ground |  |

## 説明文との照合

説明文の定型文言から読み取れる形状・発生位置と、主効果の分類が一致: 432 件。要確認: 29 件。

- 96 ドラゴンダイブ: Circle/Target を裏付ける定型の文言がない
- 803 光の囁き: Circle/Self を裏付ける定型の文言がない
- 805 フェイイルミネーション: Circle/Self を裏付ける定型の文言がない
- 7520 エンボルデン: Circle/Self を裏付ける定型の文言がない
- 8324 ステラデトネーション: Circle/PetOrObject を裏付ける定型の文言がない
- 11420 雷電の咆哮: 説明文=Circle/Self 分類=Donut/Self
- 16014 インプロビゼーション: Circle/Self を裏付ける定型の文言がない
- 16480 スターダイバー: Circle/Target を裏付ける定型の文言がない
- 16517 不死鳥の翼: Circle/Self を裏付ける定型の文言がない
- 16536 テンパランス: 説明文=Circle/Self 分類=SingleTarget/Self
- 16537 光の囁き: Circle/PetOrObject を裏付ける定型の文言がない
- 16538 フェイイルミネーション: Circle/PetOrObject を裏付ける定型の文言がない
- 16543 フェイブレッシング: Circle/PetOrObject を裏付ける定型の文言がない
- 16544 フェイブレッシング: Circle/Self を裏付ける定型の文言がない
- 16546 コンソレイション: Circle/PetOrObject を裏付ける定型の文言がない
- 16547 コンソレイション: Circle/Self を裏付ける定型の文言がない
- 16550 光輝の囁き: Circle/Self を裏付ける定型の文言がない
- 16551 セラフィックイルミネーション: Circle/Self を裏付ける定型の文言がない
- 18325 ジャスティスキック: Circle/Target を裏付ける定型の文言がない
- 23273 玄結界: 説明文=Circle/Self 分類=SingleTarget/Self
- 24404 アルケインクレスト: 説明文=Circle/Self 分類=SingleTarget/Self
- 25755 ソルト・アンド・ダーク: Circle/PetOrObject を裏付ける定型の文言がない
- 25776 幻影野槌: Circle/PetOrObject を裏付ける定型の文言がない
- 25805 サモン・イフリート: Cone/PetOrObject を裏付ける定型の文言がない
- 25806 サモン・タイタン: 説明文=Circle/Self 分類=Circle/PetOrObject
- 25875 ミクロコスモス: Circle/Self を裏付ける定型の文言がない
- 25884 ジェムブリリアンス: Circle/Target を裏付ける定型の文言がない
- 34571 ルビーダイナモ: Cone/SelfFront を裏付ける定型の文言がない
- 34675 イマジンスカイ: 説明文=Circle/Self 分類=Circle/SelfPlaced

## 補正データの検査

補正データ 50 アクション。問題: 0 件。
