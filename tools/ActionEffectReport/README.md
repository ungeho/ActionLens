# ActionEffectReport

全戦闘ジョブの PvE アクションについて、範囲ごとの効果の種類と分類(図形の色)を出力する読み取り専用ツール。対象アクションの一覧は `ActionAreaReport` の出力から読むので、先に実行しておく。

```powershell
$env:FFXIV_SQPACK = '<ゲームのインストール先>\game\sqpack'
```

```powershell
dotnet run --project tools/ActionEffectReport -- docs/data
```

| 出力 | 内容 |
|---|---|
| `action_effects_<バージョン>.json` | 範囲ごとの効果、受ける側、決め方、外した効果と理由、後続アクション、見つけたすべての効果(schemaVersion 2) |
| `action_effects_summary_<バージョン>.md` | 件数、ジョブ別、複合効果、対応データ、後続アクション、MP と固有リソース、移動、敵視と防御系、意図して専用の表示を付けないもの、未分類、外した効果、レベルによる変化 |
| `effect_samples_source_<バージョン>.json` | 自動テスト用の、代表的なアクションの生データ。公式の説明文を含むので、`local-data/<バージョン>/` に書く |

`src/ActionLens.Core/Data/range-effects.json` の名称、範囲のキー、根拠の効果、後続アクションの ID と根拠の文言がゲームデータと合わないか、根拠の文言が後続の名称にも説明文にもつながらなければ、終了コード 1 を返す。

`docs/data/action_effects_changes_2026.11.25.md` は、分類の規則を改めたときの差分の記録で、このツールの出力ではない。

ゲームが更新されたら、実行して前のバージョンの結果と差分を比べる。自動テストが参照する JSON のファイル名は `tests/ActionLens.Core.Tests/EffectTests.cs` にある。

集計の中の公式の説明文は、出力先には8語以上続く部分を省いて書く。省かない版は `local-data/<バージョン>/full/` に書く([PublicTestData](../PublicTestData/README.md))。
