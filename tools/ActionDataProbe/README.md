# ActionDataProbe

ゲームデータ(sqpack)を Lumina で読み取り専用で開き、Action 関連のシートを調べるための調査用コンソールアプリ。

- ゲームへの書き込みやゲームプロセスへの接続はしない。
- Lumina は XIVLauncher の dev フォルダにあるものを参照する。

## 実行方法

```powershell
$env:FFXIV_SQPACK = '<ゲームのインストール先>\game\sqpack'
dotnet run -- <コマンド> [引数]
```

## コマンド

| コマンド | 内容 |
|---|---|
| `sheets [部分一致]` | Lumina.Excel の生成済みシート名を一覧表示する |
| `props <シート名>` | シートの列(プロパティ)と型を表示する |
| `count` | ジョブごとのプレイヤーアクション数と、CastType の分布を表示する |
| `hist` | CastType × TargetArea × Range種別の分布を、代表例付きで表示する |
| `job <ClassJobId...>` | 指定ジョブのアクションの主要列を表示する(例: `job 6 24`) |
| `ids <ActionId...>` | 指定アクションの列と、説明文のマクロ文字列(日本語/英語)を表示する |
| `find <名前>` | 日本語名または英語名でアクションを検索する |
| `trait <ClassJobId...>` | 特性の一覧と、説明文のマクロを表示する |
| `indir [ClassJobId...]` | ActionIndirection の一覧を表示する |
| `combo` | ActionComboRoute の一覧を表示する |
| `replace` | ReplaceAction の一覧を表示する |
| `evalstat` | 説明文マクロの評価器が、戦闘職の全アクションでどこまで評価できるかを集計する |
| `eval <ClassJobId> <Lv> <ActionId...>` | 指定したジョブとレベルで説明文を評価する |
| `grepdesc <正規表現>` | 英語の説明文マクロを検索する |

`Eval.cs` は、`<if([gnumN op V],a,b)>` 形式のマクロだけを扱う最小限の評価器。

- `gnum68` は ClassJob ID、`gnum72` はレベルとして扱う。
- それ以外のマクロは評価せず、未対応のものとして記録する。
