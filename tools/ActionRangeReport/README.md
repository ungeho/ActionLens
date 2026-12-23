# ActionRangeReport

アクションの射程の生の値と、主武器のデータから予想される値を集計する読み取り専用ツール。`ActionAreaReport` の出力から対象のアクションを決めるので、先にそちらを実行する。

```powershell
$env:FFXIV_SQPACK = '<ゲームのインストール先>\game\sqpack'
```

```powershell
dotnet run --project tools/ActionRangeReport -- docs/data
```

| 出力 | 内容 |
|---|---|
| `action_ranges_<バージョン>.json` | アクションごとの生の Range、根拠、予想される射程 |
| `action_ranges_summary_<バージョン>.md` | Range 別の件数、Range -1 のジョブ別一覧、同名で射程の違うアクション |

ジョブの主武器の射程が1つに決まらないなどの問題があれば、終了コード 1 を返す。予想値は確認用で、プラグインは使わない。
