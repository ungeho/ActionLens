# ActionAreaReport

全戦闘ジョブの PvE アクションを ActionLens.Core で分類し、結果を出力する読み取り専用ツール。

```powershell
$env:FFXIV_SQPACK = '<ゲームのインストール先>\game\sqpack'
```

```powershell
dotnet run --project tools/ActionAreaReport -- docs/data
```

| 出力 | 内容 |
|---|---|
| `action_areas_<バージョン>.json` | 生の値、補正前の分類、最終結果。ID 順に1アクション1行 |
| `action_areas_summary_<バージョン>.md` | 全体とジョブ別の件数、分類済み以外の一覧、説明文との照合結果 |

補正データに問題(名称の不一致、前提の変化、矛盾など)があれば、終了コード 1 を返す。

ゲームが更新されたら、実行して前のバージョンの JSON と差分を比べる。自動テストが参照する JSON のファイル名は `tests/ActionLens.Core.Tests/AreaTestData.cs` にある。
