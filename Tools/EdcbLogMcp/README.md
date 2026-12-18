# EdcbLogMcp

EDCB の「録画ログ」「検索ログ」を、AI(Claude Code、Claude Desktop など)に**調べさせる**ための、追加のプログラムです。

- **読み取り専用です。** 予約の追加・変更・削除など、EDCB の操作はできません。データベースにも書き込みません。
- **無くても困りません。** このプログラムが無くても、EDCB は今までどおり使えます。AI は、人間の操作の代わりではなく、上乗せです。
- **ネットワークに公開しません。** AI を動かす PC の中だけで動きます。外出先からは、スマホの Claude アプリで、その PC の Claude Code を操作して使います(下の「スマホから使う」)。

主な使い道は、「検索ログ」の**録画済み判定が正しいかの点検**です。「録画済みと表示されているのに、別の回では?」「録画済みと表示されないのに、録画済みでは?」といった疑いを、AI に調べさせて、結果を、人間が判断します。

---

# 使い方(ユーザー向け)

## できること

Claude Code や Claude Desktop に、日本語で頼みます。

- 「検索ログの一覧を見せて」
- 「検索ログ『○○』で、録画済みと表示されている番組の中に、別の回なのに録画済みとされているものがないか、点検して」
- 「検索ログ『○○』で、録画済みの表示が無い番組のうち、本当は録画済みのものがないか、調べて」
- 「『テスト番組』の録画ログを、新しい順に10件見せて」
- 「『テスト番組 #3「題名」』は、どの録画と同じ番組とみなされる?」

AI が出した指摘は、あくまで参考です。判定を直すかどうかは、人間が決めます。直すときは、EpgTimer の検索ログの検索結果を右クリックして、「録画ステータス変更」で、手動で直します。

## スマホから使う(外出先から)

録画ログ・検索ログは、家の PC の SQL Server にあります。外出先から調べたいときは、**Claude Code の Remote Control** を使います。スマホの Claude アプリから、家の PC で動いている Claude Code に、頼めます。「検索ログ『○○』の録画済み判定を点検して」と、スマホで頼んでおくだけで、PC が調べます。

- **実際に動くのは、PC の上です。** このプログラムも、SQL Server も、PC の上にあります。スマホは、会話の画面です。
- **インターネットには、公開しません。** PC から外向きの HTTPS で通信するだけで、PC は、外からの接続を受けるポートを開きません(公式の説明)。EDCB や SQL Server を、外に公開する設定は、要りません。
- **リモートの機能は、このプログラムにはありません。** 遠隔にするのは、Claude Code の Remote Control です。このプログラムの役目は、その Claude Code が、録画ログ・検索ログを、**読み取り専用で、安全に**読めるようにすることです。

**手順**

1. 下の「準備」を済ませます(PC で、Claude Code に登録する)。
2. PC で、Claude Code を、Remote Control を有効にして起動します。`claude --remote-control` で起動するか、起動している Claude Code の中で、`/remote-control` を実行します。初回は、「Enable Remote Control」の確認が出ます。つながると、画面の下に `/rc` と出ます。もう一度 `/remote-control` を実行すると、セッションの URL と QR コードが見られます。
3. スマホの Claude アプリの「Code」タブを開きます。「**最近のセッション**」に、PC のセッションが出ます。名前は、`PC名-英単語-英単語`(例: `mypc-xxxx-xxxx`)で、その下の行に、フォルダ名とブランチ名(例: `EDCB · master`)が出ます。それをタップします。下の「新規セッション」や、通常のチャットは、使いません。

   iPhone のアプリで確かめたところ、右端の印は ○ だけで、コンピューターのアイコンや、緑の点は、出ませんでした(公式の説明とは、表示が違います)。○ の意味は、確かめていません。「デバイス」の欄は、`/remote-control` で有効にした場合は、空のまま(「デバイスを追加」だけ)でした。PC のセッションを見つけやすくするには、`/remote-control EDCB` のように、名前を付けます。
4. 「検索ログの一覧を見せて」のように頼みます。

**条件・注意**

- PC を、起動したままにして、`claude` を、動かし続けます。閉じると、つながらなくなります。PC のスリープやネットワークの切断からは、復帰すれば、自動でつなぎ直します。
- Claude の有料プランで、ログインします。API キーでは、使えません。条件は変わることがあるので、公式の説明で確かめてください(<https://code.claude.com/docs/en/remote-control>)。
- 「準備」の登録は、**Remote Control を起動するフォルダ**で使えるようにします(下の「準備」の手順2の注意)。
- スマホから、ツールの実行の許可を求められたときの操作は、この README では、確かめていません。許可の確認を省くなら、`permissions.allow` に `mcp__edcb-log` を加えておきます(ツールは全て読み取り専用です)。
- Claude Desktop アプリでも、Code タブの会話で `/remote-control` を実行すると、有効にできると、公式に説明されています。ただし、この README では、確かめていません。使うときは、次の点に注意してください。
  - Code タブでは、作業フォルダ(公式の説明では「プロジェクトフォルダ」。Claude が作業するフォルダ。Claude Code で、`claude` を起動したフォルダにあたります)を選びます。新規セッションの画面で、入力欄の下の、1つ目のメニューです。まだ選んでいないときは、「ゼロから開始」と表示された画面を確認しましたが、そのメニューかどうかは、確かめていません。2つ目の「ローカル」は、そのままにします(「クラウド」を選ぶと、PC の外で動きます)。`edcb-log` は、登録したフォルダだけで読み込まれます(`claude mcp add` の既定の登録。公式の説明)。作業フォルダには、`claude mcp add` を実行したフォルダを選びます。どのフォルダでも使うなら、`--scope user` で登録し直します。ただし、Code タブが、この登録を読むかどうかは、公式の説明に書かれていません。
  - 環境変数 `ANTHROPIC_API_KEY` が、Windows のユーザー環境変数にあると、Desktop アプリが、それを引き継ぐ可能性があります(公式の説明には、書かれていません)。その場合は、API キー認証になり、Remote Control は使えません。ターミナルのように、一時的に外すことはできないので、環境変数を外してから、Desktop アプリを起動し直す必要があります。
- iPhone の Claude アプリで、`/remote-control` で有効にした PC のセッションを選び、検索ログの一覧を取得できることは、確かめました。それ以外のツールや、Android、ブラウザ(claude.ai/code)からは、確かめていません。

## 準備(最初の1回)

**必要なもの**

- .NET の SDK(ビルドに使う。10 以降。`dotnet --list-sdks` で確かめる)と、.NET 10 のランタイム(動かすのに使う。`dotnet --list-runtimes` に `Microsoft.NETCore.App 10.` が出ること)。SDK 10 には、ランタイム 10 が含まれます。SDK 11 など、より新しい SDK だけを入れている場合は、ランタイム 10 を、別に入れます
- EpgTimer の「録画ログ」を有効にした SQL Server(EpgTimer の「録画ログ」タブで、「DB接続テスト」が成功する状態)
- Claude Code、または Claude Desktop(どちらか一方で足ります)

この準備は、自分で行うほか、Claude Code に頼むこともできます(下の「Claude Code に頼む場合」)。

**手順**

1. **ビルドします。**

   ```
   cd Tools\EdcbLogMcp
   dotnet build -c Release
   ```

   できあがるのは、`Tools\EdcbLogMcp\bin\Release\net10.0\EdcbLogMcp.dll` です。

2. **使うアプリに登録します。** どちらか一方の方法で、登録します。どちらも、次の2つのパスを、自分の環境に合わせて書きます。

   - `EpgTimer.exe.xml` は、**EpgTimer.exe と同じフォルダ**にあるファイルです。EpgTimer の「録画ログ」タブの設定(SQLServer のコンピュータ名・インスタンス名)が、保存されています。MCP サーバーは、これを読んで、EpgTimer と同じ SQL Server につなぎます。
   - `EdcbLogMcp.dll` は、手順1でできたファイルです。

   **Claude Code の場合**: コマンドを1つ、実行します。

   ```
   claude mcp add edcb-log -e EDCB_EPGTIMER_XML=C:\...\EpgTimer.exe.xml -- dotnet C:\...\EdcbLogMcp.dll
   ```

   注意: `claude mcp add` は、既定では、**コマンドを実行したフォルダだけ**に登録します。別のフォルダで起動した Claude Code や、Remote Control では、見えません。どのフォルダでも使いたいときは、`add` の直後に `--scope user` を付けます(`claude mcp add --scope user edcb-log …`)。この場合は、あなたの Claude の設定に、全体で、登録されます。

   **Claude Desktop の場合**: 設定ファイルに書きます。

   1. Claude Desktop の「Settings」(アプリのメニューから開く設定。アカウントの設定ではありません)の、「Developer」を開き、「Edit Config」を押します。設定ファイル `%APPDATA%\Claude\claude_desktop_config.json` が開きます(無ければ作られます)。Microsoft Store 版などでは、ファイルの場所が違うことがあります。「Edit Config」で開いたファイルを、使ってください。
   2. 次のように書きます。すでに `mcpServers` があるときは、その中に、`"edcb-log": { … }` の部分だけを足します。

      ```json
      {
        "mcpServers": {
          "edcb-log": {
            "command": "dotnet",
            "args": ["C:\\...\\EdcbLogMcp.dll"],
            "env": { "EDCB_EPGTIMER_XML": "C:\\...\\EpgTimer.exe.xml" }
          }
        }
      }
      ```

      パスは、絶対パスで書きます。JSON では、`\` を `\\` と、2つ重ねます。
   3. 保存して、Claude Desktop を、**完全に終了してから**、起動し直します(ウィンドウを閉じるだけでは、足りません)。

3. **確かめます。** Claude Code は再起動、Claude Desktop は手順2で起動し直したうえで、「検索ログの一覧を見せて」と頼みます。一覧が出れば、成功です。Claude Desktop では、ツールを使う前に、許可を求められます。

**ヒント**

- EpgTimer を動かしている PC で、Claude Code や Claude Desktop も動かすのが、一番簡単です。
- ツールは全て読み取り専用です。Claude Code で、毎回の確認を省くなら、設定の `permissions.allow` に `mcp__edcb-log` を加えます。
- 接続は、Windows 認証です。EpgTimer と同じ Windows アカウントで、動かしてください。

## Claude Code に頼む場合

ビルドと登録は、Claude Code に頼めます。Claude Code を、このリポジトリのフォルダで起動して、次のように頼みます(`C:\...` は、自分の環境のパスに直します)。

```
Tools\EdcbLogMcp\README.md を読んで、MCP サーバー(edcb-log)の準備をしてください。
- .NET の SDK(10 以降)と、.NET 10 のランタイムが入っているか、`dotnet --list-sdks` と `dotnet --list-runtimes` で確かめてください。足りなければ、入れ方を教えてください(勝手に入れないでください)。
- ビルドしてください。
- EpgTimer.exe.xml は C:\...\EpgTimer.exe.xml にあります。
- Claude Code に登録してください。実行する前に、コマンドを見せて、私の許可を得てください。
- (Claude Desktop にも登録する場合)claude_desktop_config.json は、今の内容を残して、edcb-log だけを足してください。書き換える前に、バックアップを取ってください。
- 終わったら、私が確かめる手順を教えてください。
```

次のことは、**人間が行います**。

- Claude Code、Claude Desktop の再起動(アプリは、自分自身を再起動できません。登録した直後の会話では、まだ使えないことがあります)
- EpgTimer の「録画ログ」を有効にして、「DB接続テスト」を成功させること
- .NET の SDK・ランタイムのインストール(管理者の許可が要る場合があります)

登録は、あなたの Claude の設定を変えます。Claude Code に頼むときも、実行前の確認を、頼んでおいてください。AI が使えない場合は、上の「準備」の手順を、自分で行えば、同じことができます。

## 個人の記録について

録画ログには、見た番組・録画した番組の履歴が入っています。AI に調べさせると、その一部が、**AI に渡ります**。AI が外部のサービスなら、そこへ送られます。使う前に、Claude Code や Claude Desktop などの、データの扱いを確認してください。スマホから使う場合(Remote Control)は、ツールの活動を含む会話の記録が、Anthropic のサーバーにも保存されると、公式に説明されています。

渡るのは、番組名・状態(録画済みなど)・放送日時・ジャンル・番組情報の説明文(頼んだ時だけ)です。録画ログの「コメント」と、録画ファイルのパスは、渡りません。

## うまく動かないとき

| 表示・症状 | 原因と対処 |
|---|---|
| 「接続先が未設定です」 | 登録の `EDCB_EPGTIMER_XML` が、抜けている。Claude Code は、登録し直す(`claude mcp remove edcb-log` のあと、もう一度 `claude mcp add`)。Claude Desktop は、設定ファイルの `env` を確かめる |
| 「EpgTimer.exe.xml を読めませんでした」 | パスが違う。EpgTimer.exe と同じフォルダのファイルを、指定し直す |
| 「SQL Server への接続を確立しているときに…エラー」 | SQL Server に届いていない。EpgTimer の「録画ログ」タブで、「DB接続テスト」が成功するか、確かめる。成功するのに失敗するなら、EpgTimer と同じ Windows アカウントで、動かしているか確かめる |
| 検索ログの一覧が空 | EpgTimer の「検索ログ」に、検索ログが、まだ無い |
| 録画ログが空、または古い | EpgTimer の「録画ログ」(「録画・検索ログを有効にする」)が、有効か確かめる。録画ログの更新は、ネットワークモードではない EpgTimer だけが行う |
| ツールが、Claude Code に出てこない | Claude Code を再起動する。`claude mcp list` で、`edcb-log` が登録されているか確かめる |
| ツールが、Claude Desktop に出てこない | Claude Desktop を、完全に終了してから、起動し直す。設定ファイルの JSON の書き間違い(`\` を `\\` にしていない、`,` の過不足)、パスが相対パスになっていないか、確かめる。`dotnet` が見つからないときは、`"command"` を `"C:\\Program Files\\dotnet\\dotnet.exe"` のように、フルパスにする |
| スマホの会話が、PC ではなく、別の環境(`/home/user` などの Linux のパス、Google Drive や Gmail の検索)で答える | スマホの通常の会話(チャット)に頼んでいる。PC の Claude Code には、つながっていない(「クラウドセッション」と答えることもある)。Claude アプリの「Code」タブを開き、「最近のセッション」から、PC のセッション(名前は `PC名-英単語-英単語`、下の行に、フォルダ名とブランチ名)を選んだ会話で頼む |
| スマホの「Code」タブの「最近のセッション」に、PC のセッションが出ない | PC で、Remote Control が有効になっていない(`claude --remote-control` で起動する、または、起動中に `/remote-control` を実行する)。または、**API キーでログインしている**(`/remote-control` で「Remote Control requires claude.ai subscription auth.」と出る)。`claude auth status` で `authMethod` が `api_key` なら、Remote Control は使えない。環境変数 `ANTHROPIC_API_KEY` があると、claude.ai のログインより優先される。そのターミナルだけ、環境変数を外して(PowerShell: `Remove-Item Env:ANTHROPIC_API_KEY`)、`claude` を起動する。claude.ai のログインが残っていれば、そのまま使える(`claude auth status` で `authMethod` が `claude.ai` になる)。残っていなければ、`/login` でログインする |
| 原因が分からない(Claude Desktop) | ログを見る。Claude Desktop の「Help」→「Troubleshooting」→「Show Logs」で開く。`mcp.log`(接続の記録)と、`mcp-server-edcb-log.log`(このプログラムの、標準エラー出力)がある。場所は、通常は `%APPDATA%\Claude\logs` だが、Microsoft Store 版では、違うことがある |

`EpgTimer.exe.xml` を、MCP サーバーから読めない場合(別の PC にある場合など)だけ、環境変数 `EDCB_SQL_DATASOURCE` で、接続先を直接指定できます(詳細は、下の「接続先の決まり方」)。

---

# 詳細仕様(開発者向け)

ここから先は、実装・拡張・保守をする人向けです。使うだけなら、読む必要はありません。

## 構成

stdio で動く、ローカル専用の MCP サーバーです(標準入出力で JSON-RPC。待ち受けるポートは無し。ログは標準エラー。警告以上だけ)。stdio のローカル MCP サーバーに対応するクライアントなら、使える(Claude Code、Claude Desktop など)。

確認したこと: MCP のプロトコル(initialize、tools/list、tools/call)を、標準入出力で直接実行(実際の録画ログに対して)。Claude Desktop の起動方法(設定ファイルの `command` `args` `env` を読んで、シェルを通さずに起動し、作業フォルダに依存しない)の再現。iPhone の Claude アプリから、Remote Control(PC の Claude Code で `/remote-control` を実行して有効にしたセッション)に接続し、検索ログの一覧を取得できることを確認した。**Claude Desktop の実機での確認は、していない。**

ネットワークで待ち受ける機能(HTTP、OAuth など)は、持たない。EDCB 側の TCP 接続(CtrlCmd)には認証が無く、公開すると、誰でも操作できてしまうため、公開用の作りは、意図して、作らない。スマホなどの遠隔からの利用は、Claude Code の Remote Control に任せる(PC から外向きの HTTPS だけ)。

| ファイル | 役割 |
|---|---|
| `Program.cs` | 起動。MCP サーバーとツールの登録 |
| `EdcbDb.cs` | SQL Server への読み取り専用の接続。接続先の決定 |
| `Common.cs` | 録画ログの状態、ジャンル名、JSON の出力、番組を特定する値 |
| `RecLogTools.cs` | 録画ログのツール(`rec_log_check` / `rec_log_search` / `rec_log_get`)と、録画ログの一覧の保持 |
| `SearchLogTools.cs` | 検索ログのツール(`search_log_list` / `search_log_results` / `search_log_notwords`) |
| `..\..\EpgTimer\EpgTimer\Common\TitleMatcher.cs` | 録画済み判定の本体。EpgTimer と**同じソース**を、ビルドに取り込む(`EdcbLogMcp.csproj` の `Compile Include` + `Link`) |

net10.0。パッケージは、`ModelContextProtocol` 2.5.0(net10 / net11 向け)、`Microsoft.Data.SqlClient` 6.1.8、`Microsoft.Extensions.Hosting` 10.0.16。

別のフォルダに置くなら、`dotnet publish -c Release -o <フォルダ>` を使います(フレームワーク依存。.NET 10 ランタイムが必要)。

## ツール

全て `readOnlyHint=true`、`destructiveHint=false`、`idempotentHint=true`、`openWorldHint=false`。結果は、JSON の文字列(日本語はエスケープしない)で返す。失敗は `{"error": "…"}`。

状態の名前: `予約済み` `録画完了` `視聴済み` `録画異常` `無効登録` `不明` `放送中止`、記録なしは `NONE`。状態の引数は、「録画完了,視聴済み」のように、名前(または数値)を `,` `、` 空白 `|` で区切る。

### rec_log_check

番組名から、EpgTimer の「番組名を録画ログ検索」(TitleMatcher)が「同じ番組」とみなす録画ログを返す。

| 引数 | 内容 |
|---|---|
| `title` (必須) | 番組名(EPG のまま。`[新]` `[字]` などの記号も付けたままでよい) |
| `genre` | ジャンルの大分類の番号の配列(0=ニュース・報道 … 15=その他)。省略すると、ジャンルでは絞らない |
| `maxCandidates` | `matches` と `similarButDifferent` の最大件数(1〜50、既定5) |

返す値: `query`(番組名と、TitleMatcher が分解した `key`)、`judgedRecorded`、`judgedAs`(最も新しい一致)、`matchCount`、`matches`(一致。新しい順)、`similarButDifferent`(番組名が近いのに、別の回とされたもの。誤判定の点検用)、`cancelledMatchesIgnored`(一致したが、放送中止なので無視した件数)、`sameSeriesRejectedByGenre`、`scope`。シリーズ名が残らない番組名は、`{"comparable": false, "message": …}`。

### rec_log_search

| 引数 | 内容 |
|---|---|
| `title` | 番組名の部分一致(SQL の LIKE)。空白区切りで AND。表記ゆれは吸収しない |
| `status` | 状態で絞る |
| `from` / `to` | 放送日で絞る(`from` 以上、`to` 未満) |
| `limit` / `offset` | 1〜200(既定20) / 既定0 |

返す値: `total`、`offset`、`count`、`results`(`id` `status` `start` `title` `genre`)。新しい順。

### rec_log_get

| 引数 | 内容 |
|---|---|
| `id` (必須) | 録画ログの ID |
| `includeDescription` | 番組情報の説明文も返す(既定 false。400文字まで) |

返す値: `id` `status` `epgAutoUpdate` `lastUpdate` `ids`(放送局 ID・イベント ID) `start` `durationMinutes` `title` `titleKey` `genre`、(求めた時だけ)`description`。

### search_log_list

引数なし。返す値: `searchLogs`(`id` `name` `keyword` `notKeyword` `regex` `titleOnly` `tabId` `lastUpdate` `resultTotal` `resultUnchecked` `resultsByStatus` `notWordCount`)。

### search_log_results

| 引数 | 内容 |
|---|---|
| `searchLogId` (必須) | 検索ログの ID |
| `status` | 状態で絞る。記録なしは `NONE` |
| `onlyUnchecked` | チェック済みを除く(既定 false) |
| `limit` / `offset` | 1〜200(既定50) / 既定0 |
| `includeDescription` | 説明文も返す(既定 false) |

返す値: `total`、`offset`、`count`、`results`(`id` `status` `checked` `start` `title` `genre`)。放送日時の順。

### search_log_notwords

引数: `searchLogId` (必須)。返す値: `notWords`(`word` `titleOnly` `regex`)。

## 接続先の決まり方

接続先は、EpgTimer の「録画ログ」の設定(`RecLog_DB_MachineName` / `RecLog_DB_InstanceName`)と同じ。この設定は、EpgTimer.exe と同じフォルダの `EpgTimer.exe.xml` に保存される。

| 環境変数 | 内容 |
|---|---|
| `EDCB_EPGTIMER_XML` | `EpgTimer.exe.xml` のパス(通常は、これだけ)。コンピュータ名が空ならこの PC、インスタンス名が空なら既定のインスタンス(EpgTimer と同じ扱い。要素が無い場合のインスタンス名は `SQLEXPRESS`) |
| `EDCB_SQL_DATASOURCE` | 例外用。`EpgTimer.exe.xml` を読めない場合だけ、接続先を直接指定する(例: `MYPC`、`MYPC\SQLEXPRESS`)。指定すると、こちらが優先 |

- データベース名は `EDCB` 固定(EpgTimer も固定で、設定項目は無い)。
- Windows 認証。`TrustServerCertificate=True`、`Encrypt=Optional`、`ApplicationIntent=ReadOnly`、`ApplicationName=EdcbLogMcp`、接続の待ち時間 10 秒。
- 環境変数は、起動時に1回だけ読む。設定を変えたら、MCP サーバーを起動し直す(Claude Code を再起動する)。

## 安全性

- 発行する SQL は SELECT だけ。`SELECT` で始まらない文、複数の文(`;`)、`SELECT … INTO` は、DB に接続する前に拒否する(`EdcbDb.QueryAsync`)。
- 値は、全て SQL のパラメータで渡す。連結するのは、固定の文と、整数だけの `IN (…)` のみ。`LIKE` の検索語は、`% _ [ \` をエスケープする。
- 録画ログの `comment` 列と `recFilePath` 列は、どの SQL でも読まない。`SELECT *` も使わない。
- `READ UNCOMMITTED` で読み、EpgTimer の書き込みを待たせない。
- 1回に返す件数は、200件まで(`rec_log_check` の候補は50件まで)。説明文は、400文字まで。
- SQL Server 側でも守るなら、読み取りだけを許したアカウント(`db_datareader`)で動かす。

## 録画済み判定(rec_log_check)の仕様

- 判定の本体は、EpgTimer と同じ `TitleMatcher.cs`。EpgTimer(.NET Framework)と、このプログラム(.NET 10)で、実際の録画ログの番組名による、分解結果と判定結果が同じことを、確認してある。
- EpgTimer の「番組名を録画ログ検索」は、**先に、録画ログの SQL 検索(トリムワードを除いた語)を行い、見つからなかったものだけを、TitleMatcher にかける**。【見出し】のあるタイトルは、SQL 検索を通らず、TitleMatcher だけで決まる。`rec_log_check` が返すのは、**TitleMatcher の段階だけ**(`scope` にも、そう書く)。
- 録画ログの一覧(状態・放送日時・番組名・ジャンル)は、最初に1回だけ読み、60秒間、保持する。
- 照合の条件(放送中止の記録を飛ばす、ジャンルの一致)は、EpgTimer の `TitleIndex.cs` の `FindSame` と同じ。**`FindSame` の条件を変えたら、`RecLogTools.cs` の `RecLogCheck` も合わせる。**
- `Common.cs` の `RecStatus` の値は、EpgTimer の `RecLogItem.RecodeStatuses` と同じ(DB にそのまま保存されている値)。

## 返す情報(個人の記録)

返す: 番組名、状態、放送日時、ジャンル、放送局 ID・イベント ID、録画ログの ID と更新日時、(求められた時だけ)説明文。返さない: コメント、録画ファイルのパス。テストの出力には、番組名などを出さない。
