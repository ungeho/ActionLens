# ActionTimingReport

着弾遅延と、移動スキルの移動開始・完了をローカルで集計する読み取り専用ツール。通信はしない。背景と手順は[着弾遅延の計測](../../docs/着弾遅延の計測.md)を参照。

## プラグインの計測結果

```powershell
dotnet run --project tools/ActionTimingReport
```

`%APPDATA%\XIVLauncher\pluginConfigs\ActionLens\measurements` のすべての `timing-*.json` を読み、`verification-logs/timing-<日時>/` に書き出す(Git の対象外)。前の結果は上書きしない。

| 出力 | 内容 |
|---|---|
| `summary.md` | アクションと距離(5m ごと)別の中央値、最小、最大、件数、除外した件数と理由、EffectResult の診断。移動スキルがあれば、距離ごとの集計と1回ごとの表([移動スキルの計測](../../docs/移動スキルの計測.md)) |
| `measurements.csv` | 1行が、1回の使用の1体分 |

## ACT のログ

```powershell
dotnet run --project tools/ActionTimingReport -- --act
```

`Network_*.log` をすべて読み、アクションの行(21・22)から EffectResult の行(37)までの時間を集計する。保存先の決め方は [ActLogReport](../ActLogReport/README.md) と同じ。名前、キャラクターの ID、座標は出力しない。

| 引数 | 内容 |
|---|---|
| `<ファイル>` | 読むファイル。省略すると保存先のすべて |
| `--folder <フォルダー>` | 読むフォルダー |
| `--all <データのフォルダー>` | ACT のログから、`action_areas_*.json` にある全アクションを集計し、同じフォルダーに `action_delays_*`(JSON、集計、ジョブ別の候補)を書き出す。ジョブ名を読むため、環境変数 `FFXIV_SQPACK` に `game\sqpack` を設定する |
| `--adopt <データのフォルダー>` | `--all` の結果のうち固定値の候補だけを、プラグインに組み込むデータ(`src/ActionLens.Core/Data/application-delays.json`)に書き出す。結果を確かめてから、リポジトリのルートで実行する。前の値から周期の数が変わった技を示す |
| `--adopt-movement <データのフォルダー>` | 指定した計測結果から、停止位置を確かめたタンクの接近技5つの値を、プラグインに組み込むデータ(`src/ActionLens.Core/Data/movement-timings.json`)に書き出す。結果を確かめてから、リポジトリのルートで実行する。停止位置が外縁から0.5m手前(±0.05m)でない技や、対象の大きさが1種類だけの技があれば書き出さない |
| `--defense <データのフォルダー>` | ACT のログから、防御技の効果が付く時刻と、敵の攻撃への反映を集計し、同じフォルダーに `defense_timing_*`(JSON と表)を書き出す([防御技の効果適用タイミング](../../docs/防御技の効果適用タイミング.md)) |
| `--border` | ACT のログから、自分が受けた詠唱のある敵の攻撃を1回ずつ並べ、防御の効果が付いた時刻を、攻撃の詠唱の完了・ActionEffect・着弾(EffectResult)と比べる。ダメージ、HP の減り、バリア残量も出す。`--enemy-action <ID,...>` で攻撃を絞れる。結果は `--out`(既定は `verification-logs`)に `border-*.md` として書き出す。名前とキャラクターの ID は出さない([防御技の効果適用タイミング](../../docs/防御技の効果適用タイミング.md) 第12章) |
| `--adopt-defense <データのフォルダー>` | `--defense` の結果から、防御効果が付く時点(3回以上の記録がある技)を、プラグインに組み込むデータ(`src/ActionLens.Core/Data/defense-onsets.json`)に書き出す。状態の名前と説明文を読むため `FFXIV_SQPACK` を設定する。押してから ActionEffect までの値は、プラグインの計測結果(省略すると保存先のすべて)から求める。結果を確かめてから、リポジトリのルートで実行する |
| `--countdown` | ACT のログから、カウントダウン、攻撃、戦闘状態の時刻を並べ、`countdown.md` に書き出す([入力タイミングの調査](../../docs/入力タイミングの調査.md)) |
| `--compare <ログ>` | プラグインの計測結果を、同じ時間の ACT のログと通し番号で照合する。カウントダウンの記録があれば、それも比べる |
| `--action 46,24` | ACT のログで調べるアクションの ID。省略するとタンクの遠隔攻撃4つ |
| `--out <フォルダー>` | 出力先の親 |

- ACT の時刻は、サーバーが送信フレームに付けた時刻で、約44.4ms の刻み。プラグインの計測とは基準が違うので、値を混ぜて集計しない。
- ばらつきが小さくても、分解能は約44ms。「周期の数」の列で確かめる。
