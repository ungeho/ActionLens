## 日本語

### 新しい機能

- **継続効果の速度補正**: 継続ダメージ・継続回復の Tooltip に、現在のスキルスピード・スペルスピードを反映した「速度補正後の相当威力」「速度補正後の相当回復力」と、補正の率を追加しました。補正は継続の分だけに掛け、着弾の分には掛けません。これまでの「合計威力」「合計回復力」は変わりません。
- 設定の「表示内容」タブに、この表示を切り替える項目を追加しました(初期状態は表示)。

### 変更

- 推定回復量、回復量シミュレーション、プロファイルの比較も、Tooltip と同じ速度補正を使うようにそろえました。
- タンクなど物理職の継続回復(オーロラなど)の推定に使う能力値を、スキルスピードからスペルスピードに変えました。公式の説明に基づく**暫定**の扱いです。スキルスピードを上げた装備では、推定回復量が以前より少し小さくなります。
- 今のジョブやレベルで使えない技では、推定回復量を出さないようにしました。

### 表示の意味

- **計算保留**: 補正の有無か、効く能力値が未検証です。「補正がない」という意味ではありません。物理職のアビリティの継続ダメージ(ソルトアース、土遁の術、サークル・オブ・ドゥームなど)、構え中の効果、一部のペットの技が対象です。
- **暫定**: 仮の規則で計算した値です。物理職の継続回復が対象です。

> [!IMPORTANT]
> **実験的な機能と、未検証の数値を含みます。**
> - 相当威力・相当回復力は、威力に直した目安です。実際のダメージや回復量ではありません。威力の比較は説明文による理論値で、速度補正を含みません。
> - 回復量・バリア量は推定値です。一部の寸法・遅延・係数は未検証で、画面に印か注記が付きます。
> - ワールド表示の「地形に沿って描く（実験的）」(Direct3D 11)は、基本の動作だけをゲーム内で確認しました。初期状態は無効で、環境によってはゲームが不安定になるおそれがあります。

更新は、ゲーム内の `/xlplugins` から行えます。

## English

### New

- **Speed adjustment for effects over time**: tooltips for damage and healing over time now show the "Speed-adjusted potency" or "Speed-adjusted cure potency" for your current Skill Speed or Spell Speed, with the percentage gained. Only the part over time is adjusted, not the initial hit. The existing totals are unchanged.
- A new option in the settings turns this on or off (on by default).

### Changed

- Estimated healing, the healing simulator and profile comparisons now use the same speed adjustment as the tooltips.
- Estimated healing over time for tanks and other physical jobs (such as Aurora) now uses Spell Speed instead of Skill Speed. This follows the official attribute descriptions and is **provisional**. With Skill Speed gear, the estimate is slightly lower than before.
- Estimated healing is no longer shown for actions your current job or level cannot use.

### What the labels mean

- **On hold**: it is unverified whether, or by which attribute, the action is adjusted. It does not mean there is no adjustment. This applies to damage over time from physical jobs' abilities (Salted Earth, Doton, Circle of Scorn and others), channeled effects and some pet actions.
- **Provisional**: calculated with a tentative rule. This applies to healing over time from physical jobs.

> [!IMPORTANT]
> **This release contains an experimental feature and unverified values.**
> - Speed-adjusted potency is a potency equivalent, not actual damage or healing. Potency comparisons are theoretical and do not include the speed adjustment.
> - Healing and barrier amounts are estimates. Some sizes, timings and coefficients are unverified and marked as such.
> - Only the basic behavior of the Direct3D 11 terrain-following overlay has been checked in game. It is off by default, and it may make the game unstable in some environments.

Update from `/xlplugins` in game.
