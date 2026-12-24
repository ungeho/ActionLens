## 日本語

### 修正

- 設定画面で切り替えたチェックボックスが、正しく保存されないことがある不具合を修正しました。最後に変えた項目が、ゲームやプラグインの再起動後に元の状態へ戻ることがありました。v0.1.0 と v0.2.0 の両方が対象です。

保存済みの設定は、そのまま引き継がれます。以前に変えた項目が元に戻っていた場合は、更新後にもう一度設定してください。

> [!IMPORTANT]
> **実験的な機能と、未検証の数値を含みます。** この版で変わったところはありません。
> - 相当威力・相当回復力は、威力に直した目安です。実際のダメージや回復量ではありません。威力の比較は説明文による理論値で、速度補正を含みません。
> - 回復量・バリア量は推定値です。一部の寸法・遅延・係数は未検証で、画面に印か注記が付きます。速度補正の「計算保留」「暫定」の扱いも、v0.2.0 と同じです。
> - ワールド表示の「地形に沿って描く（実験的）」(Direct3D 11)は、基本の動作だけをゲーム内で確認しました。初期状態は無効で、環境によってはゲームが不安定になるおそれがあります。

更新は、ゲーム内の `/xlplugins` から行えます。

## English

### Fixed

- Fixed checkboxes in the settings window not always being saved. The last option you changed could return to its previous state after restarting the game or the plugin. This affected both v0.1.0 and v0.2.0.

Your saved settings are kept. If an option you changed earlier had reverted, please set it again after updating.

> [!IMPORTANT]
> **This release contains an experimental feature and unverified values.** Nothing here has changed in this version.
> - Speed-adjusted potency is a potency equivalent, not actual damage or healing. Potency comparisons are theoretical and do not include the speed adjustment.
> - Healing and barrier amounts are estimates. Some sizes, timings and coefficients are unverified and marked as such. The "On hold" and "Provisional" speed adjustments are the same as in v0.2.0.
> - Only the basic behavior of the Direct3D 11 terrain-following overlay has been checked in game. It is off by default, and it may make the game unstable in some environments.

Update from `/xlplugins` in game.
