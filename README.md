# NSL_Facial Expression Editor

VRChatアバターの表情・ジェスチャー設定を行うUnityエディタ拡張です（自分専用）。

- ベース顔ごとに独立した表情設定と編集用クリップを作成できる
- ジェスチャー・固定メニュー・顔パーツ・既存モーションとの連携を設定できる
- AFKや付属モーションへ表情制御を譲り、必要に応じてベース顔の補正を反映できる
- Modular Avatar / NDMFで、ビルド時に非破壊で適用する

リップシンク機能：[リップシンク先の切り替え](docs/lip-sync-switch.md)。Inspectorで基本設定と顔メッシュを指定し、「詳細・撮影設定を開く」から1～16個の対象を登録して、個別選択・All・任意の発話パターンと表情の口設定を連動できます。共通設定は「Prefabへ保存」で表情設定Prefabに反映し、メッシュ割り当ては配置先ごとに保持します。メッシュの表示ON/OFFは別途設定します。SDK 3.10.6以降が必要です。

[操作説明書](docs/manual.md)で初期設定からPlayまでの手順を確認できます。バージョンは [package.json](package.json)、公開版と未公開の変更は[変更履歴](CHANGELOG.md)を参照してください。

現行画面では「反応」タブを非表示にしています。元のコンタクト・PhysBone動作を残す場合は、関連するFXレイヤーを置き換え対象から外してください。

## VCC で入れる
1. VCC の Settings → Packages → Add Repository に次の URL を入れる（各PCで1回だけ）。
   ```
   https://samonnotsalmon.github.io/FacialExpressionEditor/index.json
   ```
   上の URL のページを開いて「VCC に追加する」を押してもよい。
2. プロジェクトの Manage Project で「NSL_Facial Expression Editor」を追加・削除する。バージョンもここで選べる。

## 使い方
1. メニューの Tools → NotSalmon → NSL_Facial Expression Editor を開く。先にProjectのアバターPrefab、またはHierarchyのアバターを選択しておくと、ドロップ済みの状態で開く。既存の表情設定が1つでベース顔が変わっていなければ、その編集画面へ直接進む。
2. 「新しく始める」に、アバターのプレハブ（Hierarchy のアバターでも）をドロップして始める。
3. できた表情設定のプレハブ（`NSL_アバター名_FEE.prefab`）を、使うアバターの中に入れる。

## 設定の保存先

新規作成・複製では、設定フォルダ直下にPrefab・Expressions・Parts、Settings内に表情データ・ベース顔・補助データを保存します。既存設定の配置は維持し、新構成にする場合はInspectorの「複製してこのアバター専用にする」を使います。

標準の保存先は `Assets/NSL_FacialExpressionEditor` です。生成Prefab・設定アセット・アイコンには `NSL_` が付きます。表情・パーツのアニメーション名と表示名はそのままです。

## サムネイルの更新

アバターの髪や衣装を変更したら「表示を更新」で一覧を確認します。撮影にはTransformの倍率とMA Scale Adjusterが反映されます。Hierarchyの目アイコンによるSceneビューだけの非表示は対象外です。

保存済みのMAメニュー写真は、使いたい改変で「MAメニューを更新してPrefabへ保存」を押して撮り直します。同じPrefabを使う改変で最後の写真を共有します。手動で指定したアイコンやNoneは保持されます。

## リリースの手順
1. `package.json` の `version` を上げてコミットする。
2. バージョンの先頭に `v` を付けたタグを作成し、mainと一緒にoriginへpushする。
3. GitHub Actions が、リリース（zip）と VCC 用の一覧（GitHub Pages）を作り直す。

最初の1回だけ、GitHub のリポジトリの Settings → Pages の Source を「GitHub Actions」にしておく。

## 開発
作業状況と次の候補はリポジトリの開発メモ（`docs/development.md`）に機能名でまとめる。開発メモは配布ZIPには含めない。

表情の取り込み・作成・生成を変更する前に、[仕様書](docs/spec.md)の「アニメーションの記録範囲と未指定値の扱い」を確認する。未指定と明示的な0を区別し、Empty・部分表情の記録範囲を維持する。

開発用のUnityプロジェクトでは、パッケージを個別に反映する方法のほか、 `Packages/manifest.json` の `dependencies` でこのフォルダを直接参照する（編集がすぐ反映される）。

```json
"jp.samon.facial-expression-editor": "file:<このフォルダのパス>"
```

## 依存
- VRChat Avatars SDK
- Modular Avatar（NDMFを含む）
