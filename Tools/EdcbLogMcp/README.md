# EdcbLogMcp

EDCB の「録画ログ」「検索ログ」(SQL Server)を、AI(MCP クライアント。例: Claude Code)から**読み取る**ための、ローカル専用の MCP サーバーです。

- **読み取り専用です。** 予約の追加・変更・削除など、EDCB の操作はできません(DB にも書き込みません)。
- **EpgTimer とは独立しています。** このプログラムが無くても、EDCB は今までどおり使えます。AI は、人間の操作の代わりではなく、上乗せです。
- **stdio で動きます。** ネットワークに公開しません。待ち受けるポートもありません。

主な用途は、「検索ログ」の**録画済み判定が正しいかの点検**です。「録画済みと表示されているのに別の回では」「録画済みと表示されないのに、録画済みでは」といった疑いを、AI に調べさせ、結果を人間が判断します。

## ツール

| ツール | 内容 |
|---|---|
| `rec_log_check` | 番組名から、EpgTimer の「番組名を録画ログ検索」(TitleMatcher)が、録画ログのどの番組と「同じ番組」とみなすかを返す。番組名が近いのに別の回とされたものも返すので、判定の点検に使える |
| `rec_log_search` | 録画ログを、番組名・状態・放送日で検索する |
| `rec_log_get` | 録画ログ1件の詳細(状態・放送日時・ジャンル・番組名の分解結果) |
| `search_log_list` | 検索ログの一覧(検索キーワード、結果の件数を状態別に) |
| `search_log_results` | 1つの検索ログの検索結果(状態・チェック済みか・番組名) |
| `search_log_notwords` | 1つの検索ログの Notワード |

`rec_log_check` が返すのは、TitleMatcher による判定です。EpgTimer は、その前に、録画ログの SQL 検索(トリムワードを除いた語)を行い、見つからなかったものだけを TitleMatcher にかけます。【見出し】のあるタイトルは、SQL 検索を通らず、TitleMatcher だけで決まります。

## 個人の記録について

録画ログには、視聴・録画の履歴が入っています。MCP サーバーは、次のようにしています。

- 返すのは、番組名・状態・放送日時・ジャンル・放送局ID・イベントID・(求められた時だけ)番組情報の説明文です。
- **録画ログの「コメント」と「録画ファイルのパス」は、どのツールでも読みません**(SQL に含まれていません)。
- 返した内容は、**MCP クライアント(AI)に渡ります**。AI が外部のサービスなら、そこへ送られます。使う前に、MCP クライアントの仕様を確認してください。

## 準備

必要なもの: .NET 10 ランタイム(ビルドには SDK)、EpgTimer の録画ログを有効にした SQL Server。

```
cd Tools\EdcbLogMcp
dotnet build -c Release
```

出力は `bin\Release\net10.0\EdcbLogMcp.dll` です。別のフォルダに置くなら、`dotnet publish -c Release -o <フォルダ>` を使います。

### 接続先

次の環境変数で指定します(どちらか)。接続は **Windows 認証**です。EpgTimer と同じアカウントで動かしてください。

| 環境変数 | 内容 |
|---|---|
| `EDCB_EPGTIMER_XML` | `EpgTimer.exe.xml` のパス。録画ログの「SQLServerコンピュータ名/インスタンス名」の設定を読む(インスタンス名が空なら、既定のインスタンス) |
| `EDCB_SQL_DATASOURCE` | 接続先を直接指定する。例: `MYPC`、`MYPC\SQLEXPRESS`(こちらが優先) |
| `EDCB_SQL_DATABASE` | データベース名(既定: `EDCB`) |

### Claude Code への登録

```
claude mcp add edcb-log -e EDCB_EPGTIMER_XML=C:\...\EpgTimer.exe.xml -- dotnet C:\...\EdcbLogMcp.dll
```

全てのツールが読み取り専用なので、毎回の確認を省くなら、Claude Code の設定の `permissions.allow` に `mcp__edcb-log` を加えます。

## 使い方の例

Claude Code に、次のように頼みます。

- 「検索ログの一覧を見て、録画済みと表示されている番組の中に、別の回なのに録画済みとされているものがないか、点検して」
  (`search_log_list` → `search_log_results` → 疑わしい番組名を `rec_log_check`)
- 「検索ログ○○で、記録なし(NONE)になっている番組のうち、録画済みのはずのものがないか、調べて」
- 「『テスト番組』の録画ログを、新しい順に10件見せて」(`rec_log_search`)

AI の指摘は、あくまで参考です。判定を直すかどうかは、人間が決めます。EpgTimer の検索ログの検索結果を右クリックし、「録画ステータス変更」で、手動で直せます。

## 守っていること

- 発行する SQL は SELECT だけです。SELECT で始まらない文、複数の文、`SELECT ... INTO` は、実行前に拒否します。
- 値は、全て SQL のパラメータで渡します。検索語の `%` `_` `[` は、普通の文字として扱います。
- ロックで EpgTimer を待たせないよう、`READ UNCOMMITTED` で読みます。
- 1回に返す件数は、200件までです。

SQL Server 側でも守るなら、読み取りだけを許したアカウント(`db_datareader`)で動かしてください。

## 録画済み判定の共有

`rec_log_check` の判定は、EpgTimer と**同じソース**(`EpgTimer\EpgTimer\Common\TitleMatcher.cs`)をビルドに取り込んで行います。EpgTimer(.NET Framework)と、このプログラム(.NET 10)で、実際の録画ログの番組名による判定結果が同じことを、確認してあります。
