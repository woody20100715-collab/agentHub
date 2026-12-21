[English](README.md) · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/agentHub-白色.png">
    <img width="96" src="assets/agentHub-黑色.png" alt="agentHub">
  </picture>
</p>
<h1 align="center">agentHub</h1>
<p align="center">Windows 上の AI クライアントに作業を割り振り、進捗とファイルの変更を一か所で確認。</p>
<p align="center"><strong>Windows 10 / 11 · x64 · v1.6.29 · 独自ライセンス</strong></p>

[インストール](#install) · [最初のタスク](#start) · [ファイルの確認](#files) · [ビルド](#build) · [著作権](COPYRIGHT.md#ja)

**QQ グループ** `1132226438` · [Discord に参加](https://discord.gg/vEA2KxFy)

![agentHub のチーム図](docs/images/main.png)

<a id="install"></a>
## インストール

正規の x64 インストーラーを実行するか、ポータブル版をすべて展開してください。`agentHub.exe` と同じ場所にエディターのライブラリ、許諾文書、`voice` フォルダーを残してください。更新前にトレイアイコンを右クリックして「終了」を選びます。同じインストーラーで修復や削除もできます。会話、設定、作業ファイルは保持されます。

<a id="start"></a>
## 最初のタスク

1. 利用するクライアントをインストールし、それぞれの画面でログインします。クライアント管理でインストール、接続、利用可否を確認します。
2. 作業フォルダーを選び、計画担当と実行担当をそれぞれ 1 名以上割り当てます。確認担当は任意です。モデルと推論の強度は各クライアントの対応範囲で選べます。
3. 依頼内容を入力します。ファイルの貼り付けやドラッグ、マイクからの音声入力も可能です。固定されたチーム図で進捗を確認します。
4. 結果にあるファイル名を開きます。緑は追加行、赤は削除行です。承認すると変更を保持します。却下すると確認後に変更前の状態に戻します。後から編集されたファイルは上書きしません。

agentHub は各クライアントのバックグラウンド機能を通じて作業を依頼します。ログイン、外部サービスへの接続、料金は各クライアントで管理します。表示言語は「設定 → 一般」で切り替えられます。音声入力の言語は別に設定できます。

<a id="files"></a>
## ファイルの確認

フォルダー内を検索し、複数のタブでファイルと変更履歴を確認できます。4 MiB までのテキストやコードを編集でき、画像、PDF、Office 文書のプレビューも可能です。`Ctrl+O` で開く、`Ctrl+F` で検索、`Ctrl+S` で保存、`Ctrl+G` でパネルを表示または非表示にします。連続する変更はまとめて記録される場合があります。

既定ではウィンドウを閉じてもタスクは続行します。トレイアイコンをクリックすると画面に戻り、右クリックで終了できます。閉じる操作で終了するには、一般設定の「閉じてもトレイに常駐」をオフにします。

<details>
<summary>ファイル画面、トレイ設定、インストーラーを見る</summary>

![ファイルの確認](docs/images/review.png)
![トレイ設定](docs/images/tray.png)
![インストール](docs/images/setup.png)

</details>

## データと権限

会話、設定、暗号化したファイル履歴は `%LOCALAPPDATA%\AgentHub` に保存されます。選択したクライアントに依頼、必要な履歴、添付ファイルが渡り、外部サービスに送信される場合があります。音声認識はローカルで行います。書き込みを許可する前にフォルダーの権限を確認し、重要なファイルをバックアップしてください。

<a id="build"></a>
## ビルド

Windows x64、.NET Framework 4.8、Python 3.11 以上、`curl.exe` が必要です。初回ビルドでは指定の依存ファイルをダウンロードし、SHA-256 で検証して起動アニメーションを生成します。

~~~powershell
python -m pip install -r requirements.txt
.\build.ps1
~~~

`src\AgentHub\bin\AgentHub.exe` を実行します。空の出力先で `.\build.ps1 -Archive -Installer` を実行すると `outputs` に ZIP とオフラインインストーラーを生成します。現在の配布物には Authenticode 署名がありません。

## 著作権

© 2026 [woody20100715-collab](https://github.com/woody20100715-collab). すべての権利を留保します。

法令および使用許諾の例外を除き、無断での変更、再頒布、ブランドの変更、著作者表示の削除、作者の詐称を禁止します。閲覧権限に再配布の許可は含まれません。

[使用許諾](LICENSE) · [著作権](COPYRIGHT.md#ja) · [第三者の権利表示](THIRD_PARTY_NOTICES.md)
