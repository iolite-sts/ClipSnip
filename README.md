# ClipSnip

Windows 用の、クリップボード履歴と定型文（スニペット）のアプリです。
Win+V に近い見た目のコンパクトなポップアップから、履歴や登録済みの定型文をすばやく貼り付けられます。

## 主な機能

- **呼び出し**：`Ctrl` を2回連続押しでクリップボード（履歴）、`Shift` を2回連続押しで定型文を開く（キーは設定で変更可能）
- **クリップボード履歴**：テキストと画像を最大50件記録。再起動後も残る
- **定型文**：タイトル（任意）と本文を登録。並び順は自分で決めた順のまま固定
- **検索**：開いてすぐ文字を打つと絞り込み（大文字小文字・全角半角・ひらがなカタカナの違いは無視）
- **貼り付け**：`Enter`、クリック、`Alt+1`〜`9` で元のアプリに貼り付け
- **履歴から定型文へ**：履歴のカードの ＋ で、その内容を定型文に追加
- **暗号化**：履歴は Windows の DPAPI で、ログイン中のユーザーに紐づけて暗号化して保存
- **タスクトレイ常駐**、Windows 起動時の自動起動（設定でオン・オフ）

## 動作環境

- Windows 10 / 11（64ビット）
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
  - 入っていない場合は、起動時にダウンロードを案内するメッセージが表示されます

## インストール

1. [Releases](../../releases) から `ClipSnip.exe` をダウンロードする
2. 好きなフォルダに置く（例：`%LOCALAPPDATA%\Programs\ClipSnip\`）
3. `ClipSnip.exe` を起動する（タスクトレイに常駐します）

初回起動時に「Windows によって PC が保護されました」と表示された場合は、「詳細情報」→「実行」で起動できます（コード署名をしていないため）。

## 使い方

使い方は、ポップアップ右上の「?」ボタン、またはタスクトレイアイコンの右クリックメニュー「ヘルプ」から確認できます。

## データの保存場所

`%APPDATA%\ClipSnip\`

| ファイル | 内容 |
|---|---|
| `history.dat` | 履歴（暗号化） |
| `images\*.bin` | 履歴の画像（暗号化） |
| `snippets.json` | 定型文 |
| `settings.json` | 設定 |

- 履歴は暗号化しているため、別のユーザーや別のPCにコピーしても読めません
- 定型文と設定は、ファイルをコピーすれば別のPCに引き継げます

## ビルド方法

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です。

```powershell
cd ClipSnip
dotnet publish -c Release -o publish
```

`publish\ClipSnip.exe` が出力されます（.NET ランタイムを含めない1ファイル形式）。

## 使用ライブラリ

- [WPF-UI](https://github.com/lepoco/wpfui)（MIT License）
- System.Security.Cryptography.ProtectedData（MIT License）
