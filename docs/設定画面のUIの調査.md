# 設定画面の UI の調査

- 日付: 2026-12-22
- 対象: Dalamud API 15(Dalamud.NET.Sdk 15.0.0)、ゲームバージョン 2026.11.25.0000.0000
- 状態: **調査と採用判断を完了(2026-12-22)。新しい UI ライブラリは採用しない。** Dalamud に含まれる ImGui の機能で、設定画面の改善(表示ガイドライン 第9.6節)を実装した。改善後の画面は、日本語表示でユーザーがゲーム内で確認し、大きな問題はなかった(2026-12-22。英語表示、異なる UI 倍率、背景の違いは未確認)。ユーザーも、現時点では大規模な改修や外部 UI ライブラリの導入は必要ないと判断した。
- 調べ方: 公開されているリポジトリと Dalamud の文書を読んだ(Claude の補助エージェントがページを取得し、要点を報告した。下の「出典」)。Dalamud に含まれる機能の有無は、手元の Dalamud.dll と Dalamud.Bindings.ImGui.dll(XIVLauncher の dev フック)をリフレクションで読んで確かめた。**ライブラリを組み込んだ試作はしていない。**

## 1. 目的

設定画面の視認性と情報の整理を改めるにあたり、近年の Dalamud プラグインで使われている UI ライブラリや実装方式を調べ、今の ActionLens の方式と比べる。新しいライブラリを無条件に採用するのではなく、明確な利点があるときだけ採用を考える。

## 2. 今の ActionLens の方式

- Dalamud の `Window`/`WindowSystem`(`Dalamud.Interface.Windowing`)に、`Dalamud.Bindings.ImGui` の関数で直接描く。公式のテンプレート(SamplePlugin)と同じ形。
- 追加の UI ライブラリはない。依存は Dalamud.NET.Sdk だけ。
- 範囲の模式図は、描画先に依存しない自前の部品(`ActionLens.Core.Figures`)を、ImGui の描画リストに描く(`ImGuiFigureCanvas`)。設定画面の凡例も同じ部品と描画処理で描く(2026-12-22)。

## 3. 候補

確認済み(取得したページ、または手元の DLL で確認)と推定を分けて書く。

### 3.1 Dalamud に含まれる機能

| 機能 | 内容 | 確認 |
|---|---|---|
| `Window`/`WindowSystem` | 設定画面などの普通のウィンドウ。プラグインの公開先(DalamudPluginsD17)は、設定画面などにこの API を使うよう求めている | 文書 |
| `ImRaii`(`Dalamud.Interface.Utility.Raii`) | Push/Pop、Begin/End を `using` で対にする。例外が出ても戻し忘れない | DLL(`ImRaii.Child` など)、API 13 の変更履歴 |
| `ImGuiHelpers` | `GlobalScale`、`ScaledDummy`、`ScaledVector2`、`ScaledIndent`、`CenteredText`、`ClickToCopyText` など | DLL |
| `ImGuiColors` | `DalamudRed`、`DalamudGrey`、`DalamudOrange`、`DalamudYellow`、`DalamudViolet` など、Dalamud の配色 | DLL |
| `ImGuiComponents` | `HelpMarker`(?の印と説明のツールチップ)、`IconButton`、`IconButtonWithText`(Font Awesome のアイコン付きボタン)、`DisabledButton`、`IconButtonSelect` | DLL |
| ImGui のバインディング | API 13 で ImGui.NET から `Dalamud.Bindings.ImGui` に移った。`Text` は内部で `TextUnformatted` を使い、`TextWrapped` が安全になった | 文書(API 13) |
| フォント・倍率 | API 13 で `IUiBuilder` に既定の倍率・フォント・スタイルの変更イベントと、`FontDefault`、`FontIcon`、`FontMono` などが加わった。API 14 で Font Awesome が 7.1.0 に上がった | 文書(API 13、14) |
| 例外 | API 14 から、`Draw()` で例外が出たウィンドウは描画を止めてエラーを出す | 文書(API 14) |

### 3.2 OtterGui

- ImGui の上の部品集(Raii、Widgets、ファイルシステム風の選択欄、表、文字列など)。Penumbra などの作者のライブラリ(推定: それらのプラグインで使われている)。
- ライセンス: Apache-2.0(確認)。
- 配布: NuGet の公開は確認できなかった。サブモジュールを含むリポジトリで、ソースを取り込んで使う形(推定)。
- Dalamud.NET.Sdk 15.0.0 で作られ、`Dalamud.Bindings.ImGui` を参照する(確認)。Dalamud の API が上がるたびに、ライブラリ側の追従が要る(推定)。
- Microsoft.Extensions.DependencyInjection などにも依存する(確認)。

### 3.3 KamiToolKit

- ゲームのネイティブ UI(Atk のアドオン・ノード)を C# で扱うライブラリ。ImGui ではない(確認)。
- ライセンス: AGPL-3.0(確認。or-later かどうかは未確認)。
- 配布: NuGet を推奨、サブモジュールも案内(確認)。Dalamud.NET.Sdk 15.0.0 で作られ、FFXIVClientStructs に依存する(確認)。
- 初期化は `IAsyncDalamudPlugin.LoadAsync` から非同期で呼ぶ(確認)。

### 3.4 ECommons

- 多くの機能を持つ共通ライブラリ(モジュールを選んで初期化する)。
- ライセンス: MIT(確認)。配布: NuGet(確認)。
- ImGui の補助関数を含むかは、取得した README では確認できなかった。

### 3.5 公式テンプレート(SamplePlugin)

- `Window` を継承し、`Draw()` で `ImGui.Checkbox` などを呼び、変わったらすぐ保存する(確認)。ImRaii、倍率、Font Awesome は使っていない(確認)。ActionLens の今の方式はこれに近い。

### 3.6 調べていないもの

- 人気のプラグイン(Penumbra、Glamourer、SimpleTweaks、BossMod)の設定画面の実装は、今回は取得していない。
- Dalamud API 15・16 の変更履歴は読んでいない(API 16 は開発中)。

## 4. 比較

| 観点 | 今の方式(Dalamud の ImGui を直接) | Dalamud の補助機能を足す | OtterGui | KamiToolKit |
|---|---|---|---|---|
| 視認性と表現力 | ImGui の範囲で十分。色・表・折りたたみ・描画リストが使える。今回の改善はすべてこの範囲で実装できた | アイコン(Font Awesome)、Dalamud の配色、HelpMarker が使える | 部品が多い(ファイル選択風の一覧、表など)。ActionLens の設定画面の規模では使う場面が少ない | ゲームと同じ見た目のウィンドウを作れる。設定画面のような文章の多い画面には向かない(推定) |
| 共通部品の再利用 | 画面の中の小さな関数(説明文、チェックボックス、凡例)で十分。説明文の構造と色の計算は Core に置き、テストできる | ImRaii で Push/Pop の対を保証できる | 部品をそのまま使える | ネイティブ UI の部品 |
| レイアウトと UI 倍率 | 文字の高さと ImGui の余白から大きさを決めれば、倍率とフォントに追従する。`Window` が大きさに倍率を掛ける | `GlobalScale`、`ScaledDummy` で固定値にも倍率を掛けられる | ImGui と同じ(推定) | ゲームの UI 倍率に従う(推定)。ImGui の倍率とは別 |
| Dalamud の更新への追従 | Dalamud 本体だけに追従すればよい。API 13 のバインディングの移行は済んでいる | 同じ(Dalamud の一部) | ライブラリの更新を待つか、自分で直す必要がある | 同じく、ライブラリの更新が要る。ネイティブ UI の構造の変化にも左右される(推定) |
| 性能と安定性 | 毎フレームの描画は軽い。凡例は約40個の小さな図形 | 同じ | 同じ程度(推定) | ネイティブのノードを作り・壊す管理が要る。誤ると落ちやすい(推定) |
| 依存、配布、ライセンス | 依存なし | 依存なし | Apache-2.0(AGPL-3.0-or-later に取り込める(一般的な理解。法的な確認はしていない))。ソースの取り込みが要る | AGPL-3.0。NuGet。FFXIVClientStructs への依存 |
| 移行の費用 | なし | 小さい(使う所から置き換えられる) | 中(取り込みと、部品の作法に合わせる書き直し) | 大(設定画面を作り直す) |

## 5. 採用の判断

- **新しい UI ライブラリ(OtterGui、KamiToolKit、ECommons)は採用しない。** 今回求められた改善(文字色、無効な項目、説明文の構造、凡例の見本、選択欄の幅、コマンドの表、確認の画面、倍率への追従)は、すべて Dalamud に含まれる ImGui の機能で実装でき、ライブラリによる明確な利点がない。依存を増やすと、Dalamud の API が上がるたびにライブラリの追従を待つことになる。
- KamiToolKit は、Tooltip そのものにネイティブのノードを加える場合には検討の余地がある(範囲図形では、ネイティブノードの追加を検討したうえで ImGui の追従描画を選んだ。[B-3 の文書](B-3_Tooltipの範囲図形.md) 第1章の比較)。設定画面には使わない。
- **Dalamud の補助機能のうち、次は必要になったときに使う(今回は使っていない):**
  - `ImRaii`: Push/Pop が増えたら置き換える。API 14 から `Draw()` の例外で描画が止まるので、対の崩れを防ぐ利点がある。今の画面は Push/Pop が少なく、例外が出る処理を間に挟まないので、今回は置き換えていない。
  - `ImGuiComponents.HelpMarker`: 説明を常に見せる方針(第9.2節)なので使わない。説明を隠してよい項目が出てきたら使う。
  - Font Awesome のアイコン: 今の画面ではボタンが少ないので使わない。
  - `ImGuiHelpers.GlobalScale`: 固定のピクセルで大きさを決める場面が出たら掛ける。今は文字の高さと余白から決めているので不要。
- 試作: ライブラリの試作はしていない。凡例で Tooltip の描画処理(`FigurePainter`)を設定画面に再利用することを実装し、同じ描画処理で SVG に描いて見た目を確かめた(ゲーム内の ImGui での見た目は未確認)。

## 6. 設定画面の改善に役立つ知見

- 補足説明に `TextDisabled` の色を使うと、無効な項目と見分けられず、背景とのコントラストも低い。補足説明は本文の色を少し背景へ寄せた色(コントラスト比 7:1 以上)にし、無効な項目は不透明度を下げたうえで、選べない理由を文で添える。
- 大きさを内容に合わせる画面(`AlwaysAutoResize` のモーダル)で `TextWrapped` を使うと、折り返しの幅が決まらない。`PushTextWrapPos` でフォントの大きさから決めた幅を与える。
- `ImGui.Bullet` と `TextWrapped` を並べると、2行目以降が箇条書きの印の下に戻る。字下げしてから文字を描き、印は描画リストに描くと、2行目以降も項目の文字の位置にそろう。
- 選択欄を「残りの幅いっぱい」にすると、広いウィンドウで必要以上に横長になる。選択肢の最も長い文字の幅に、枠の余白と矢印の幅を足す。

## 出典(2026-12-22 に取得)

- https://github.com/goatcorp/Dalamud
- https://dalamud.dev/versions/ 、 https://dalamud.dev/versions/v13 、 https://dalamud.dev/versions/v14
- https://dalamud.dev/api/Dalamud.Interface.Windowing/ 、 https://dalamud.dev/api/Dalamud.Interface.Utility/
- https://dalamud.dev/plugin-publishing/restrictions
- https://github.com/goatcorp/DalamudPluginsD17
- https://github.com/goatcorp/SamplePlugin(`SamplePlugin/Windows/ConfigWindow.cs`、`SamplePlugin.csproj`)
- https://github.com/Ottermandias/OtterGui(`OtterGui.csproj`)
- https://github.com/MidoriKami/KamiToolKit(`KamiToolKit.csproj`)
- https://github.com/NightmareXIV/ECommons
- 手元の Dalamud.dll、Dalamud.Bindings.ImGui.dll(XIVLauncher の dev フック。リフレクションで公開メンバーを列挙)
