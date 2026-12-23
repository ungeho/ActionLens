# 第三者のソフトウェアと参考資料

ActionLens は AGPL-3.0-or-later で配布する([LICENSE](LICENSE))。

## 実行時に利用するもの(ActionLens には同梱しない)

以下は Dalamud が実行時に提供する。ActionLens の配布物(zip)には含まれない。

| 名称 | ライセンス | 用途 |
|---|---|---|
| [Dalamud](https://github.com/goatcorp/Dalamud) | AGPL-3.0 | プラグイン基盤、各種サービス |
| [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs) | MIT | ゲーム内部構造体(AgentActionDetail、ActionManager、StringArrayData 等) |
| [Lumina](https://github.com/NotAdam/Lumina) / [Lumina.Excel](https://github.com/NotAdam/Lumina.Excel) | WTFPL | ゲームデータ(Excel シート)の読み取り、SeString の組み立て |
| Dalamud.Bindings.ImGui | Dalamud に同梱 | 設定画面の描画 |
| [TerraFX.Interop.Windows](https://github.com/terrafx/terrafx.interop.windows) | MIT | Direct3D 11 の呼び出し(ワールド表示の実験的な描画方式) |

## ビルドに利用するもの

| 名称 | ライセンス | 用途 |
|---|---|---|
| [Dalamud.NET.Sdk](https://github.com/goatcorp/Dalamud.NET.Sdk) | MIT | プラグインのビルド |
| [DalamudPackager](https://github.com/goatcorp/DalamudPackager) | EUPL-1.2 | マニフェストと配布物(zip)の生成(配布物には含まれない) |
| [DotNet.ReproducibleBuilds](https://github.com/dotnet/reproducible-builds) | MIT | 再現可能なビルドの設定(配布物には含まれない) |
| xUnit、Microsoft.NET.Test.Sdk | Apache-2.0 / MIT | 自動テスト(配布物には含まれない) |
| [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | MIT | 自動テスト(配布物には含まれない) |

## 構成を参考にしたもの(コードの直接の複製はしていない)

| 名称 | ライセンス | 参考にした箇所 |
|---|---|---|
| [goatcorp/SamplePlugin](https://github.com/goatcorp/SamplePlugin) | AGPL-3.0 | プロジェクト構成、Plugin / Configuration / ConfigWindow の構造 |
| [Caraxi/SimpleTweaksPlugin](https://github.com/Caraxi/SimpleTweaksPlugin) | AGPL-3.0 | ActionDetail の StringArrayData の欄の位置(`ActionTooltipField`)、追記の二重適用を防ぐ考え方 |

## 事実の参照だけに使ったもの(コードは含まない。着弾遅延の値は、比較のために文書の表に一部を書いている)

| 名称 | ライセンス | 参照した内容 |
|---|---|---|
| [awgil/ffxiv_bossmod](https://github.com/awgil/ffxiv_bossmod)(コミット 116430b) | BSD-3-Clause | XAxisModifier を全幅として扱っていること、プレイヤーのアクションの扇形の角度が不明とされていること |
| [awgil/ffxiv_bossmod](https://github.com/awgil/ffxiv_bossmod)(コミット f078ceb) | BSD-3-Clause | EffectResult のパケットの配置、使用要求の番号の意味、アニメーションロックの挙動、着弾遅延の値(比較用) |
| [PunishXIV/Splatoon](https://github.com/PunishXIV/Splatoon)(コミット 076a448) | AGPL-3.0 | `OnActionEffectApplied` が検知する時点、EffectResult の処理関数の署名とパケットの配置 |

## 方式を参考にしたもの(コードは取り込んでいない)

| 名称 | ライセンス | 参考にした内容 |
|---|---|---|
| [sourpuh/ffxiv_pictomancy](https://github.com/sourpuh/ffxiv_pictomancy)(コミット 70611d1) | AGPL-3.0 | 深度から地面の位置を求めること、遅延コンテキストの利用、バックバッファのアルファで UI を避けること |

## 利用しないもの

- [FFXIVActionEffectRange](https://github.com/yomishino/FFXIVActionEffectRange): ライセンスがないため、コードも角度表も利用しない。
- Splatoon: 依存せず、コードも取り込まない(参照した事実は上の表)。

## ゲームに由来する情報

FINAL FANTASY XIV © SQUARE ENIX。ActionLens の AGPL は、以下には及ばない。

- **収録しているもの**: アクションや状態の名前と ID、威力・範囲・リキャストなどの数値、説明文を解析するための短い語句。テストデータ(`tests/ActionLens.Core.Tests/Data/`)は、名前と数値の構造化データで、説明文は自作の文型(`tools/Shared/TestDescriptionTemplates.cs`)から組み立てる。文型には、解析が照合する短い決まり文句が含まれる。
- **収録していないもの**: 公式の説明文の原文、アイコンなどの画像、音声、ゲームのファイル。プラグインは、説明文を利用者のゲームから実行時に読む。原文が要る検証は、手元のゲームデータから再生成して行う([tools/PublicTestData](tools/PublicTestData/README.md))。
