# ActionPotencyReport

全戦闘ジョブの PvE アクションの説明文を ActionLens.Core で解析し、結果を出力する読み取り専用ツール。

対象アクションは `ActionAreaReport` の出力から読む。**先に `ActionAreaReport` を実行する。**

```powershell
$env:FFXIV_SQPACK = '<ゲームのインストール先>\game\sqpack'
```

```powershell
dotnet run --project tools/ActionPotencyReport -- docs/data
```

| 出力 | 内容 |
|---|---|
| `action_potency_<バージョン>.json` | レベル100で構造化した値と、解釈できない行。1アクション1行 |
| `action_potency_summary_<バージョン>.md` | 全体とジョブ別の件数、条件と減衰の種類、未対応の一覧、日英の照合、比較ルールのレベルごとの結果 |
| `combo_summary_<バージョン>.md` | コンボどうしの比較。ジョブごとの対応、手順、得られるもの、レベルごとの変化、漏れの検査 |
| `whm_potency_source_<バージョン>.json` | 白魔道士のアクションの生データ。自動テストが使う。ほかの `*_source_*` と同じく公式の説明文を含むので、`local-data/<バージョン>/` に書く |

構造化済みのアクションで日英の数値が食い違う場合や、比較ルールに問題がある場合は、終了コード 1 を返す。

集計の中の公式の説明文は、出力先には8語以上続く部分を省いて書く。省かない版は `local-data/<バージョン>/full/` に書く([PublicTestData](../PublicTestData/README.md))。
