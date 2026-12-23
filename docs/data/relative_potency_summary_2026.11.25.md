# 通常の範囲攻撃を1.00とした相対威力の集計(2026.11.25.0000.0000)

`tools/ActionPotencyReport` が生成する。手で編集しない。同じ対象数で、範囲はすべての敵に命中する場合。
ゲームから読む現在のリキャストは使わない(シートの値と説明文から求めた場合)。バフ、ゲージ、使用頻度、リソースは含めない。
倍率は小数第2位で四捨五入。対象数で変わるものは 1体/3体/5体 と、対象が多いときに近づく値。
基準がコンボのときは、1周の合計威力(減衰と複数回攻撃を含む)を GCD 数で割った平均を 1.00 とする。

## 一覧

| ジョブ | Lv100の基準 | 1GCDの威力 | 比べる技 | 対象外 |
|---|---|---|---|---|
| ナイト | トータルエクリプス → プロミネンス | 170 | 9系列 | — |
| モンク | 壊神脚 → 四面脚 → 地烈斬 | 136.67 | 6系列 | — |
| 戦士 | オーバーパワー → ミスリルテンペスト | 125 | 6系列 | — |
| 竜騎士 | 竜眼蒼穹 → ソニックスラスト → クルザントーメント | 133.33 | 7系列 | — |
| 吟遊詩人 | ラドンバイト | 140 | 7系列 | — |
| 白魔道士 | ホーリガ | 150 | 3系列 | — |
| 黒魔道士(Astral Fire) | ハイファイラ | 100 | 5系列 | — |
| 黒魔道士(Umbral Ice) | フリーズ | 120 | 4系列 | — |
| 召喚士 | トライディザスター | 120 | 28系列 | — |
| 学者 | 裂陣法 | 180 | 1系列 | — |
| 忍者 | 血花五月雨 → 八卦無刃殺 | 110 | 13系列 | 1件 |
| 機工士 | スキャッターガン | 130 | 8系列 | — |
| 暗黒騎士 | アンリーシュ → ストルワートソウル | 140 | 9系列 | — |
| 占星術師 | グラビラ | 140 | 5系列 | — |
| 侍 | 風光 → 満月 → 風光 → 桜花 | 110 | 10系列 | — |
| 赤魔道士 | ヴァルサンダラ → インパクト → ヴァルエアロラ → インパクト | 175 | 12系列 | — |
| ガンブレイカー | デーモンスライス → デーモンスローター | 130 | 7系列 | — |
| 踊り子 | ウィンドミル → ブレードシャワー | 140 | 13系列 | 6件 |
| リーパー | スピニングサイズ → ナイトメアサイズ | 160 | 13系列 | — |
| 賢者 | ディスクラシアII | 170 | 5系列 | — |
| ヴァイパー | 壱の大牙【咬創】 → 弐の大牙【猛襲】 → 参の大牙【乱撃】 → 壱の大牙【穿裂】 → 弐の大牙【疾速】 → 参の大牙【乱裂】 | 180 | 19系列 | — |
| ピクトマンサー | レッドファイラ → グリーンエアロラ → ブルーウォタラ | 200 | 16系列 | — |

## 対象外と理由

| ジョブ | 技 | 理由 |
|---|---|---|
| 忍者 | 幻影野槌(25776) | 土遁の術の効果中に、別の技を使うと自動的に発生する追加攻撃。単独では使えないので、1回の使用としては比べない(基本コンボのゲージを含めた比較で扱う) |
| 踊り子 | シングル・スタンダードフィニッシュ(16191)、ダブル・スタンダードフィニッシュ(16192)、シングル・テクニカルフィニッシュ(16193)、ダブル・テクニカルフィニッシュ(16194)、トリプル・テクニカルフィニッシュ(16195)、クワッド・テクニカルフィニッシュ(16196) | スタンダードフィニッシュ(16003)とテクニカルフィニッシュ(16004)の、ステップの成功回数ごとの内部の技。説明文は元の技と同じで、そちらに回数ごとの値を表示する |

## 自身ではなく、ペットや設置物が攻撃する技

倍率は説明文の威力の比で、能力値の計算の違い(補正)は反映していない。補正の概算は、使えるレベルの資料があるときだけ、資料ごとに表示する。平均しない。

| ID | ジョブ | 技 | 補正の概算 | 根拠 |
|---|---|---|---|---|
| earthlyStar | 占星術師 | アーサリースター、ステラデトネーション | 不明 | 実際の攻撃は、内部の技ステラバースト(7440)とステラエクスプロージョン(7441)。現行(7.x)の補正の値は見つからない。AkhMorning(5.x)は能力値の係数100と隠れ補正1.04、Salted(5.3)は表示の威力とほぼ同じとするが、古いので使わない。The Balance(7.4)は補正に触れていない |
| ninjaShadow | 忍者 | 残影鎌鼬 | ×0.93(Lv100〜、パッチ7.4): The Balance Ninja Skills Overview: ペットのダメージなので、記載より約7%低い。算出の条件は書かれていない https://www.thebalanceffxiv.com/jobs/melee/ninja/skills-overview/<br>×0.9(Lv100〜、パッチ記載なし(2026-10-14 編集)): Consolegameswiki Phantom Kamaitachi(2026-10-14 編集): ペット扱いで約90%、約630。値の根拠は書かれていない https://ffxiv.consolegameswiki.com/wiki/Phantom_Kamaitachi | 実際の攻撃は、分身が実行する内部の技(25775)。2つの資料の値は一致しない。公開の一般式(主能力値の係数100、パーティボーナスなし)での試算は、ソロ約0.97、パーティボーナス5%で約0.92〜0.93(推論。未実測) |
| livingShadow | 暗黒騎士 | 影身具現 | ×1.05(Lv100〜、パッチ7.05): The Balance Dark Knight Advanced Guide(7.5): 7.05 の装備(GCD 2.50)の例で、威力620の攻撃が自身(暗黒中)約37069、英雄の影身約38958。比は装備で変わり、単純な規則はないとする https://www.thebalanceffxiv.com/jobs/tanks/dark-knight/advanced-guide/<br>×0.9(Lv100〜、パッチ記載なし(2026-12-11 編集)): Consolegameswiki Living Shadow(2026-12-11 編集): ペット扱いで約90%。値の根拠と、比べた自身の暗黒の有無は書かれていない https://ffxiv.consolegameswiki.com/wiki/Living_Shadow | The Balance は計算式を示し、タンクより大きい主能力値の係数(237、タンクは190)を使うので自身より強いとする。wiki は弱いとする。The Balance の値は暗黒中の自身との比で、wiki は条件の記載がないので、同じ条件の値として比べない。どちらも採用しない |
| summonerPet | 召喚士 | サモン・イフリート、サモン・イフリートII、サモン・タイタン、サモン・タイタンII、サモン・ガルーダ、サモン・ガルーダII、エンキンドル・バハムート、エンキンドル・フェニックス、エンキンドル・ソルバハムート、アク・モーン、リヴァレーション、エクソダス | 不明 | The Balance Basic Guide(7.55)は、回復の技(不死鳥の翼)の説明の中で、ペットは自身より少し弱いと書くが、値はない。AkhMorning FAQ(6.x)は0.8〜0.9で調査中、公式フォーラムの報告(2022-01、6.0x)は約20%低い、AkhMorning(5.x)は隠れ補正0.8。どれも古いので使わない |

範囲ダメージのある技 285件を分類した。どこにも入っていない技は0件。

## pld-area(ナイト)

- 基準: コンボ pld-basic(範囲の手順の技: トータルエクリプス、プロミネンス)
  - Lv6〜39 トータルエクリプス: 120
  - Lv40〜100 トータルエクリプス → プロミネンス: 1周 340 ÷ 2GCD = 170
- 根拠: トータルエクリプス → プロミネンス(Lv40)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 50〜100 | サークル・オブ・ドゥーム | 2GCDの平均(170) | OffGcd | GCD外 | ImpactOnly<br>FullDuration | 0.82<br>1.71 | DamageOverTimeNotActionTime, TicksAssumed |
| 72〜100 | ホーリーサークル | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>divineMight<br>requiescat | 0.59<br>1.47<br>2.06 |  |
| 80〜93 | コンフィテオル | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 2.47、3体 1.48、5体 1.28、多数 0.99<br>1体 5.41、3体 3.25、5体 2.81、多数 2.16 |  |
| 94〜100 | コンフィテオル | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 2.94、3体 1.76、5体 1.53、多数 1.18<br>1体 5.88、3体 3.53、5体 3.06、多数 2.35 |  |
| 86〜100 | エクスピアシオン | 2GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 2.65、3体 1.59、5体 1.38、多数 1.06 |  |
| 90〜93 | ブレード・オブ・フェイス(コンフィテオルの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 1.29、3体 0.78、5体 0.67、多数 0.52<br>1体 4.24、3体 2.54、5体 2.20、多数 1.69 |  |
| 94〜100 | ブレード・オブ・フェイス(コンフィテオルの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 1.53、3体 0.92、5体 0.80、多数 0.61<br>1体 4.47、3体 2.68、5体 2.32、多数 1.79 |  |
| 90〜93 | ブレード・オブ・トゥルース(ブレード・オブ・フェイスの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 1.88、3体 1.13、5体 0.98、多数 0.75<br>1体 4.82、3体 2.89、5体 2.51、多数 1.93 |  |
| 94〜100 | ブレード・オブ・トゥルース(ブレード・オブ・フェイスの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 2.24、3体 1.34、5体 1.16、多数 0.89<br>1体 5.18、3体 3.11、5体 2.69、多数 2.07 |  |
| 90〜93 | ブレード・オブ・ヴァラー(ブレード・オブ・トゥルースの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 2.47、3体 1.48、5体 1.28、多数 0.99<br>1体 5.41、3体 3.25、5体 2.81、多数 2.16 |  |
| 94〜100 | ブレード・オブ・ヴァラー(ブレード・オブ・トゥルースの後) | 2GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct<br>requiescat | 1体 2.94、3体 1.76、5体 1.53、多数 1.18<br>1体 5.88、3体 3.53、5体 3.06、多数 2.35 |  |
| 96〜100 | インペラトル | 2GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 3.41、3体 2.05、5体 1.77、多数 1.36 |  |
| 100〜100 | ブレード・オブ・オナー | 2GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 5.88、3体 3.53、5体 3.06、多数 2.35 |  |

## war-area(戦士)

- 基準: コンボ war-basic(範囲の手順の技: オーバーパワー、ミスリルテンペスト)
  - Lv10〜39 オーバーパワー: 110
  - Lv40〜100 オーバーパワー → ミスリルテンペスト: 1周 250 ÷ 2GCD = 125
- 根拠: オーバーパワー → ミスリルテンペスト(Lv40)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 45〜59 | スチールサイクロン | 2GCDの平均(125) | SameGcd | 1GCD(Sheet) | Direct | 1.28 |  |
| 60〜100 | デシメート | 2GCDの平均(125) | SameGcd | 1GCD(Sheet) | Direct | 1.44 |  |
| 72〜100 | カオティックサイクロン | 2GCDの平均(125) | SameGcd | 1GCD(Sheet) | Direct | 1.60 | GuaranteedCritical |
| 86〜100 | オロジェネシス | 2GCDの平均(125) | OffGcd | GCD外 | Direct | 1.20 |  |
| 90〜100 | プライマルレンド | 2GCDの平均(125) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.76、3体 3.84、5体 3.46、多数 2.88 | GuaranteedCritical |
| 96〜100 | 原初の激震 | 2GCDの平均(125) | OffGcd | GCD外 | Direct | 1体 5.60、3体 3.73、5体 3.36、多数 2.80 |  |
| 100〜100 | ルイネーター | 2GCDの平均(125) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.40、3体 4.27、5体 3.84、多数 3.20 | GuaranteedCritical |

## drk-area(暗黒騎士)

- 基準: コンボ drk-basic(範囲の手順の技: アンリーシュ、ストルワートソウル)
  - Lv6〜39 アンリーシュ: 120
  - Lv40〜93 アンリーシュ → ストルワートソウル: 1周 260 ÷ 2GCD = 130
  - Lv94〜100 アンリーシュ → ストルワートソウル: 1周 280 ÷ 2GCD = 140
- 根拠: アンリーシュ → ストルワートソウル(Lv40)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 52〜93 | ソルトアース | 2GCDの平均(130) | OffGcd | GCD外 | FullDuration | 2.31 | DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 94〜100 | ソルトアース | 2GCDの平均(140) | OffGcd | GCD外 | FullDuration | 2.14 | DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 56〜93 | アビサルドレイン | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1.85 |  |
| 94〜100 | アビサルドレイン | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1.71 |  |
| 64〜93 | クワイタス | 2GCDの平均(130) | SameGcd | 1GCD(Sheet) | Direct | 1.54 |  |
| 94〜100 | クワイタス | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1.71 |  |
| 30〜39 | 暗黒の波動 | アンリーシュ | OffGcd | GCD外 | Direct | 0.83 |  |
| 40〜73 | 暗黒の波動 | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 0.77 |  |
| 74〜93 | 漆黒の波動 | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1.23 |  |
| 94〜100 | 漆黒の波動 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1.14 |  |
| 86〜93 | ソルト・アンド・ダーク | 2GCDの平均(130) | OffGcd | GCD外 | active(ソルトアース) | 1体 3.85、3体 3.21、5体 3.08、多数 2.88 |  |
| 94〜100 | ソルト・アンド・ダーク | 2GCDの平均(140) | OffGcd | GCD外 | active(ソルトアース) | 1体 3.57、3体 2.98、5体 2.86、多数 2.68 |  |
| 90〜93 | シャドウブリンガー | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1体 4.62、3体 3.85、5体 3.69、多数 3.46 |  |
| 94〜100 | シャドウブリンガー | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1体 4.29、3体 3.57、5体 3.43、多数 3.21 |  |
| 96〜100 | インペイルメント | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 2.14 |  |
| 100〜100 | ディセスティーム | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.14、3体 5.95、5体 5.71、多数 5.36 |  |
| 80〜87 | 影身具現 | 2GCDの平均(130) | OffGcd | GCD外<br>内訳: アビサルドレイン 340+340(n−1) → 漆黒の波動 340+340(n−1) → 漆黒の剣 340(単体) → ブラッドスピラー 340(単体) → カーヴ・アンド・スピット 340(単体) = 1700+680(n−1) | FullSequence | 1体 13.08、3体 7.85、5体 6.80、多数 5.23 | SequencePublicSource, PetDurationNotActionTime, PetModifierNotApplied, DamageBonusNotShared |
| 88〜89 | 影身具現 | 2GCDの平均(130) | OffGcd | GCD外<br>内訳: アビサルドレイン 420+420(n−1) → 漆黒の波動 420+420(n−1) → 漆黒の剣 420(単体) → ブラッドスピラー 420(単体) → カーヴ・アンド・スピット 420(単体) = 2100+840(n−1) | FullSequence | 1体 16.15、3体 9.69、5体 8.40、多数 6.46 | SequencePublicSource, PetDurationNotActionTime, PetModifierNotApplied, DamageBonusNotShared |
| 90〜93 | 影身具現 | 2GCDの平均(130) | OffGcd | GCD外<br>内訳: アビサルドレイン 420+420(n−1) → シャドウブリンガー 570+427.5(n−1) → 漆黒の剣 420(単体) → ブラッドスピラー 420(単体) → カーヴ・アンド・スピット 420(単体) = 2250+847.5(n−1) | FullSequence | 1体 17.31、3体 10.12、5体 8.68、多数 6.52 | SequencePublicSource, PetDurationNotActionTime, PetModifierNotApplied, DamageBonusNotShared |
| 94〜99 | 影身具現 | 2GCDの平均(140) | OffGcd | GCD外<br>内訳: アビサルドレイン 420+420(n−1) → シャドウブリンガー 570+427.5(n−1) → 漆黒の剣 420(単体) → ブラッドスピラー 420(単体) → カーヴ・アンド・スピット 420(単体) = 2250+847.5(n−1) | FullSequence | 1体 16.07、3体 9.39、5体 8.06、多数 6.05 | SequencePublicSource, PetDurationNotActionTime, PetModifierNotApplied, DamageBonusNotShared |
| 100〜100 | 影身具現 | 2GCDの平均(140) | OffGcd | GCD外<br>内訳: アビサルドレイン 420+420(n−1) → シャドウブリンガー 570+427.5(n−1) → 漆黒の剣 420(単体) → ブラッドスピラー 420(単体) → ディセスティーム 620+465(n−1) = 2450+1312.5(n−1) | FullSequence | 1体 17.50、3体 12.08、5体 11.00、多数 9.38 | SequencePublicSource, PetDurationNotActionTime, PetModifierNotApplied, PetEstimateNotAdopted, PetEstimateUnderDarkside, DamageBonusNotShared, GrantedAttackNotIncluded |

## gnb-area(ガンブレイカー)

- 基準: コンボ gnb-basic(範囲の手順の技: デーモンスライス、デーモンスローター)
  - Lv10〜39 デーモンスライス: 100
  - Lv40〜100 デーモンスライス → デーモンスローター: 1周 260 ÷ 2GCD = 130
- 根拠: デーモンスライス → デーモンスローター(Lv40)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 62〜100 | バウショック | 2GCDの平均(130) | OffGcd | GCD外 | ImpactOnly<br>FullDuration | 1.15<br>3.46 | DamageOverTimeNotActionTime, TicksAssumed |
| 72〜100 | フェイテッドサークル | 2GCDの平均(130) | SameGcd | 1GCD(Sheet) | Direct | 2.31 |  |
| 90〜100 | ダブルダウン | 2GCDの平均(130) | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 7.69、3体 6.92、5体 6.77、多数 6.54 | GcdAssumedSame |
| 96〜100 | フェイテッドブランド(フェイテッドサークルの後) | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 0.92 |  |
| 100〜100 | ライズ・オブ・ハート | 2GCDの平均(130) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.15、3体 3.69、5体 3.20、多数 2.46 |  |
| 100〜100 | ルーラー・オブ・ハート(ライズ・オブ・ハートの後) | 2GCDの平均(130) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.92、3体 4.15、5体 3.60、多数 2.77 |  |
| 100〜100 | エンド・オブ・ハート(ルーラー・オブ・ハートの後) | 2GCDの平均(130) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.69、3体 4.62、5体 4.00、多数 3.08 |  |

## whm-area(白魔道士)

- 基準: ホーリー → ホーリガ
  - Lv45〜81 ホーリー: 140
  - Lv82〜100 ホーリガ: 150
- 根拠: ホーリー(Lv45)とホーリガ(Lv82、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える白魔道士の基本の範囲魔法(消費は MP だけ)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 56〜81 | アサイズ | ホーリー | OffGcd | GCD外 | Direct | 2.86 |  |
| 82〜100 | アサイズ | ホーリガ | OffGcd | GCD外 | Direct | 2.67 |  |
| 74〜81 | ハート・オブ・ミゼリ | ホーリー | SameGcd | 1GCD(Sheet) | Direct | 1体 8.86、3体 5.90、5体 5.31、多数 4.43 |  |
| 82〜93 | ハート・オブ・ミゼリ | ホーリガ | SameGcd | 1GCD(Sheet) | Direct | 1体 8.27、3体 5.51、5体 4.96、多数 4.13 |  |
| 94〜100 | ハート・オブ・ミゼリ | ホーリガ | SameGcd | 1GCD(Sheet) | Direct | 1体 9.33、3体 6.22、5体 5.60、多数 4.67 |  |
| 92〜100 | グレアジャ | ホーリガ | SameGcd | 1GCD(Sheet) | Direct | 1体 4.27、3体 3.13、5体 2.90、多数 2.56 |  |

## sch-area(学者)

- 基準: 破陣法 → 裂陣法
  - Lv46〜53 破陣法: 150
  - Lv54〜81 破陣法: 165
  - Lv82〜100 裂陣法: 180
- 根拠: 破陣法(Lv46)と裂陣法(Lv82、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える学者の基本の範囲魔法(消費は MP だけ)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 92〜100 | 埋伏の毒 | 裂陣法 | OffGcd | GCD外 | FullDuration | 3.89 | DamageOverTimeNotActionTime, TicksAssumed |

## ast-area(占星術師)

- 基準: グラビデ → グラビラ
  - Lv45〜81 グラビデ: 120
  - Lv82〜93 グラビラ: 130
  - Lv94〜100 グラビラ: 140
- 根拠: グラビデ(Lv45)とグラビラ(Lv82、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える占星術師の基本の範囲魔法(消費は MP だけ)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 70〜81 | クラウンロード | グラビデ | OffGcd | GCD外 | Direct | 3.33 |  |
| 82〜93 | クラウンロード | グラビラ | OffGcd | GCD外 | Direct | 3.08 |  |
| 94〜100 | クラウンロード | グラビラ | OffGcd | GCD外 | Direct | 2.86 |  |
| 90〜93 | マクロコスモス | グラビラ | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 1.92、3体 1.41、5体 1.31、多数 1.15 | GcdAssumedSame |
| 94〜100 | マクロコスモス | グラビラ | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 1.93、3体 1.41、5体 1.31、多数 1.16 | GcdAssumedSame |
| 92〜93 | オラクル | グラビラ | OffGcd | GCD外 | Direct | 1体 6.62、3体 4.41、5体 3.97、多数 3.31 |  |
| 94〜100 | オラクル | グラビラ | OffGcd | GCD外 | Direct | 1体 6.14、3体 4.10、5体 3.69、多数 3.07 |  |
| 62〜81 | アーサリースター | グラビデ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.71<br>2.58 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |
| 82〜93 | アーサリースター | グラビラ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.58<br>2.38 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |
| 94〜100 | アーサリースター | グラビラ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.46<br>2.21 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |
| 62〜81 | ステラデトネーション | グラビデ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.71<br>2.58 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |
| 82〜93 | ステラデトネーション | グラビラ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.58<br>2.38 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |
| 94〜100 | ステラデトネーション | グラビラ | OffGcd | GCD外 | starEarly(ステラバースト)<br>starGrown(ステラエクスプロージョン) | 1.46<br>2.21 | WaitNotActionTime, DetonatedOnce, PlacedModifierNotApplied |

## sge-area(賢者)

- 基準: ディスクラシア → ディスクラシアII
  - Lv46〜81 ディスクラシア: 160
  - Lv82〜100 ディスクラシアII: 170
- 根拠: ディスクラシア(Lv46)とディスクラシアII(Lv82、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える賢者の基本の範囲魔法(消費は MP だけ)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 46〜53 | フレグマ | ディスクラシア | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 1.44、3体 1.15、5体 1.09、多数 1.01 | GcdAssumedSame |
| 54〜63 | フレグマ | ディスクラシア | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 2.06、3体 1.65、5体 1.57、多数 1.44 | GcdAssumedSame |
| 64〜71 | フレグマ | ディスクラシア | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 2.50、3体 2.00、5体 1.90、多数 1.75 | GcdAssumedSame |
| 72〜81 | フレグマII | ディスクラシア | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 3.06、3体 2.04、5体 1.84、多数 1.53 | GcdAssumedSame |
| 82〜100 | フレグマIII | ディスクラシアII | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 4.06、3体 2.71、5体 2.44、多数 2.03 | GcdAssumedSame |
| 66〜71 | トキシコン | ディスクラシア | SameGcd | 1GCD(Sheet) | Direct | 1体 1.50、3体 1.00、5体 0.90、多数 0.75 |  |
| 72〜81 | トキシコン | ディスクラシア | SameGcd | 1GCD(Sheet) | Direct | 1体 1.88、3体 1.25、5体 1.13、多数 0.94 |  |
| 82〜93 | トキシコンII | ディスクラシアII | SameGcd | 1GCD(Sheet) | Direct | 1体 1.94、3体 1.29、5体 1.16、多数 0.97 |  |
| 94〜100 | トキシコンII | ディスクラシアII | SameGcd | 1GCD(Sheet) | Direct | 1体 2.24、3体 1.49、5体 1.34、多数 1.12 |  |
| 90〜93 | プネウマ | ディスクラシアII | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 1.94、3体 1.42、5体 1.32、多数 1.16 | GcdAssumedSame |
| 94〜100 | プネウマ | ディスクラシアII | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 2.24、3体 1.64、5体 1.52、多数 1.34 | GcdAssumedSame |
| 82〜100 | エウクラシア・ディスクラシア | ディスクラシアII | PerUseOnly | 準備の時間は含まない | FullDuration | 2.35 | PreparationNotIncluded, DamageOverTimeNotActionTime, TicksAssumed |
| 92〜100 | プシュケー | ディスクラシアII | OffGcd | GCD外 | Direct | 1体 4.06、3体 2.71、5体 2.44、多数 2.03 |  |

## mnk-area(モンク)

- 基準: コンボ mnk-forms(範囲の手順の技: 壊神衝、壊神脚、四面脚、地烈斬)
  - Lv45〜81 壊神衝 → 四面脚 → 地烈斬: 1周 410 ÷ 3GCD = 136.67
  - Lv82〜100 壊神脚 → 四面脚 → 地烈斬: 1周 410 ÷ 3GCD = 136.67
- 根拠: 壊神衝(壊神脚) → 四面脚 → 地烈斬。型を途切れさせずに続ける、基本の範囲コンボ。闘気、必殺技、バフは含めない。3手がそろう Lv45 から計算する(Lv40〜44 の空鳴拳は、型を続ける範囲コンボがまだないので計算しない)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 45〜73 | 空鳴拳 | 3GCDの平均(136.67) | OffGcd | GCD外 | Direct | 0.73 |  |
| 74〜81 | 万象闘気圏 | 3GCDの平均(136.67) | OffGcd | GCD外 | Direct | 1.17 |  |
| 82〜100 | 万象闘気圏 | 3GCDの平均(136.67) | OffGcd | GCD外 | Direct | 1.17 | BaselineGuaranteedCritical |
| 60〜81 | 蒼気砲 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.85、3体 4.49、5体 4.21、多数 3.80 |  |
| 82〜91 | 蒼気砲 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.85、3体 4.49、5体 4.21、多数 3.80 | BaselineGuaranteedCritical |
| 92〜100 | 真空波 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.59、3体 5.05、5体 4.74、多数 4.28 | BaselineGuaranteedCritical |
| 60〜81 | 爆裂脚 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.85、3体 4.49、5体 4.21、多数 3.80 |  |
| 82〜85 | 爆裂脚 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.85、3体 4.49、5体 4.21、多数 3.80 | BaselineGuaranteedCritical |
| 86〜100 | 鳳凰の舞 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.59、3体 5.05、5体 4.74、多数 4.28 | BaselineGuaranteedCritical |
| 60〜81 | 闘魂旋風脚 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 8.78、3体 6.73、5体 6.32、多数 5.71 |  |
| 82〜89 | 闘魂旋風脚 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 8.78、3体 6.73、5体 6.32、多数 5.71 | BaselineGuaranteedCritical |
| 90〜93 | 夢幻闘舞 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 10.24、3体 7.85、5体 7.38、多数 6.66 | BaselineGuaranteedCritical |
| 94〜100 | 夢幻闘舞 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 10.98、3体 8.41、5体 7.90、多数 7.13 | BaselineGuaranteedCritical |
| 96〜100 | 絶空拳 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.61、3体 5.83、5体 5.48、多数 4.95 | BaselineGuaranteedCritical |
| 100〜100 | 乾坤闘気弾 | 3GCDの平均(136.67) | SameGcd | 1GCD(Sheet) | Direct | 1体 10.24、3体 7.85、5体 7.38、多数 6.66 | BaselineGuaranteedCritical |

## drg-area(竜騎士)

- 基準: コンボ drg-basic(範囲の手順の技: ドゥームスパイク、竜眼蒼穹、ソニックスラスト、クルザントーメント)
  - Lv40〜61 ドゥームスパイク: 110
  - Lv62〜71 ドゥームスパイク → ソニックスラスト: 1周 230 ÷ 2GCD = 115
  - Lv72〜81 ドゥームスパイク → ソニックスラスト → クルザントーメント: 1周 380 ÷ 3GCD = 126.67
  - Lv82〜100 竜眼蒼穹 → ソニックスラスト → クルザントーメント: 1周 400 ÷ 3GCD = 133.33
- 根拠: ドゥームスパイク(竜眼蒼穹) → ソニックスラスト(Lv62) → クルザントーメント(Lv72)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない。Lv82 からの1手目は、直前のコンボの完走で使えるようになる竜眼蒼穹

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 50〜61 | ドラゴンダイブ | ドゥームスパイク | OffGcd | GCD外 | Direct | 1体 4.55、3体 3.03、5体 2.73、多数 2.27 |  |
| 62〜71 | ドラゴンダイブ | 2GCDの平均(115) | OffGcd | GCD外 | Direct | 1体 4.35、3体 2.90、5体 2.61、多数 2.17 |  |
| 72〜81 | ドラゴンダイブ | 3GCDの平均(126.67) | OffGcd | GCD外 | Direct | 1体 3.95、3体 2.63、5体 2.37、多数 1.97 |  |
| 82〜100 | ドラゴンダイブ | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 3.75、3体 2.50、5体 2.25、多数 1.88 |  |
| 60〜61 | ゲイルスコグル | ドゥームスパイク | OffGcd | GCD外 | Direct | 1体 1.82、3体 1.21、5体 1.09、多数 0.91 |  |
| 62〜71 | ゲイルスコグル | 2GCDの平均(115) | OffGcd | GCD外 | Direct | 1体 1.74、3体 1.16、5体 1.04、多数 0.87 |  |
| 72〜81 | ゲイルスコグル | 3GCDの平均(126.67) | OffGcd | GCD外 | Direct | 1体 1.58、3体 1.05、5体 0.95、多数 0.79 |  |
| 82〜89 | ゲイルスコグル | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 1.50、3体 1.00、5体 0.90、多数 0.75 |  |
| 90〜100 | ゲイルスコグル | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 2.10、3体 1.40、5体 1.26、多数 1.05 |  |
| 70〜71 | ナーストレンド | 2GCDの平均(115) | OffGcd | GCD外 | Direct | 1体 5.22、3体 3.48、5体 3.13、多数 2.61 |  |
| 72〜81 | ナーストレンド | 3GCDの平均(126.67) | OffGcd | GCD外 | Direct | 1体 4.74、3体 3.16、5体 2.84、多数 2.37 |  |
| 82〜89 | ナーストレンド | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 4.50、3体 3.00、5体 2.70、多数 2.25 |  |
| 90〜100 | ナーストレンド | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 5.40、3体 3.60、5体 3.24、多数 2.70 |  |
| 80〜81 | スターダイバー | 3GCDの平均(126.67) | OffGcd | GCD外 | Direct | 1体 5.68、3体 4.17、5体 3.87、多数 3.41 |  |
| 82〜93 | スターダイバー | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 5.40、3体 3.96、5体 3.67、多数 3.24 |  |
| 94〜100 | スターダイバー | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 6.30、3体 4.62、5体 4.28、多数 3.78 |  |
| 90〜93 | 天竜点睛 | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 3.15、3体 2.10、5体 1.89、多数 1.58 |  |
| 94〜100 | 天竜点睛 | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 3.30、3体 2.20、5体 1.98、多数 1.65 |  |
| 92〜100 | ドラゴンライズ | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 4.13、3体 2.75、5体 2.48、多数 2.06 |  |
| 100〜100 | スタークロッサー | 3GCDの平均(133.33) | OffGcd | GCD外 | Direct | 1体 7.50、3体 5.50、5体 5.10、多数 4.50 |  |

## nin-area(忍者)

- 基準: コンボ nin-basic(範囲の手順の技: 血花五月雨、八卦無刃殺)
  - Lv38〜51 血花五月雨: 100
  - Lv52〜100 血花五月雨 → 八卦無刃殺: 1周 220 ÷ 2GCD = 110
- 根拠: 血花五月雨 → 八卦無刃殺(Lv52)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない。血花五月雨を習得する Lv38 から計算する(Lv35〜37 の火遁の術は、基準がないので計算しない)

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 38〜51 | 火遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | Direct | 3.50 | PreparationNotIncluded |
| 52〜100 | 火遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | Direct | 3.18 | PreparationNotIncluded |
| 38〜51 | 火遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | Direct | 3.50 | PreparationNotIncluded |
| 52〜100 | 火遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | Direct | 3.18 | PreparationNotIncluded |
| 45〜51 | 風遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | Direct | 2.40 | PreparationNotIncluded |
| 52〜100 | 風遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | Direct | 2.18 | PreparationNotIncluded |
| 45〜51 | 風遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | Direct | 2.40 | PreparationNotIncluded |
| 52〜100 | 風遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | Direct | 2.18 | PreparationNotIncluded |
| 45〜51 | 土遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | FullDuration | 5.60 | PreparationNotIncluded, DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 52〜100 | 土遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | FullDuration | 5.09 | PreparationNotIncluded, DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 45〜51 | 土遁の術 | 血花五月雨 | PerUseOnly | 準備の時間は含まない | FullDuration | 5.60 | PreparationNotIncluded, DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 52〜100 | 土遁の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | FullDuration | 5.09 | PreparationNotIncluded, DamageOverTimeNotActionTime, GroundEffect, TicksPublicSource |
| 76〜100 | 劫火滅却の術 | 2GCDの平均(110) | PerUseOnly | 準備の時間は含まない | Direct | 7.73 | PreparationNotIncluded |
| 62〜100 | 口寄せの術・大蝦蟇 | 2GCDの平均(110) | OffGcd | GCD外 | Direct | 2.27 |  |
| 96〜100 | 口寄せの術・蝦蟇仙 | 2GCDの平均(110) | OffGcd | GCD外 | Direct | 3.64 |  |
| 66〜100 | 毒盛の術 | 2GCDの平均(110) | OffGcd | GCD外 | Direct | 3.64 |  |
| 92〜100 | 百雷銃 | 2GCDの平均(110) | OffGcd | GCD外 | Direct | 6.36 |  |
| 100〜100 | 天理人道 | 2GCDの平均(110) | OffGcd | GCD外 | Direct | 10.00 |  |
| 82〜99 | 残影鎌鼬 | 2GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 6.36 | PetModifierNotApplied |
| 100〜100 | 残影鎌鼬 | 2GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 6.36 | PetModifierNotApplied, PetEstimateNotAdopted |

## sam-area(侍)

- 基準: コンボ sam-basic(範囲の手順の技: 風雅、風光、満月、桜花)
  - Lv26〜34 風雅: 90
  - Lv35〜44 風雅 → 満月: 1周 210 ÷ 2GCD = 105
  - Lv45〜85 風雅 → 満月 → 風雅 → 桜花: 1周 420 ÷ 4GCD = 105
  - Lv86〜100 風光 → 満月 → 風光 → 桜花: 1周 440 ÷ 4GCD = 110
- 根拠: 風雅(風光) → 満月 と 風雅(風光) → 桜花(Lv45)を交互に続ける。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 40〜44 | 天下五剣 | 2GCDの平均(105) | SameGcd | 1GCD(Sheet) | Direct | 2.86 |  |
| 45〜85 | 天下五剣 | 4GCDの平均(105) | SameGcd | 1GCD(Sheet) | Direct | 2.86 |  |
| 86〜100 | 天下五剣 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 2.73 |  |
| 74〜85 | 返し五剣 | 4GCDの平均(105) | SameGcd | 1GCD(Sheet) | Direct | 2.86 |  |
| 86〜100 | 返し五剣 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 2.73 |  |
| 100〜100 | 天道五剣 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 3.73 |  |
| 100〜100 | 天道返し五剣 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 3.73 |  |
| 62〜85 | 必殺剣・九天 | 4GCDの平均(105) | OffGcd | GCD外 | Direct | 0.95 |  |
| 86〜100 | 必殺剣・九天 | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 0.91 |  |
| 70〜85 | 必殺剣・紅蓮 | 4GCDの平均(105) | OffGcd | GCD外 | Direct | 3.81 |  |
| 86〜100 | 必殺剣・紅蓮 | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 3.64 |  |
| 80〜85 | 照破 | 4GCDの平均(105) | OffGcd | GCD外 | Direct | 1体 5.33、3体 3.91、5体 3.63、多数 3.20 |  |
| 86〜93 | 照破 | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 1体 5.09、3体 3.73、5体 3.46、多数 3.05 |  |
| 94〜100 | 照破 | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 1体 5.82、3体 4.27、5体 3.96、多数 3.49 |  |
| 90〜93 | 奥義波切 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.82、3体 5.73、5体 5.32、多数 4.69 | GuaranteedCritical |
| 94〜100 | 奥義波切 | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 1体 9.09、3体 6.67、5体 6.18、多数 5.45 | GuaranteedCritical |
| 90〜93 | 返し波切(奥義波切の後) | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.82、3体 5.73、5体 5.32、多数 4.69 | GuaranteedCritical |
| 94〜100 | 返し波切(奥義波切の後) | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 1体 9.09、3体 6.67、5体 6.18、多数 5.45 | GuaranteedCritical |
| 96〜100 | 残心 | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 1体 8.55、3体 6.27、5体 5.81、多数 5.13 |  |

## rpr-area(リーパー)

- 基準: コンボ rpr-basic(範囲の手順の技: スピニングサイズ、ナイトメアサイズ)
  - Lv25〜44 スピニングサイズ: 120
  - Lv45〜59 スピニングサイズ → ナイトメアサイズ: 1周 280 ÷ 2GCD = 140
  - Lv60〜100 スピニングサイズ → ナイトメアサイズ: 1周 320 ÷ 2GCD = 160
- 根拠: スピニングサイズ → ナイトメアサイズ(Lv45)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 35〜44 | ワーラル・オブ・デス | スピニングサイズ | SameGcd | 1GCD(Sheet) | Direct | 0.67 |  |
| 45〜59 | ワーラル・オブ・デス | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 0.57 |  |
| 60〜100 | ワーラル・オブ・デス | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 0.63 |  |
| 65〜100 | ソウルサイズ | 2GCDの平均(160) | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1.13 | GcdAssumedSame |
| 70〜100 | ギロティン | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1.25 |  |
| 88〜100 | プレンティフルハーベスト | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct<br>immortalSacrifice | 1体 4.50、3体 3.90、5体 3.78、多数 3.60<br>1体 6.25、3体 5.42、5体 5.25、多数 5.00 |  |
| 82〜93 | ハーベストムーン | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.75、3体 2.75、5体 2.55、多数 2.25 |  |
| 94〜100 | ハーベストムーン | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.00、3体 3.67、5体 3.40、多数 3.00 |  |
| 55〜59 | シーフスウェーズ | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1.00 | AvatarAttack |
| 60〜100 | シーフスウェーズ | 2GCDの平均(160) | OffGcd | GCD外 | Direct | 0.88 | AvatarAttack |
| 76〜100 | グラトニー | 2GCDの平均(160) | OffGcd | GCD外 | Direct | 1体 3.50、3体 2.92、5体 2.80、多数 2.63 | AvatarAttack |
| 80〜100 | グリムリーパー | 2GCDの平均(160) | PerUseOnly | GCD間隔は未確定 | Direct | 1.38 | GcdIntervalUnknown |
| 90〜100 | コムニオ | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 6.88、3体 5.96、5体 5.78、多数 5.50 |  |
| 86〜100 | レムールサイズ | 2GCDの平均(160) | OffGcd | GCD外 | Direct | 0.63 | AvatarAttack |
| 92〜100 | サクリフィキウム | 2GCDの平均(160) | OffGcd | GCD外 | Direct | 1体 4.38、3体 3.79、5体 3.68、多数 3.50 | AvatarAttack |
| 96〜100 | エクスギロティン | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1.63 |  |
| 100〜100 | ペルフェクティオ | 2GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 8.13、3体 7.04、5体 6.83、多数 6.50 |  |

## vpr-area(ヴァイパー)

- 基準: コンボ vpr-basic(範囲の手順の技: 壱の大牙【咬創】、弐の大牙【猛襲】、参の大牙【乱撃】、壱の大牙【穿裂】、弐の大牙【疾速】、参の大牙【乱裂】)
  - Lv25〜34 壱の大牙【咬創】: 120
  - Lv35〜39 壱の大牙【咬創】 → 壱の大牙【穿裂】: 1周 280 ÷ 2GCD = 140
  - Lv40〜44 壱の大牙【咬創】 → 弐の大牙【猛襲】 → 壱の大牙【穿裂】 → 弐の大牙【猛襲】: 1周 640 ÷ 4GCD = 160
  - Lv45〜49 壱の大牙【咬創】 → 弐の大牙【猛襲】 → 壱の大牙【穿裂】 → 弐の大牙【疾速】: 1周 640 ÷ 4GCD = 160
  - Lv50〜100 壱の大牙【咬創】 → 弐の大牙【猛襲】 → 参の大牙【乱撃】 → 壱の大牙【穿裂】 → 弐の大牙【疾速】 → 参の大牙【乱裂】: 1周 1080 ÷ 6GCD = 180
- 根拠: 壱の大牙 → 弐の大牙 → 参の大牙。強化の状態を途切れさせずに2回続ける6GCDの、基本の範囲コンボ。霊力、飛蛇の魂、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 70〜100 | 壱の大蛇【強砕】 | 6GCDの平均(180) | PerUseOnly | GCD間隔は未確定 | Direct | 1.39 | GcdIntervalUnverified |
| 70〜100 | 弐の大蛇【猛襲】(壱の大蛇【強砕】の後) | 6GCDの平均(180) | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1.39 |  |
| 70〜100 | 弐の大蛇【疾速】(壱の大蛇【強砕】の後) | 6GCDの平均(180) | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1.39 |  |
| 90〜100 | 祖霊降ろし | 6GCDの平均(180) | GcdIntervalCorrected | 2.2秒 対 2.5秒(Sheet) | Direct | 1体 4.73、3体 2.37、5体 1.89、多数 1.18 |  |
| 90〜100 | 祖霊の牙【壱】 | 6GCDの平均(180) | GcdIntervalCorrected | 2秒 対 2.5秒(Sheet) | Direct<br>after(祖霊降ろし) | 1体 3.33、3体 1.67、5体 1.33、多数 0.83<br>1体 4.72、3体 2.36、5体 1.89、多数 1.18 |  |
| 90〜100 | 祖霊の牙【弐】 | 6GCDの平均(180) | GcdIntervalCorrected | 2秒 対 2.5秒(Sheet) | Direct<br>after(祖霊の牙【壱】) | 1体 3.33、3体 1.67、5体 1.33、多数 0.83<br>1体 4.72、3体 2.36、5体 1.89、多数 1.18 |  |
| 90〜100 | 祖霊の牙【参】 | 6GCDの平均(180) | GcdIntervalCorrected | 2秒 対 2.5秒(Sheet) | Direct<br>after(祖霊の牙【弐】) | 1体 3.33、3体 1.67、5体 1.33、多数 0.83<br>1体 4.72、3体 2.36、5体 1.89、多数 1.18 |  |
| 90〜100 | 祖霊の牙【肆】 | 6GCDの平均(180) | GcdIntervalCorrected | 2秒 対 2.5秒(Sheet) | Direct<br>after(祖霊の牙【参】) | 1体 3.33、3体 1.67、5体 1.33、多数 0.83<br>1体 4.72、3体 2.36、5体 1.89、多数 1.18 |  |
| 96〜100 | 祖霊の大蛇牙 | 6GCDの平均(180) | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1体 5.32、3体 2.66、5体 2.13、多数 1.33 |  |
| 82〜100 | 飛蛇の尾 | 6GCDの平均(180) | GcdIntervalCorrected | 3.5秒 対 2.5秒(Sheet) | Direct | 1体 2.70、3体 1.35、5体 1.08、多数 0.67 |  |
| 60〜100 | 蛇尾閃(参の大牙【乱撃】・参の大牙【乱裂】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct | 0.67 |  |
| 80〜100 | 双牙連閃(弐の大蛇【猛襲】・弐の大蛇【疾速】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct<br>fellhuntersVenom | 0.28<br>0.44 |  |
| 80〜100 | 双牙乱閃(弐の大蛇【猛襲】・弐の大蛇【疾速】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct<br>fellskinsVenom | 0.28<br>0.44 |  |
| 100〜100 | 祖霊の蛇【壱】(祖霊の牙【壱】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct | 1体 1.78、3体 0.89、5体 0.71、多数 0.44 |  |
| 100〜100 | 祖霊の蛇【弐】(祖霊の牙【弐】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct | 1体 1.78、3体 0.89、5体 0.71、多数 0.44 |  |
| 100〜100 | 祖霊の蛇【参】(祖霊の牙【参】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct | 1体 1.78、3体 0.89、5体 0.71、多数 0.44 |  |
| 100〜100 | 祖霊の蛇【肆】(祖霊の牙【肆】の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct | 1体 1.78、3体 0.89、5体 0.71、多数 0.44 |  |
| 92〜100 | 飛蛇連尾撃(飛蛇の尾の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct<br>poisedForTwinfang | 1体 0.67、3体 0.33、5体 0.27、多数 0.17<br>1体 0.94、3体 0.47、5体 0.38、多数 0.24 |  |
| 92〜100 | 飛蛇乱尾撃(飛蛇の尾の後) | 6GCDの平均(180) | OffGcd | GCD外 | Direct<br>poisedForTwinblood | 1体 0.67、3体 0.33、5体 0.27、多数 0.17<br>1体 0.94、3体 0.47、5体 0.38、多数 0.24 |  |

## brd-area(吟遊詩人)

- 基準: クイックノック → ラドンバイト
  - Lv18〜81 クイックノック: 110
  - Lv82〜100 ラドンバイト: 140
- 根拠: クイックノック(Lv18)とラドンバイト(Lv82、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える吟遊詩人の基本の範囲GCD

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 45〜81 | レイン・オブ・デス | クイックノック | OffGcd | GCD外 | Direct | 0.91 |  |
| 82〜100 | レイン・オブ・デス | ラドンバイト | OffGcd | GCD外 | Direct | 0.71 |  |
| 52〜81 | ピッチパーフェクト | クイックノック | OffGcd | GCD外 | repertoire(1)<br>repertoire(2)<br>repertoire(3) | 1体 0.91、3体 0.61、5体 0.55、多数 0.45<br>1体 2.00、3体 1.33、5体 1.20、多数 1.00<br>1体 3.27、3体 2.18、5体 1.96、多数 1.64 |  |
| 82〜100 | ピッチパーフェクト | ラドンバイト | OffGcd | GCD外 | repertoire(1)<br>repertoire(2)<br>repertoire(3) | 1体 0.71、3体 0.48、5体 0.43、多数 0.36<br>1体 1.57、3体 1.05、5体 0.94、多数 0.79<br>1体 2.57、3体 1.71、5体 1.54、多数 1.29 |  |
| 25〜37 | ワイドボレー | クイックノック | SameGcd | 1GCD(Sheet) | Direct | 1.27 |  |
| 38〜71 | ワイドボレー | クイックノック | SameGcd | 1GCD(Sheet) | Direct<br>barrage | 1.27<br>2.00 |  |
| 72〜81 | シャドウバイト | クイックノック | SameGcd | 1GCD(Sheet) | Direct<br>barrage | 1.82<br>2.73 |  |
| 82〜100 | シャドウバイト | ラドンバイト | SameGcd | 1GCD(Sheet) | Direct<br>barrage | 1.43<br>2.14 |  |
| 80〜81 | エイペックスアロー | クイックノック | SameGcd | 1GCD(Sheet) | Direct<br>soulVoice | 0.91<br>4.55 |  |
| 82〜93 | エイペックスアロー | ラドンバイト | SameGcd | 1GCD(Sheet) | Direct<br>soulVoice | 0.71<br>3.57 |  |
| 94〜100 | エイペックスアロー | ラドンバイト | SameGcd | 1GCD(Sheet) | Direct<br>soulVoice | 1.00<br>5.00 |  |
| 86〜100 | ブラストアロー | ラドンバイト | SameGcd | 1GCD(Sheet) | Direct | 1体 5.00、3体 3.33、5体 3.00、多数 2.50 |  |
| 96〜100 | レゾナンスアロー | ラドンバイト | SameGcd | 1GCD(Sheet) | Direct | 1体 4.57、3体 3.05、5体 2.74、多数 2.29 |  |
| 100〜100 | 光神のアンコール | ラドンバイト | SameGcd | 1GCD(Sheet) | coda(1)<br>coda(2)<br>coda(3) | 1体 5.00、3体 3.33、5体 3.00、多数 2.50<br>1体 5.71、3体 3.81、5体 3.43、多数 2.86<br>1体 7.86、3体 5.24、5体 4.71、多数 3.93 |  |

## mch-area(機工士)

- 基準: スプレッドショット → スキャッターガン
  - Lv18〜81 スプレッドショット: 110
  - Lv82〜100 スキャッターガン: 130
- 根拠: スプレッドショット(Lv18)とスキャッターガン(Lv82、スプレッドショットの上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える機工士の基本の範囲GCD

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 52〜81 | オートボウガン | スプレッドショット | PerUseOnly | GCD間隔は未確定 | Direct | 1.27 | GcdIntervalUnknown |
| 82〜93 | オートボウガン | スキャッターガン | PerUseOnly | GCD間隔は未確定 | Direct | 1.08 | GcdIntervalUnknown |
| 94〜100 | オートボウガン | スキャッターガン | PerUseOnly | GCD間隔は未確定 | Direct | 1.38 | GcdIntervalUnknown |
| 72〜81 | バイオブラスト | スプレッドショット | SameGcd | 1GCD(SameGroupAssumed) | ImpactOnly<br>FullDuration | 0.45<br>2.73 | GcdAssumedSame, DamageOverTimeNotActionTime, TicksAssumed |
| 82〜100 | バイオブラスト | スキャッターガン | SameGcd | 1GCD(SameGroupAssumed) | ImpactOnly<br>FullDuration | 0.38<br>2.31 | GcdAssumedSame, DamageOverTimeNotActionTime, TicksAssumed |
| 70〜81 | フレイムスロアー | スプレッドショット | Channel | 10秒 = 基準4回分 | ChannelFull(10回、Assumed)<br>ChannelFull(11回、PublicSource) | 2.73<br>3.00 | ChannelInterruptible, ChannelBlocksAbilities, TicksUnmeasured |
| 82〜100 | フレイムスロアー | スキャッターガン | Channel | 10秒 = 基準4回分 | ChannelFull(10回、Assumed)<br>ChannelFull(11回、PublicSource) | 2.31<br>2.54 | ChannelInterruptible, ChannelBlocksAbilities, TicksUnmeasured |
| 90〜93 | 回転のこぎり | スキャッターガン | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 4.77、3体 3.97、5体 3.82、多数 3.58 | GcdAssumedSame |
| 94〜100 | 回転のこぎり | スキャッターガン | SameGcd | 1GCD(SameGroupAssumed) | Direct | 1体 5.08、3体 4.23、5体 4.06、多数 3.81 | GcdAssumedSame |
| 96〜100 | エクスカベーター | スキャッターガン | SameGcd | 1GCD(Sheet) | Direct | 1体 5.08、3体 4.23、5体 4.06、多数 3.81 |  |
| 100〜100 | フルメタルバースト | スキャッターガン | SameGcd | 1GCD(Sheet) | Direct | 1体 6.92、3体 5.77、5体 5.54、多数 5.19 | GuaranteedCritical |
| 50〜81 | リコシェット | スプレッドショット | OffGcd | GCD外 | Direct | 1体 1.18、3体 0.95、5体 0.90、多数 0.83 |  |
| 82〜91 | リコシェット | スキャッターガン | OffGcd | GCD外 | Direct | 1体 1.00、3体 0.80、5体 0.76、多数 0.70 |  |
| 92〜100 | チェックメイト | スキャッターガン | OffGcd | GCD外 | Direct | 1体 1.38、3体 1.11、5体 1.05、多数 0.97 |  |
| 18〜81 | ガウスラウンド | スプレッドショット | — | — | — | 計算しない(NotArea) | —  |
| 82〜91 | ガウスラウンド | スキャッターガン | — | — | — | 計算しない(NotArea) | —  |
| 92〜100 | ダブルチェック | スキャッターガン | OffGcd | GCD外 | Direct | 1体 1.38、3体 1.11、5体 1.05、多数 0.97 |  |

## dnc-area(踊り子)

- 基準: コンボ dnc-basic(範囲の手順の技: ウィンドミル、ブレードシャワー)
  - Lv15〜24 ウィンドミル: 120
  - Lv25〜100 ウィンドミル → ブレードシャワー: 1周 280 ÷ 2GCD = 140
- 根拠: ウィンドミル → ブレードシャワー(Lv25)。ゲージの消費や発動条件なしで繰り返せる基本の範囲コンボ。消費技、派生攻撃、バフは含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 35〜100 | ライジングウィンドミル | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1.14 |  |
| 45〜100 | ブラッドシャワー | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1.43 |  |
| 15〜24 | スタンダードフィニッシュ | ウィンドミル | PerUseOnly | 準備の時間は含まない | steps(0)<br>steps(1)<br>steps(2) | 1体 3.00、3体 1.80、5体 1.56、多数 1.20<br>1体 4.50、3体 2.70、5体 2.34、多数 1.80<br>1体 6.67、3体 4.00、5体 3.47、多数 2.67 | PreparationNotIncluded |
| 25〜93 | スタンダードフィニッシュ | 2GCDの平均(140) | PerUseOnly | 準備の時間は含まない | steps(0)<br>steps(1)<br>steps(2) | 1体 2.57、3体 1.54、5体 1.34、多数 1.03<br>1体 3.86、3体 2.31、5体 2.01、多数 1.54<br>1体 5.71、3体 3.43、5体 2.97、多数 2.29 | PreparationNotIncluded |
| 94〜100 | スタンダードフィニッシュ | 2GCDの平均(140) | PerUseOnly | 準備の時間は含まない | steps(0)<br>steps(1)<br>steps(2) | 1体 2.57、3体 1.54、5体 1.34、多数 1.03<br>1体 3.86、3体 2.31、5体 2.01、多数 1.54<br>1体 6.07、3体 3.64、5体 3.16、多数 2.43 | PreparationNotIncluded |
| 70〜93 | テクニカルフィニッシュ | 2GCDの平均(140) | PerUseOnly | 準備の時間は含まない | steps(0)<br>steps(1)<br>steps(2)<br>steps(3)<br>steps(4) | 1体 2.50、3体 1.50、5体 1.30、多数 1.00<br>1体 3.86、3体 2.31、5体 2.01、多数 1.54<br>1体 5.14、3体 3.09、5体 2.67、多数 2.06<br>1体 6.43、3体 3.86、5体 3.34、多数 2.57<br>1体 8.57、3体 5.14、5体 4.46、多数 3.43 | PreparationNotIncluded |
| 94〜100 | テクニカルフィニッシュ | 2GCDの平均(140) | PerUseOnly | 準備の時間は含まない | steps(0)<br>steps(1)<br>steps(2)<br>steps(3)<br>steps(4) | 1体 2.50、3体 1.50、5体 1.30、多数 1.00<br>1体 3.86、3体 2.31、5体 2.01、多数 1.54<br>1体 5.14、3体 3.09、5体 2.67、多数 2.06<br>1体 6.43、3体 3.86、5体 3.34、多数 2.57<br>1体 9.29、3体 5.57、5体 4.83、多数 3.71 | PreparationNotIncluded |
| 76〜93 | 剣の舞い | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.57、3体 2.14、5体 1.86、多数 1.43 |  |
| 94〜100 | 剣の舞い | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.86、3体 2.31、5体 2.01、多数 1.54 |  |
| 50〜100 | 扇の舞い【破】 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 0.71 |  |
| 66〜93 | 扇の舞い【急】 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1体 1.43、3体 0.86、5体 0.74、多数 0.57 |  |
| 94〜100 | 扇の舞い【急】 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1体 1.57、3体 0.94、5体 0.82、多数 0.63 |  |
| 82〜100 | ティラナ | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.29、3体 2.57、5体 2.23、多数 1.71 |  |
| 86〜93 | 扇の舞い【終】 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1体 2.14、3体 1.29、5体 1.11、多数 0.86 |  |
| 94〜100 | 扇の舞い【終】 | 2GCDの平均(140) | OffGcd | GCD外 | Direct | 1体 3.29、3体 1.97、5体 1.71、多数 1.31 |  |
| 90〜100 | 流星の舞い | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.29、3体 2.14、5体 1.71、多数 1.07 | GuaranteedCritical |
| 92〜100 | ラストダンス | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.86、3体 2.31、5体 2.01、多数 1.54 |  |
| 96〜100 | フィニシングムーブ | 2GCDの平均(140) | PerUseOnly | GCD間隔は未確定 | Direct | 1体 6.07、3体 3.64、5体 3.16、多数 2.43 | GcdIntervalUnknown |
| 100〜100 | 暁の舞い | 2GCDの平均(140) | SameGcd | 1GCD(Sheet) | Direct | 1体 7.14、3体 4.29、5体 3.71、多数 2.86 |  |

## smn-area(召喚士)

- 基準: アウトバースト → トライディザスター
  - Lv26〜73 アウトバースト: 100
  - Lv74〜100 トライディザスター: 120
- 根拠: アウトバースト(Lv26)とトライディザスター(Lv74、上位)は、コンボ・リソースの消費・固有のリキャスト・発動条件がなく、繰り返し使える召喚士の範囲魔法(消費は MP だけ)。トランス中は別の技に変わり、召喚獣の効果中は属性の技を使うので、どちらの効果もない状態で使う技

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 40〜73 | ペインフレア | アウトバースト | OffGcd | GCD外 | Direct | 2.20 |  |
| 74〜100 | ペインフレア | トライディザスター | OffGcd | GCD外 | Direct | 1.83 |  |
| 60〜73 | デスフレア | アウトバースト | OffGcd | GCD外 | Direct | 1体 5.00、3体 3.33、5体 3.00、多数 2.50 |  |
| 74〜100 | デスフレア | トライディザスター | OffGcd | GCD外 | Direct | 1体 4.17、3体 2.78、5体 2.50、多数 2.08 |  |
| 62〜73 | ルインジャ | アウトバースト | SameGcd | 1GCD(Sheet) | Direct | 1体 4.30、3体 2.58、5体 2.24、多数 1.72 |  |
| 74〜93 | ルインジャ | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 3.58、3体 2.15、5体 1.86、多数 1.43 |  |
| 94〜100 | ルインジャ | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 4.33、3体 2.60、5体 2.25、多数 1.73 |  |
| 52〜73 | エナジーサイフォン | アウトバースト | OffGcd | GCD外 | Direct | 1.00 |  |
| 74〜100 | エナジーサイフォン | トライディザスター | OffGcd | GCD外 | Direct | 0.83 |  |
| 80〜100 | 煉獄の炎 | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 2.00 |  |
| 58〜73 | アストラルフレア | アウトバースト | SameGcd | 1GCD(Sheet) | Direct | 1.80 |  |
| 74〜100 | アストラルフレア | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1.50 |  |
| 100〜100 | アンブラルフレア | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 2.50 |  |
| 26〜73 | ルビー・アウトバースト | アウトバースト | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1.33 |  |
| 74〜81 | ルビー・ディザスター | トライディザスター | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1.32 |  |
| 82〜100 | ルビー・カタストロフィ | トライディザスター | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet) | Direct | 1.46 |  |
| 26〜73 | トパーズ・アウトバースト | アウトバースト | SameGcd | 1GCD(Sheet) | Direct | 1.10 |  |
| 74〜81 | トパーズ・ディザスター | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1.08 |  |
| 82〜100 | トパーズ・カタストロフィ | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1.17 |  |
| 26〜73 | エメラルド・アウトバースト | アウトバースト | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.17 |  |
| 74〜81 | エメラルド・ディザスター | トライディザスター | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.25 |  |
| 82〜100 | エメラルド・カタストロフィ | トライディザスター | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.39 |  |
| 86〜93 | クリムゾンサイクロン | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 3.58、3体 2.15、5体 1.86、多数 1.43 |  |
| 94〜100 | クリムゾンサイクロン | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 4.67、3体 2.80、5体 2.43、多数 1.87 |  |
| 86〜93 | クリムゾンストライク(クリムゾンサイクロンの後) | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 3.58、3体 2.15、5体 1.86、多数 1.43 |  |
| 94〜100 | クリムゾンストライク(クリムゾンサイクロンの後) | トライディザスター | SameGcd | 1GCD(Sheet) | Direct | 1体 4.67、3体 2.80、5体 2.43、多数 1.87 |  |
| 86〜93 | マウンテンバスター | トライディザスター | OffGcd | GCD外 | Direct | 1体 1.25、3体 0.75、5体 0.65、多数 0.50 |  |
| 94〜100 | マウンテンバスター | トライディザスター | OffGcd | GCD外 | Direct | 1体 1.33、3体 0.80、5体 0.69、多数 0.53 |  |
| 86〜93 | スリップストリーム | トライディザスター | GcdIntervalCorrected | 3.5秒 対 2.5秒(Sheet) | ImpactOnly<br>FullDuration | 1体 2.56、3体 1.54、5体 1.33、多数 1.02<br>1体 3.45、3体 2.43、5体 2.22、多数 1.92 | DamageOverTimeNotActionTime, GroundEffect, TicksAssumed |
| 94〜100 | スリップストリーム | トライディザスター | GcdIntervalCorrected | 3.5秒 対 2.5秒(Sheet) | ImpactOnly<br>FullDuration | 1体 3.10、3体 1.86、5体 1.61、多数 1.24<br>1体 3.99、3体 2.75、5体 2.50、多数 2.13 | DamageOverTimeNotActionTime, GroundEffect, TicksAssumed |
| 96〜100 | シアリングスパーク | トライディザスター | OffGcd | GCD外 | Direct | 5.83 |  |
| 100〜100 | ソルフレア | トライディザスター | OffGcd | GCD外 | Direct | 1体 8.33、3体 5.56、5体 5.00、多数 4.17 |  |
| 30〜49 | サモン・イフリート | アウトバースト | — | — | — | 計算しない(NotArea) | —  |
| 50〜73 | サモン・イフリート | アウトバースト | SameGcd | 1GCD(Sheet)<br>攻撃: 地獄の火炎 | Direct | 1体 6.00、3体 4.00、5体 3.60、多数 3.00 | OrderedAttack, PetModifierNotApplied |
| 74〜100 | サモン・イフリート | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 地獄の火炎 | Direct | 1体 5.00、3体 3.33、5体 3.00、多数 2.50 | OrderedAttack, PetModifierNotApplied |
| 90〜93 | サモン・イフリートII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 地獄の火炎 | Direct | 1体 6.25、3体 4.17、5体 3.75、多数 3.13 | OrderedAttack, PetModifierNotApplied |
| 94〜100 | サモン・イフリートII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 地獄の火炎 | Direct | 1体 6.67、3体 4.44、5体 4.00、多数 3.33 | OrderedAttack, PetModifierNotApplied |
| 35〜49 | サモン・タイタン | アウトバースト | — | — | — | 計算しない(NotArea) | —  |
| 50〜73 | サモン・タイタン | アウトバースト | SameGcd | 1GCD(Sheet)<br>攻撃: 大地の怒り | Direct | 1体 6.00、3体 4.00、5体 3.60、多数 3.00 | OrderedAttack, PetModifierNotApplied |
| 74〜100 | サモン・タイタン | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 大地の怒り | Direct | 1体 5.00、3体 3.33、5体 3.00、多数 2.50 | OrderedAttack, PetModifierNotApplied |
| 90〜93 | サモン・タイタンII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 大地の怒り | Direct | 1体 6.25、3体 4.17、5体 3.75、多数 3.13 | OrderedAttack, PetModifierNotApplied |
| 94〜100 | サモン・タイタンII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: 大地の怒り | Direct | 1体 6.67、3体 4.44、5体 4.00、多数 3.33 | OrderedAttack, PetModifierNotApplied |
| 45〜49 | サモン・ガルーダ | アウトバースト | SameGcd | 1GCD(Sheet)<br>攻撃: エリアルスラッシュ | Direct | 1.00 | OrderedAttack, PetModifierNotApplied |
| 50〜73 | サモン・ガルーダ | アウトバースト | SameGcd | 1GCD(Sheet)<br>攻撃: エリアルブラスト | Direct | 1体 6.00、3体 4.00、5体 3.60、多数 3.00 | OrderedAttack, PetModifierNotApplied |
| 74〜100 | サモン・ガルーダ | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: エリアルブラスト | Direct | 1体 5.00、3体 3.33、5体 3.00、多数 2.50 | OrderedAttack, PetModifierNotApplied |
| 90〜93 | サモン・ガルーダII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: エリアルブラスト | Direct | 1体 6.25、3体 4.17、5体 3.75、多数 3.13 | OrderedAttack, PetModifierNotApplied |
| 94〜100 | サモン・ガルーダII | トライディザスター | SameGcd | 1GCD(Sheet)<br>攻撃: エリアルブラスト | Direct | 1体 6.67、3体 4.44、5体 4.00、多数 3.33 | OrderedAttack, PetModifierNotApplied |
| 70〜73 | エンキンドル・バハムート | アウトバースト | OffGcd | GCD外<br>攻撃: アク・モーン | Direct | 1体 13.00、3体 8.67、5体 7.80、多数 6.50 | OrderedAttack, PetModifierNotApplied |
| 74〜100 | エンキンドル・バハムート | トライディザスター | OffGcd | GCD外<br>攻撃: アク・モーン | Direct | 1体 10.83、3体 7.22、5体 6.50、多数 5.42 | OrderedAttack, PetModifierNotApplied |
| 80〜100 | エンキンドル・フェニックス | トライディザスター | OffGcd | GCD外<br>攻撃: リヴァレーション | Direct | 1体 10.83、3体 7.22、5体 6.50、多数 5.42 | OrderedAttack, PetModifierNotApplied |
| 100〜100 | エンキンドル・ソルバハムート | トライディザスター | OffGcd | GCD外<br>攻撃: エクソダス | Direct | 1体 12.50、3体 8.33、5体 7.50、多数 6.25 | OrderedAttack, PetModifierNotApplied |
| 70〜73 | アク・モーン | アウトバースト | OffGcd | GCD外 | Direct | 1体 13.00、3体 8.67、5体 7.80、多数 6.50 | PetModifierNotApplied |
| 74〜100 | アク・モーン | トライディザスター | OffGcd | GCD外 | Direct | 1体 10.83、3体 7.22、5体 6.50、多数 5.42 | PetModifierNotApplied |
| 80〜100 | リヴァレーション | トライディザスター | OffGcd | GCD外 | Direct | 1体 10.83、3体 7.22、5体 6.50、多数 5.42 | PetModifierNotApplied |
| 100〜100 | エクソダス | トライディザスター | OffGcd | GCD外 | Direct | 1体 12.50、3体 8.33、5体 7.50、多数 6.25 | PetModifierNotApplied |

## rdm-area(赤魔道士)

- 基準: コンボ rdm-dualcast(範囲の手順の技: ヴァルサンダラ、スキャッター、インパクト、ヴァルエアロラ)
  - Lv18〜21 ヴァルサンダラ → スキャッター → ヴァルサンダラ → スキャッター: 1周 440 ÷ 4GCD = 110
  - Lv22〜65 ヴァルサンダラ → スキャッター → ヴァルエアロラ → スキャッター: 1周 440 ÷ 4GCD = 110
  - Lv66〜73 ヴァルサンダラ → インパクト → ヴァルエアロラ → インパクト: 1周 600 ÷ 4GCD = 150
  - Lv74〜83 ヴァルサンダラ → インパクト → ヴァルエアロラ → インパクト: 1周 640 ÷ 4GCD = 160
  - Lv84〜100 ヴァルサンダラ → インパクト → ヴァルエアロラ → インパクト: 1周 700 ÷ 4GCD = 175
- 根拠: ヴァルサンダラ(またはヴァルエアロラ)の後に、連続魔で詠唱なしになるスキャッター(インパクト)を使う2手。マナの消費や固有のリキャストがなく、繰り返し使える。スキャッターだけでは詠唱が5秒なので、単独では基準にしない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 52〜65 | ムーリネ | 4GCDの平均(110) | SameGcd | 1GCD(Sheet) | Direct | 0.55 |  |
| 66〜73 | ムーリネ | 4GCDの平均(150) | SameGcd | 1GCD(Sheet) | Direct | 0.40 |  |
| 74〜83 | ムーリネ | 4GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 0.38 |  |
| 84〜100 | ムーリネ | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 0.34 |  |
| 52〜65 | エンムーリネ・アン | 4GCDの平均(110) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.97 |  |
| 66〜73 | エンムーリネ・アン | 4GCDの平均(150) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.44 |  |
| 74〜83 | エンムーリネ・アン | 4GCDの平均(160) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.35 |  |
| 84〜100 | エンムーリネ・アン | 4GCDの平均(175) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.24 |  |
| 52〜65 | エンムーリネ・ドゥ(エンムーリネ・アンの後) | 4GCDの平均(110) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 2.12 |  |
| 66〜73 | エンムーリネ・ドゥ(エンムーリネ・アンの後) | 4GCDの平均(150) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.56 |  |
| 74〜83 | エンムーリネ・ドゥ(エンムーリネ・アンの後) | 4GCDの平均(160) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.46 |  |
| 84〜100 | エンムーリネ・ドゥ(エンムーリネ・アンの後) | 4GCDの平均(175) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.33 |  |
| 52〜65 | エンムーリネ・トロワ(エンムーリネ・ドゥの後) | 4GCDの平均(110) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 2.27 |  |
| 66〜73 | エンムーリネ・トロワ(エンムーリネ・ドゥの後) | 4GCDの平均(150) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.67 |  |
| 74〜83 | エンムーリネ・トロワ(エンムーリネ・ドゥの後) | 4GCDの平均(160) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.56 |  |
| 84〜100 | エンムーリネ・トロワ(エンムーリネ・ドゥの後) | 4GCDの平均(175) | GcdIntervalCorrected | 1.5秒 対 2.5秒(Sheet) | Direct | 1.43 |  |
| 56〜65 | コントルシクスト | 4GCDの平均(110) | OffGcd | GCD外 | Direct | 3.45 |  |
| 66〜73 | コントルシクスト | 4GCDの平均(150) | OffGcd | GCD外 | Direct | 2.53 |  |
| 74〜83 | コントルシクスト | 4GCDの平均(160) | OffGcd | GCD外 | Direct | 2.38 |  |
| 84〜93 | コントルシクスト | 4GCDの平均(175) | OffGcd | GCD外 | Direct | 2.17 |  |
| 94〜100 | コントルシクスト | 4GCDの平均(175) | OffGcd | GCD外 | Direct | 2.40 |  |
| 68〜73 | ヴァルフレア | 4GCDの平均(150) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.00、3体 2.53、5体 2.24、多数 1.80 |  |
| 74〜83 | ヴァルフレア | 4GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.75、3体 2.38、5体 2.10、多数 1.69 |  |
| 84〜93 | ヴァルフレア | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.43、3体 2.17、5体 1.92、多数 1.54 |  |
| 94〜100 | ヴァルフレア | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.71、3体 2.35、5体 2.08、多数 1.67 |  |
| 70〜73 | ヴァルホーリー | 4GCDの平均(150) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.00、3体 2.53、5体 2.24、多数 1.80 |  |
| 74〜83 | ヴァルホーリー | 4GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.75、3体 2.38、5体 2.10、多数 1.69 |  |
| 84〜93 | ヴァルホーリー | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.43、3体 2.17、5体 1.92、多数 1.54 |  |
| 94〜100 | ヴァルホーリー | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.71、3体 2.35、5体 2.08、多数 1.67 |  |
| 80〜83 | スコーチ(ヴァルフレア・ヴァルホーリーの後) | 4GCDの平均(160) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.25、3体 2.69、5体 2.38、多数 1.91 |  |
| 84〜93 | スコーチ(ヴァルフレア・ヴァルホーリーの後) | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.89、3体 2.46、5体 2.18、多数 1.75 |  |
| 94〜100 | スコーチ(ヴァルフレア・ヴァルホーリーの後) | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.29、3体 2.71、5体 2.40、多数 1.93 |  |
| 90〜93 | レゾリューション(スコーチの後) | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.29、3体 2.71、5体 2.40、多数 1.93 |  |
| 94〜100 | レゾリューション(スコーチの後) | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 4.86、3体 3.08、5体 2.72、多数 2.19 |  |
| 92〜100 | ブライヤー・クロゼ | 4GCDの平均(175) | OffGcd | GCD外 | Direct | 1体 5.43、3体 3.44、5体 3.04、多数 2.44 |  |
| 96〜100 | ノーブルインパクト | 4GCDの平均(175) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.43、3体 2.17、5体 1.92、多数 1.54 |  |
| 100〜100 | プリフルジェンス | 4GCDの平均(175) | OffGcd | GCD外 | Direct | 1体 6.86、3体 4.34、5体 3.84、多数 3.09 |  |

## pct-area(ピクトマンサー)

- 基準: コンボ pct-triad(範囲の手順の技: レッドファイラ、グリーンエアロラ、ブルーウォタラ)
  - Lv25〜34 レッドファイラ: 120
  - Lv35〜44 レッドファイラ → グリーンエアロラ: 1周 260 ÷ 2GCD = 130
  - Lv45〜73 レッドファイラ → グリーンエアロラ → ブルーウォタラ: 1周 430 ÷ 3GCD = 143.33
  - Lv74〜93 レッドファイラ → グリーンエアロラ → ブルーウォタラ: 1周 510 ÷ 3GCD = 170
  - Lv94〜100 レッドファイラ → グリーンエアロラ → ブルーウォタラ: 1周 600 ÷ 3GCD = 200
- 根拠: レッドファイラ → グリーンエアロラ(Lv35) → ブルーウォタラ(Lv45)。サブトラクティブパレットの効果中でなければ、リソースの消費なしで繰り返し使える範囲魔法の3手。サブトラクティブパレットの3手は、パレットゲージを消費するので基準に含めない

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 60〜73 | シアンブリザラ | 3GCDの平均(143.33) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.43 |  |
| 74〜93 | シアンブリザラ | 3GCDの平均(170) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.47 |  |
| 94〜100 | シアンブリザラ | 3GCDの平均(200) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.36 |  |
| 60〜73 | イエローストンラ(シアンブリザラの後) | 3GCDの平均(143.33) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.53 |  |
| 74〜93 | イエローストンラ(シアンブリザラの後) | 3GCDの平均(170) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.56 |  |
| 94〜100 | イエローストンラ(シアンブリザラの後) | 3GCDの平均(200) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.44 |  |
| 60〜73 | マゼンタサンダラ(イエローストンラの後) | 3GCDの平均(143.33) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.64 |  |
| 74〜93 | マゼンタサンダラ(イエローストンラの後) | 3GCDの平均(170) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.65 |  |
| 94〜100 | マゼンタサンダラ(イエローストンラの後) | 3GCDの平均(200) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1.52 |  |
| 80〜83 | ホワイトホーリー | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.71、3体 1.53、5体 1.30、多数 0.95 |  |
| 84〜93 | ホワイトホーリー | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.94、3体 1.67、5体 1.41、多数 1.03 |  |
| 94〜100 | ホワイトホーリー | 3GCDの平均(200) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.85、3体 1.62、5体 1.37、多数 1.00 |  |
| 90〜93 | ブラックコメット | 3GCDの平均(170) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1体 3.70、3体 2.10、5体 1.78、多数 1.29 |  |
| 94〜100 | ブラックコメット | 3GCDの平均(200) | GcdIntervalCorrected | 3.3秒 対 2.5秒(Sheet) | Direct | 1体 3.56、3体 2.02、5体 1.71、多数 1.25 |  |
| 30〜34 | イマジンポンポン | レッドファイラ | OffGcd | GCD外 | Direct | 1体 3.33、3体 1.78、5体 1.47、多数 1.00 |  |
| 35〜44 | イマジンポンポン | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1体 3.08、3体 1.64、5体 1.35、多数 0.92 |  |
| 45〜53 | イマジンポンポン | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 2.79、3体 1.49、5体 1.23、多数 0.84 |  |
| 54〜73 | イマジンポンポン | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 4.88、3体 2.60、5体 2.15、多数 1.47 |  |
| 74〜83 | イマジンポンポン | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 4.12、3体 2.20、5体 1.81、多数 1.24 |  |
| 84〜93 | イマジンポンポン | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 4.71、3体 2.51、5体 2.07、多数 1.41 |  |
| 94〜100 | イマジンポンポン | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 4.00、3体 2.13、5体 1.76、多数 1.20 |  |
| 30〜34 | イマジンウィング | レッドファイラ | OffGcd | GCD外 | Direct | 1体 3.33、3体 1.78、5体 1.47、多数 1.00 |  |
| 35〜44 | イマジンウィング | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1体 3.08、3体 1.64、5体 1.35、多数 0.92 |  |
| 45〜53 | イマジンウィング | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 2.79、3体 1.49、5体 1.23、多数 0.84 |  |
| 54〜73 | イマジンウィング | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 4.88、3体 2.60、5体 2.15、多数 1.47 |  |
| 74〜83 | イマジンウィング | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 4.12、3体 2.20、5体 1.81、多数 1.24 |  |
| 84〜93 | イマジンウィング | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 4.71、3体 2.51、5体 2.07、多数 1.41 |  |
| 94〜100 | イマジンウィング | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 4.00、3体 2.13、5体 1.76、多数 1.20 |  |
| 96〜100 | イマジンクロー | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 4.00、3体 2.13、5体 1.76、多数 1.20 |  |
| 96〜100 | イマジンファング | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 4.00、3体 2.13、5体 1.76、多数 1.20 |  |
| 30〜34 | モーグリストリーム | レッドファイラ | OffGcd | GCD外 | Direct | 1体 4.17、3体 2.22、5体 1.83、多数 1.25 |  |
| 35〜44 | モーグリストリーム | 2GCDの平均(130) | OffGcd | GCD外 | Direct | 1体 3.85、3体 2.05、5体 1.69、多数 1.15 |  |
| 45〜53 | モーグリストリーム | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 3.49、3体 1.86、5体 1.53、多数 1.05 |  |
| 54〜73 | モーグリストリーム | 3GCDの平均(143.33) | OffGcd | GCD外 | Direct | 1体 5.58、3体 2.98、5体 2.46、多数 1.67 |  |
| 74〜83 | モーグリストリーム | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 4.71、3体 2.51、5体 2.07、多数 1.41 |  |
| 84〜93 | モーグリストリーム | 3GCDの平均(170) | OffGcd | GCD外 | Direct | 1体 5.88、3体 3.14、5体 2.59、多数 1.76 |  |
| 94〜100 | モーグリストリーム | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 5.00、3体 2.67、5体 2.20、多数 1.50 |  |
| 96〜100 | マディーンレトリビューション | 3GCDの平均(200) | OffGcd | GCD外 | Direct | 1体 5.50、3体 2.93、5体 2.42、多数 1.65 |  |
| 50〜53 | ハンマースタンプ | 3GCDの平均(143.33) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.09、3体 1.12、5体 0.92、多数 0.63 | GuaranteedCritical |
| 54〜73 | ハンマースタンプ | 3GCDの平均(143.33) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.93、3体 1.56、5体 1.29、多数 0.88 | GuaranteedCritical |
| 74〜83 | ハンマースタンプ | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.94、3体 1.57、5体 1.29、多数 0.88 | GuaranteedCritical |
| 84〜93 | ハンマースタンプ | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.18、3体 1.69、5体 1.40、多数 0.95 | GuaranteedCritical |
| 94〜100 | ハンマースタンプ | 3GCDの平均(200) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.80、3体 1.49、5体 1.23、多数 0.84 | GuaranteedCritical |
| 86〜93 | ハンマーブラッシュ(ハンマースタンプの後) | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.29、3体 1.76、5体 1.45、多数 0.99 | GuaranteedCritical |
| 94〜100 | ハンマーブラッシュ(ハンマースタンプの後) | 3GCDの平均(200) | SameGcd | 1GCD(Sheet) | Direct | 1体 2.90、3体 1.55、5体 1.28、多数 0.87 | GuaranteedCritical |
| 86〜93 | ハンマーポリッシュ(ハンマーブラッシュの後) | 3GCDの平均(170) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.41、3体 1.82、5体 1.50、多数 1.02 | GuaranteedCritical |
| 94〜100 | ハンマーポリッシュ(ハンマーブラッシュの後) | 3GCDの平均(200) | SameGcd | 1GCD(Sheet) | Direct | 1体 3.00、3体 1.60、5体 1.32、多数 0.90 | GuaranteedCritical |
| 100〜100 | スタープリズム | 3GCDの平均(200) | SameGcd | 1GCD(Sheet) | Direct | 1体 5.50、3体 2.93、5体 2.42、多数 1.65 |  |
| 92〜93 | レインボードリップ | 3GCDの平均(170) | GcdIntervalCorrected | 6秒 対 2.5秒(Sheet) | Direct | 1体 2.45、3体 1.06、5体 0.78、多数 0.37 | ShortenedByState |
| 94〜100 | レインボードリップ | 3GCDの平均(200) | GcdIntervalCorrected | 6秒 対 2.5秒(Sheet) | Direct | 1体 2.08、3体 0.90、5体 0.67、多数 0.31 | ShortenedByState |

## blm-astral-fire(黒魔道士)

- 基準: ファイラ → ハイファイラ
  - Lv18〜81 ファイラ: 80
  - Lv82〜100 ハイファイラ: 100
- 属性状態: Astral Fire。最大スタックでの補正: Lv1〜 1スタック 火×1.4 氷×0.9、Lv20〜 2スタック 火×1.6 氷×0.8、Lv35〜 3スタック 火×1.8 氷×0.7(Ice の詠唱は半分)
- 補正の出典: 特性「極性マスタリー」「極性マスタリーII」「極性マスタリーIII」の説明文(ゲームデータ 2026.11.25、公式ジョブガイドと一致)。雷属性と無属性の補正は書かれていない
- 根拠: ファイラ(Lv18)とハイファイラ(Lv82、上位)は、アストラルファイア中に固有のリキャストや特別な資源なしで使える火属性の範囲魔法(消費は MP)。フレアは MP をすべて消費し、フレアスターはアストラルソウルを使うので基準にしない。The Balance の手順(パッチ7.4)は、Lv50〜57 では1回だけ使い、Lv58 以上では省くので、比較用の基準

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 50〜81 | フレア | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1.8 対 ×1.8、詠唱 2秒 対 3秒 | Direct | 1体 3.60、3体 2.88、5体 2.74、多数 2.52 | CastLongerThanGcd, ResourceNotIncluded |
| 82〜100 | フレア | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1.8 対 ×1.8、詠唱 2秒 対 3秒 | Direct | 1体 2.88、3体 2.30、5体 2.19、多数 2.02 | CastLongerThanGcd, ResourceNotIncluded |
| 100〜100 | フレアスター | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1.8 対 ×1.8、詠唱 2秒 対 3秒 | Direct | 1体 6.00、3体 3.40、5体 2.88、多数 2.10 | CastLongerThanGcd, ResourceNotIncluded |
| 70〜79 | ファウル | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 2秒 対 3秒 | Direct | 3スタック: 1体 5.00、3体 4.17、5体 4.00、多数 3.75<br>2スタック: 1体 5.63、3体 4.69、5体 4.50、多数 4.22<br>1スタック: 1体 6.43、3体 5.36、5体 5.14、多数 4.82 | CastLongerThanGcd, StackDependent, ResourceNotIncluded |
| 80〜81 | ファウル | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | Direct | 3スタック: 1体 5.00、3体 4.17、5体 4.00、多数 3.75<br>2スタック: 1体 5.63、3体 4.69、5体 4.50、多数 4.22<br>1スタック: 1体 6.43、3体 5.36、5体 5.14、多数 4.82 | CastLongerThanGcd, StackDependent, ResourceNotIncluded |
| 82〜100 | ファウル | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | Direct | 3スタック: 1体 4.00、3体 3.33、5体 3.20、多数 3.00<br>2スタック: 1体 4.50、3体 3.75、5体 3.60、多数 3.38<br>1スタック: 1体 5.14、3体 4.29、5体 4.11、多数 3.86 | CastLongerThanGcd, StackDependent, ResourceNotIncluded |
| 26〜34 | サンダラ | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.6、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 2スタック: 0.56 / 2.25<br>1スタック: 0.64 / 2.57 | CastLongerThanGcd, DamageOverTimeNotActionTime, TicksAssumed, StackDependent, ResourceNotIncluded |
| 35〜63 | サンダラ | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 3スタック: 0.50 / 2.00<br>2スタック: 0.56 / 2.25<br>1スタック: 0.64 / 2.57 | CastLongerThanGcd, DamageOverTimeNotActionTime, TicksAssumed, StackDependent, ResourceNotIncluded |
| 64〜81 | サンダジャ | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 3スタック: 0.67 / 2.71<br>2スタック: 0.75 / 3.05<br>1スタック: 0.86 / 3.48 | CastLongerThanGcd, DamageOverTimeNotActionTime, TicksAssumed, StackDependent, ResourceNotIncluded |
| 82〜91 | サンダジャ | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 3スタック: 0.53 / 2.17<br>2スタック: 0.60 / 2.44<br>1スタック: 0.69 / 2.79 | CastLongerThanGcd, DamageOverTimeNotActionTime, TicksAssumed, StackDependent, ResourceNotIncluded |
| 92〜100 | ハイサンダラ | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1.8、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 3スタック: 0.67 / 2.80<br>2スタック: 0.75 / 3.15<br>1スタック: 0.86 / 3.60 | CastLongerThanGcd, DamageOverTimeNotActionTime, TicksAssumed, StackDependent, ResourceNotIncluded |
| 18〜19 | ブリザラ | ファイラ | SameGcd | 1GCD(Sheet)<br>補正 ×0.9 対 ×1.4、詠唱 3秒 対 3秒 | Direct | 0.64 | CastLongerThanGcd, ChangesState, ResourceNotIncluded |
| 20〜34 | ブリザラ | ファイラ | SameGcd | 1GCD(Sheet)<br>補正 ×0.8 対 ×1.6、詠唱 3秒 対 3秒 | Direct | 2スタック: 0.50<br>1スタック: 0.64 | CastLongerThanGcd, ChangesState, StackDependent, ResourceNotIncluded |
| 35〜81 | ブリザラ | ファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×0.7 対 ×1.8、詠唱 1.5秒 対 3秒 | Direct | 3スタック: 0.47<br>2スタック: 0.50<br>1スタック: 0.64 | CastLongerThanGcd, ChangesState, StackDependent, ResourceNotIncluded |
| 82〜100 | ハイブリザラ | ハイファイラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×0.7 対 ×1.8、詠唱 1.5秒 対 3秒 | Direct | 3スタック: 0.47<br>2スタック: 0.50<br>1スタック: 0.64 | CastLongerThanGcd, ChangesState, StackDependent, ResourceNotIncluded |

## blm-umbral-ice(黒魔道士)

- 基準: ブリザラ → フリーズ
  - Lv12〜39 ブリザラ: 80
  - Lv40〜100 フリーズ: 120
- 属性状態: Umbral Ice。最大スタックでの補正: Lv1〜 1スタック 火×0.9 氷×1、Lv20〜 2スタック 火×0.8 氷×1、Lv35〜 3スタック 火×0.7 氷×1(Fire の詠唱は半分)
- 補正の出典: 特性「極性マスタリー」「極性マスタリーII」「極性マスタリーIII」の説明文(ゲームデータ 2026.11.25、公式ジョブガイドと一致)。氷属性の威力の補正は書かれていない
- 根拠: アンブラルブリザード中は氷属性魔法の消費 MP が 0 なので、フリーズ(Lv40)は繰り返し使える。The Balance の手順(パッチ7.4)でも、Lv40 以上のアンブラルブリザード中の範囲魔法。習得前(Lv12〜39)はブリザラ

| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |
|---|---|---|---|---|---|---|---|
| 70〜79 | ファウル | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×1 対 ×1、詠唱 2秒 対 2秒 | Direct | 1体 5.00、3体 4.17、5体 4.00、多数 3.75 | ResourceNotIncluded |
| 80〜100 | ファウル | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×1 対 ×1、詠唱 0秒 対 2秒 | Direct | 1体 5.00、3体 4.17、5体 4.00、多数 3.75 | ResourceNotIncluded |
| 26〜39 | サンダラ | ブリザラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×1 対 ×1、詠唱 0秒 対 3秒 | ImpactOnly<br>FullDuration | 0.90<br>3.60 | CastLongerThanGcd, ResourceNotIncluded, DamageOverTimeNotActionTime, TicksAssumed |
| 40〜63 | サンダラ | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×1 対 ×1、詠唱 0秒 対 2秒 | ImpactOnly<br>FullDuration | 0.50<br>2.00 | ResourceNotIncluded, DamageOverTimeNotActionTime, TicksAssumed |
| 64〜91 | サンダジャ | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×1 対 ×1、詠唱 0秒 対 2秒 | ImpactOnly<br>FullDuration | 0.67<br>2.71 | ResourceNotIncluded, DamageOverTimeNotActionTime, TicksAssumed |
| 92〜100 | ハイサンダラ | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×1 対 ×1、詠唱 0秒 対 2秒 | ImpactOnly<br>FullDuration | 0.83<br>3.50 | ResourceNotIncluded, DamageOverTimeNotActionTime, TicksAssumed |
| 40〜81 | ブリザラ | フリーズ | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet)<br>補正 ×1 対 ×1、詠唱 3秒 対 2秒 | Direct | 0.56 | CastLongerThanGcd, ResourceNotIncluded |
| 82〜100 | ハイブリザラ | フリーズ | GcdIntervalCorrected | 3秒 対 2.5秒(Sheet)<br>補正 ×1 対 ×1、詠唱 3秒 対 2秒 | Direct | 0.69 | CastLongerThanGcd, ResourceNotIncluded |
| 18〜19 | ファイラ | ブリザラ | SameGcd | 1GCD(Sheet)<br>補正 ×0.9 対 ×1、詠唱 3秒 対 3秒 | Direct | 0.90 | CastLongerThanGcd, ChangesState, ResourceNotIncluded |
| 20〜34 | ファイラ | ブリザラ | SameGcd | 1GCD(Sheet)<br>補正 ×0.8 対 ×1、詠唱 3秒 対 3秒 | Direct | 2スタック: 0.80<br>1スタック: 0.90 | CastLongerThanGcd, ChangesState, StackDependent, ResourceNotIncluded |
| 35〜39 | ファイラ | ブリザラ | GcdIntervalCorrected | 2.5秒 対 3秒(Sheet)<br>補正 ×0.7 対 ×1、詠唱 1.5秒 対 3秒 | Direct | 3スタック: 0.84<br>2スタック: 0.80<br>1スタック: 0.90 | CastLongerThanGcd, ChangesState, StackDependent, ResourceNotIncluded |
| 40〜81 | ファイラ | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×0.7 対 ×1、詠唱 1.5秒 対 2秒 | Direct | 3スタック: 0.47<br>2スタック: 0.44<br>1スタック: 0.50 | ChangesState, StackDependent, ResourceNotIncluded |
| 82〜100 | ハイファイラ | フリーズ | SameGcd | 1GCD(Sheet)<br>補正 ×0.7 対 ×1、詠唱 1.5秒 対 2秒 | Direct | 3スタック: 0.58<br>2スタック: 0.56<br>1スタック: 0.63 | ChangesState, StackDependent, ResourceNotIncluded |
