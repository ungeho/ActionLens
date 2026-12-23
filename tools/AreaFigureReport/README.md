# AreaFigureReport

範囲の図形の見本(SVG)と、図形の種類ごとの件数を出力するツール。プラグインと同じ生成・描画処理を使う。ゲームデータは読まず、`ActionAreaReport` と `ActionEffectReport` の出力を入力にする。

```powershell
dotnet run --project tools/AreaFigureReport -- docs/data/action_areas_2026.11.25.json docs/data/action_effects_2026.11.25.json docs/data/area_figures_2026.11.25.svg docs/data/area_figure_sizes_2026.11.25.svg docs/data/area_previews_2026.11.25.svg docs/data/world_previews_2026.11.25.svg
```

| 引数 | 内容 |
|---|---|
| 3番目 | 図形の見本。左は拡大、右は UI 倍率 100% の大きさ |
| 4番目(省略可) | 複雑な図形を、UI 倍率 60〜200% の大きさと、色を除いた明るさだけで並べた比較。1 倍で表示して点検する |
| 5番目(省略可) | [範囲プレビュー](../../docs/範囲プレビュー.md)の見本(日本語。文字の幅は概算) |
| 6番目(省略可) | [ワールド表示](../../docs/ワールド上の範囲表示.md)の見本。平らな地面と仮のカメラで投影する。**ゲーム内の画面ではない** |

図形の生成や描画、効果の分類を変えたら、実行して見本を更新する。`docs/data/area_figure_sizes_before_2026.11.25.svg` は、2026-12-23 の改善の前の記録なので上書きしない。
