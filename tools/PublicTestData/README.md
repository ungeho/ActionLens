# PublicTestData

公開用のテストデータを作る。原文が残っていないかの検査もする。

## 公開用のテストデータ

公式の説明文を短くしたものではない。次の2つから、テストのときに説明文を組み立てる。

| | 場所 | 内容 |
|---|---|---|
| 構造化データ | `tests/ActionLens.Core.Tests/Data/test_actions_<版>.json` | 技ごとの、行の並び。1行は、文型の番号、名前、数値、見出し、表示するジョブとレベルだけ。文は入らない |
| 自作の文型 | [tools/Shared/TestDescriptionTemplates.cs](../Shared/TestDescriptionTemplates.cs) | 解析の規則ごとに書いた文。`{1}` に数値、`{A}` に名前を入れる。多くの技で使い回す |

例(ホーリー):

| | 英語 | 日本語 |
|---|---|---|
| 構造化データ | `damage.around`、名前 `unaspected`、数値 `140` | `ja.damage`、数値 `140` |
| 組み立てた文 | Deals unaspected damage on all the nearby enemies with a potency of 140. | 試し打ちの威力は次のとおり。威力：140 |

ジョブとレベルで変わる値は、ゲームと同じ条件分岐の形にするので、分岐の評価もテストできる。

- 解析が照合する短い決まり文句(「with a potency of」「Can only be executed while under the effect of」など)、技と状態の名前、数値は、文型と構造化データに残る。ないと解析できない。
- 解析に関係のない行は、棚、天気、お茶などの無関係な文(`noise.*`)にする。原文の行は残らない。
- 日本語は、日英の数値の照合に使う値(威力、回復力、2体目以降の割合)だけを取り出し、自作の文に入れる。

## 作り方

`PublicTestData` は、手元の説明文(リポジトリには入れない)の行ごとに、解析の結果が同じになる文型と、名前・数値の組を探す。原文は、結果を比べるためだけに使い、書き出さない。

比べる結果: 威力・回復力・条件・減衰、効果の分類と範囲への割り当て、継続効果、移動、コンボ・比較・相対威力の規則が照合する行と条件、日英の数値の照合。行ごとに比べた後、技の全体でも、分岐の境目のレベルと関係するジョブのすべてで比べる。

```powershell
# 1. 実データを作る(出力は local-data/<版>/。ACTIONLENS_LOCAL_DATA で変えられる)
$env:FFXIV_SQPACK = '<ゲームのフォルダー>\game\sqpack'
dotnet run --project tools/ActionPotencyReport -- docs/data
dotnet run --project tools/ActionEffectReport -- docs/data

# 2. 構造化データを作る(1分ほど。同じ入力なら、同じファイルになる)
dotnet run -c Release --project tools/PublicTestData -- local-data/2026.11.25 tests/ActionLens.Core.Tests/Data/test_actions_2026.11.25.json

# 3. 原文が残っていないかを調べる
dotnet run -c Release --project tools/PublicTestData -- check local-data/2026.11.25/official_texts.txt .

# 4. 両方のデータで、同じテストを行う
dotnet test tests/ActionLens.Core.Tests
$env:ACTIONLENS_LOCAL_DATA = (Resolve-Path local-data/2026.11.25).Path
dotnet test tests/ActionLens.Core.Tests
```

説明文の解析か、規則のデータを変えたら、1〜4 をやり直す。

### 文型を追加する

2 は、合う文型がない行と、結果が違う技を表示し、0 件でなければ失敗する。

1. 表示された行について、足りない解析結果を見る。文型の候補と比べるには `explain` を使う。違う項目だけが表示される。

   ```powershell
   dotnet run -c Release --project tools/PublicTestData -- explain local-data/2026.11.25 "<実データの1行>" "<文型から作った1行>"
   ```

2. `TestDescriptionTemplates.cs` に、自分の言葉で文を書く。原文の語順や言い回しをまねず、解析が照合する語だけを使う。
3. もう一度 2 を行う。

組み立てた後の説明文を目で見るには `render` を使う(出力はリポジトリに入れない)。

```powershell
dotnet run -c Release --project tools/PublicTestData -- render tests/ActionLens.Core.Tests/Data/test_actions_2026.11.25.json local-data/rendered
```

## 制約

- 文型は、**今の解析と規則**で結果が同じになるように選ばれる。解析に新しい式を加えたとき、作り直すまでは、その式に当たる語が公開用のデータにないことがある。
- 実際の文の言い回しの多様さは再現しない。公開用のデータで通っても、実際の文で正しく読めることの証明にはならない。解析を変えたときは、必ず手元の実データでも確かめる。
- 関係のない文による誤読は、`DescriptionNoiseTests` が、全 800 件に自作の文を加えて調べる。ゲームの実際の文での誤読は、手元の実データで調べる。
- 開発者表示の「解析前」「評価後」の文は、実データと違う。通常表示と詳細表示は同じ。
- 構造化データを作るには、ゲームのデータが要る。テストを動かすだけなら要らない。
- 決まり文句に名前が続くと、組み立てた文は原文の1文と同じになることがある(「Can only be executed while under the effect of <状態名>」など)。

## 検査

`check` は、アクション・特性・ステータスの説明文(日本語・英語の全件)と続けて一致する部分を数える。英語は15語、日本語は24文字を超えるものを失敗にする。数値の違いは区別しない。上限は、決まり文句を許すための目安で、著作権上の基準ではない。
