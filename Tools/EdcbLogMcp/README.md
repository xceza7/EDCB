# EdcbLogMcp

EDCB の「録画ログ」「検索ログ」と、番組表・予約一覧・自動予約登録を、AI(Claude Code、Claude Desktop など)に**調べさせる**ための、追加のプログラムです。頼んだ時だけ、予約もさせられます。

- **書き込むのは、頼んだ時だけです。** できるのは、予約の追加・削除、予約の有効/無効の切り替え、検索ログの「チェック済み」と、検索条件(放送局、キーワード、除外キーワード)の変更です。それ以外は読み取り専用で、自動予約登録の変更や、録画ファイルの削除など、ほかの EDCB の操作はできません。
- **無くても困りません。** このプログラムが無くても、EDCB は今までどおり使えます。AI は、人間の操作の代わりではなく、上乗せです。
- **ネットワークに公開しません。** AI を動かす PC の中だけで動きます。外出先からは、スマホの Claude アプリで、その PC の Claude Code を操作して使います(Google Antigravity でも使えます。下の「スマホから使う」)。

主な使い道は、「検索ログ」の**録画済み判定が正しいかの点検**です。「録画済みと表示されているのに、別の回では?」「録画済みと表示されないのに、録画済みでは?」といった疑いを、AI に調べさせて、結果を、人間が判断します。

---

# 使い方(ユーザー向け)

## できること

Claude Code や Claude Desktop に、日本語で頼みます。

- 「検索ログの一覧を見せて」
- 「確認すべき検索結果はある?」
- 「検索ログの未確認の番組を、録画済みを除いて見せて」(EpgTimer の「番組名を録画ログ検索」ボタンと同じ判定をします。状態列は書き換えません)
- 「検索ログ『○○』で、録画済みと表示されている番組の中に、別の回なのに録画済みとされているものがないか、点検して」
- 「検索ログ『○○』で、録画済みの表示が無い番組のうち、本当は録画済みのものがないか、調べて」
- 「検索ログの録画済みと予約済みは、チェック済みにして」(放送前の番組のうち、予約済み・録画完了・視聴済み・無効登録のものが対象。EpgTimer を開いている場合は、検索ログを読み直してください)
- 「検索ログの『○○』の番組を予約して」(頼んだ番組だけを予約します。録画設定は、録画プリセット「デフォルト」。「無効で予約して」と頼むと、録画されない「無効」の予約にします。サーバーの番組表と番組名が違う番組、放送が終わった番組は、予約しません)
- 「予約一覧を見せて」「録画できない予約はある?」
- 「予約のうち、もう録画済みのものは?」(番組名に話数も副題も無い番組は、どの回か分からないので、別の回かもしれないものとして示します)
- 「自動予約登録の一覧を見せて」「自動予約登録のうち、当たる番組が無いものは?」(見るだけです。自動予約登録の変更・削除は、EpgTimer で行います)
- 「明日の夜の、BS の映画を探して」「『○○』の放送予定はある?」(番組表の全体から、これから放送される番組を探します。予約済みか、録画済みかも示します)
- 「今の検索結果の、2番目を予約して」「無効で登録して」(検索で見つけた番組を予約します。検索ログの番組の予約と、同じ動作です)
- 「『○○』の予約を無効にして」「有効に戻して」(予約一覧に残したまま、録画しないようにします。ほかの録画設定は変わりません)
- 「『○○』の予約を削除して」(元には戻せず、予約し直すことになります。迷う時は、無効にします)
- 「『テスト番組』の録画ログを、新しい順に10件見せて」
- 「おすすめ番組に付けたコメントを読んで、選び方の改善点を挙げて」(EpgTimer の検索ログの「おすすめ番組」で、番組に付けたコメントを読みます。読むだけです)
- 「『テスト番組 #3「題名」』は、どの録画と同じ番組とみなされる?」

一覧や検索結果は、総数と、概要(日時・番組名・放送局など)を、10件ずつ示します。続きは「続きを見せて」、まとめて見たい時は「全部見せて」「30件見せて」のように頼みます。

件数が多い時は、日付・放送の種類(地デジ/BS/CS)・ジャンルごとの件数も分かるので、それを見て、続けて絞り込めます。前に頼んだ条件に、足していきます。

- 「BSだけにして」「NHKだけ」「ドラマだけ」「番組名に『○○』が入るものだけ」
- 「明日の分だけ」「土日の夜7時から11時まで」「金曜の深夜だけ」
- 「予約済みと録画済みは除いて」(番組表の検索で使えます。どの回か分からない番組は、録画済みかもしれない印を付けて、残します)
- 「自動予約登録のうち、無効のものだけ」

予約の追加・削除と、有効/無効の切り替えは、AI が対象の番組を示し、あなたが了承してから行います。時間の重なる予約でチューナーが足りなくなり、前からあった予約が録画できなくなる時は、その予約も伝えます。次の予約は、断ります。

- **録画中か、間もなく録画が始まる予約**は、無効にも削除にもしません。録画が、途中で止まるためです。
- **自動予約登録の条件に合う予約**は、削除しません。消しても、サーバーが作り直すためです。録画しないなら、無効にします。

検索ログは、**これから放送される番組**に、録画すべきものが無いかを確かめるためのものです。AI は、特に頼まなければ、放送が終わった番組を見ません(件数にも数えません)。過去を調べたいときだけ、そう頼みます(例: 「放送終了分について調べて」)。

AI が出した指摘は、あくまで参考です。判定を直すかどうかは、人間が決めます。直すときは、EpgTimer の検索ログの検索結果を右クリックして、「録画ステータス変更」で、手動で直します。

## スマホから使う(外出先から)

外出先から調べたいときは、**Claude Code の Remote Control** を使います。スマホの Claude アプリから、家の PC で動いている Claude Code に頼めます。実際に動くのは PC の上で、スマホは会話の画面です。

- PC から外向きの HTTPS で通信するだけで、外からの接続を受けるポートは開きません。EDCB や SQL Server を、インターネットに公開する必要はありません。
- 遠隔にするのは Claude Code の Remote Control で、このプログラムではありません。このプログラムは、その Claude Code が、録画ログ・検索ログ・番組表を読み、予約などの操作をできるようにします。

**手順**

1. 下の「準備」を済ませます。
2. PC で、Claude Code の会話の中で、`/remote-control` を実行します(`claude --remote-control` で起動してもかまいません)。
3. スマホの Claude アプリの「Code」タブを開き、「**最近のセッション**」から、PC のセッションをタップします。名前は `PC名-英単語-英単語` で、その下の行に、フォルダ名とブランチ名(例: `EDCB · master`)が出ます。「デバイス」の欄、「新規セッション」、通常のチャットは、使いません。
4. 「検索ログの一覧を見せて」のように頼みます。

**条件・注意**

- PC を起動したままにして、`claude` を動かし続けます。閉じると、つながらなくなります。
- Claude の有料プランで、claude.ai にログインします。API キーでは、使えません(<https://code.claude.com/docs/en/remote-control>)。
- `edcb-log` は、登録したフォルダでだけ使えます。Remote Control は、登録したフォルダで起動します(「準備」の手順2)。
- 書き込むツールは、`search_log_mark_checked` `search_log_edit` `search_log_reserve` `program_reserve` `reserve_set_enabled` `reserve_delete` の6つです。ほかは、読み取り専用です。読み取りの確認を出さないようにするには、`permissions.allow` に、読み取り専用のツールを、1つずつ加えます(例: `mcp__edcb-log__program_search`)。`mcp__edcb-log` とだけ書くと、予約の削除も、確認なしで実行されるようになります。

**Claude Desktop の「Code」タブで使う場合**

- Claude Code の登録を、そのまま使えます。新規セッションで、プロジェクトフォルダに、登録したフォルダを選びます。環境は「ローカル」のままにします(「クラウド」は、PC の外で動くため、使えません)。
- 新規セッションでは、**先に何か1回会話してから**(「こんにちは」など)、`/remote-control` を実行します。先に実行すると、5分以上たっても、始まりません。
- 環境変数 `ANTHROPIC_API_KEY` が、Windows のユーザー環境変数にあっても、使えます。

**Google Antigravity で使う場合**

Claude Code の代わりに、Antigravity の CLI(`agy`)と、スマホの Google Antigravity アプリ(iOS 26 以降、Android 14 以降)でも使えます(<https://antigravity.google/docs/remote-control>)。

1. 下の「準備」の手順1で、ビルドします。
2. PC で、Antigravity に登録します(最初の1回だけ。どのフォルダでも使えます)。

   ```
   agy mcp add -e EDCB_EPGTIMER_XML=C:\...\EpgTimer.exe.xml edcb-log -- dotnet C:\...\EdcbLogMcp.dll
   ```

3. PC で、`agy --remote-control` を実行します。使う間は、ターミナルを開いたままにします。閉じると、接続も終わります。
4. スマホの Antigravity アプリに、PC の `agy` と同じ Google アカウントでログインし、デバイスの一覧から PC を選びます。
5. 「検索ログの一覧を見せて」のように頼みます。ツールの実行の許可を求められたら、許可します。

- 書き込むツール(`search_log_mark_checked` `search_log_edit` `search_log_reserve` `program_reserve` `reserve_set_enabled` `reserve_delete`)は、「常に許可」にせず、内容を見て、その都度許可します。
- `agy remote-control start` は、常駐して、PC の起動時にも動きます。使うときだけつなぐなら、実行しません。

## 準備(最初の1回)

**必要なもの**

- .NET の SDK(ビルド用。10 以降)と、.NET 10 のランタイム(実行用)。`dotnet --list-sdks` と `dotnet --list-runtimes` で確かめます。SDK 10 には、ランタイム 10 が含まれます。10 より新しい SDK だけの場合は、ランタイム 10 を別に入れます。
- EpgTimer の「録画ログ」を有効にした SQL Server(EpgTimer の「録画ログ」タブで、「DB接続テスト」が成功する状態)
- Claude Code、または Claude Desktop

この準備は、Claude Code に頼むこともできます(下の「Claude Code に頼む場合」)。

**手順**

1. **ビルドします。**

   ```
   cd Tools\EdcbLogMcp
   dotnet build -c Release
   ```

   できあがるのは、`Tools\EdcbLogMcp\bin\Release\net10.0\EdcbLogMcp.dll` です。

2. **Claude Code に登録します。** 次の2つのパスを、自分の環境に合わせて書き、コマンドを実行します。

   ```
   claude mcp add edcb-log -e EDCB_EPGTIMER_XML=C:\...\EpgTimer.exe.xml -- dotnet C:\...\EdcbLogMcp.dll
   ```

   - `EpgTimer.exe.xml` は、**EpgTimer.exe と同じフォルダ**にあるファイルです。EpgTimer の「録画ログ」タブの設定(SQLServer のコンピュータ名・インスタンス名)が、保存されています。MCP サーバーは、これを読んで、EpgTimer と同じ SQL Server につなぎます。
   - `EdcbLogMcp.dll` は、手順1でできたファイルです。
   - `claude mcp add` は、既定では、**実行したフォルダだけ**に登録します。別のフォルダで起動した Claude Code では、見えません。どのフォルダでも使うときは、`add` の直後に `--scope user` を付けます(`claude mcp add --scope user edcb-log …`)。この場合は、あなたの Claude の設定に、全体で、登録されます。

3. **確かめます。** Claude Code を再起動して、「検索ログの一覧を見せて」と頼みます。一覧が出れば、成功です。

**ヒント**

- EpgTimer を動かしている PC で、Claude Code や Claude Desktop も動かすのが、一番簡単です。
- 接続は、Windows 認証です。EpgTimer と同じ Windows アカウントで、動かしてください。

## Claude Code に頼む場合

ビルドと登録は、Claude Code に頼めます。Claude Code を、このリポジトリのフォルダで起動して、次のように頼みます(`C:\...` は、自分の環境のパスに直します)。

```
Tools\EdcbLogMcp\README.md を読んで、MCP サーバー(edcb-log)の準備をしてください。
- .NET の SDK(10 以降)と、.NET 10 のランタイムが入っているか、`dotnet --list-sdks` と `dotnet --list-runtimes` で確かめてください。足りなければ、入れ方を教えてください(勝手に入れないでください)。
- ビルドしてください。
- EpgTimer.exe.xml は C:\...\EpgTimer.exe.xml にあります。
- Claude Code に登録してください。実行する前に、コマンドを見せて、私の許可を得てください。
- 終わったら、私が確かめる手順を教えてください。
```

次のことは、**人間が行います**。

- Claude Code の再起動(アプリは、自分自身を再起動できません)
- EpgTimer の「録画ログ」を有効にして、「DB接続テスト」を成功させること
- .NET の SDK・ランタイムのインストール(管理者の許可が要る場合があります)

登録は、あなたの Claude の設定を変えます。Claude Code に頼むときも、実行前の確認を、頼んでおいてください。AI が使えない場合は、上の「準備」の手順を、自分で行えば、同じことができます。

## 個人の記録について

録画ログには、見た番組・録画した番組の履歴が入っています。AI に調べさせると、その一部が、**AI に渡ります**。AI が外部のサービスなら、そこへ送られます。使う前に、Claude Code や Claude Desktop などの、データの扱いを確認してください。スマホから使う場合(Remote Control)は、ツールの活動を含む会話の記録が、Anthropic のサーバーにも保存されると、公式に説明されています。Antigravity を使う場合は、Google に送られます。

渡るのは、番組名・状態(録画済みなど)・放送日時・ジャンル・番組情報の説明文と詳細情報(必要な時だけ)と、番組表の検索結果・予約一覧・自動予約登録の条件・録画設定(録画フォルダ、録画後バッチのパスを含む)です。「おすすめ番組」に付けたコメントを読ませると、コメントと、その時のおすすめの理由・点数・手がかりにした番組も渡ります。この中には、録画した番組名と、番組に付けた評価が含まれることがあります。録画ログの「コメント」と、録画ファイルのパスは、渡りません。

## うまく動かないとき

| 表示・症状 | 原因と対処 |
|---|---|
| 「接続先が未設定です」 | 登録の `EDCB_EPGTIMER_XML` が、抜けている。`claude mcp remove edcb-log` のあと、もう一度 `claude mcp add` を実行する |
| 「EpgTimer.exe.xml を読めませんでした」 | パスが違う。EpgTimer.exe と同じフォルダのファイルを、指定し直す |
| 「SQL Server への接続を確立しているときに…エラー」 | SQL Server に届いていない。EpgTimer の「録画ログ」タブで、「DB接続テスト」が成功するか、確かめる。成功するのに失敗するなら、EpgTimer と同じ Windows アカウントで、動かしているか確かめる |
| 検索ログの一覧が空 | EpgTimer の「検索ログ」に、検索ログが、まだ無い |
| 録画ログが空、または古い | EpgTimer の「録画ログ」(「録画・検索ログを有効にする」)が、有効か確かめる。録画ログの更新は、ネットワークモードではない EpgTimer だけが行う |
| ツールが、Claude Code に出てこない | Claude Code を再起動する。`claude mcp list` で、`edcb-log` が登録されているか確かめる。登録は、実行したフォルダだけに効く |
| スマホの会話が、PC ではなく、別の環境(`/home/user` などの Linux のパス、Google Drive や Gmail の検索)で答える | スマホの通常のチャットか、クラウドのセッションに頼んでいる。「Code」タブの「最近のセッション」から、PC のセッションを選ぶ |
| 「最近のセッション」に、PC のセッションが出ない | PC で、`/remote-control` を実行していない。または、API キーでログインしている(`/remote-control` で「Remote Control requires claude.ai subscription auth.」と出る。`claude auth status` の `authMethod` が `api_key`)。そのターミナルだけ、環境変数 `ANTHROPIC_API_KEY` を外して(PowerShell: `Remove-Item Env:ANTHROPIC_API_KEY`)、`claude` を起動し直す。claude.ai のログインが残っていなければ、`/login` でログインする |
| Claude Desktop の Code タブで、`/remote-control` を実行しても、始まらない | 先に、何か1回、会話してから、実行する |

`EpgTimer.exe.xml` を、MCP サーバーから読めない場合(別の PC にある場合など)だけ、環境変数 `EDCB_SQL_DATASOURCE` で、接続先を直接指定できます(詳細は、下の「接続先の決まり方」)。

---

# 詳細仕様(開発者向け)

ここから先は、実装・拡張・保守をする人向けです。使うだけなら、読む必要はありません。

## 構成

stdio で動く、ローカル専用の MCP サーバーです(標準入出力で JSON-RPC。待ち受けるポートは無し。ログは標準エラー。警告以上だけ)。stdio のローカル MCP サーバーに対応するクライアントなら、使えます。

ネットワークで待ち受ける機能(HTTP、OAuth など)は、持たない。EDCB 側の TCP 接続(CtrlCmd)には認証が無く、公開すると、誰でも操作できてしまうため、公開用の作りは、意図して、作らない。スマホなどの遠隔からの利用は、Claude Code や Antigravity の Remote Control に任せる。

| ファイル | 役割 |
|---|---|
| `Program.cs` | 起動。MCP サーバーとツールの登録 |
| `EdcbDb.cs` | SQL Server への接続(SELECT と、チェック済みにする固定の UPDATE)。接続先の決定 |
| `Common.cs` | 録画ログの状態、ジャンル名、JSON の出力、一覧の件数の決まり、番組を特定する値 |
| `RecLogTools.cs` | 録画ログのツール(`rec_log_check` / `rec_log_search` / `rec_log_get`)と、録画ログの一覧の保持 |
| `SearchLogTools.cs` | 検索ログのツール(`search_log_list` / `search_log_results` / `search_log_notwords`) |
| `SearchLogEditTools.cs` | 検索ログの検索条件を変えるツール(`search_log_edit`) |
| `RecordedCheckTools.cs` | 録画済み判定とチェックのツール(`search_log_check_recorded` / `search_log_mark_checked`) |
| `RecommendTools.cs` | 「おすすめ番組」へのコメントの一覧(`recommend_comment_list`) |
| `ReserveTools.cs` | 検索ログの番組の予約(`search_log_reserve`)と、予約の追加の本体 |
| `ReserveListTools.cs` | 予約一覧と自動予約登録の一覧(`reserve_list` / `auto_add_list`) |
| `ReserveChangeTools.cs` | 今ある予約の有効/無効と削除(`reserve_set_enabled` / `reserve_delete`) |
| `ProgramTools.cs` | 番組表の検索と、見つけた番組の予約(`program_search` / `program_reserve`) |
| `ProgramFilter.cs` | 一覧に共通の絞り込み(番組名、放送局、ジャンル、日時など)と、内訳(`breakdown`) |
| `SrvConnection.cs` | EpgTimerSrv への接続と、チャンネル一覧・録画プリセットの読み込み |
| `..\..\EpgTimer\EpgTimer\Common\CtrlCmd.cs` ほか | EpgTimerSrv との通信。`CtrlCmdDef.cs` `DefineEnum.cs` `CopyObj.cs` `EpgContentDataEx.cs` と共に、EpgTimer と**同じソース**を取り込む。足りない定義は `CtrlCmdDefStub.cs` |
| `..\..\EpgTimer\EpgTimer\Common\TitleMatcher.cs` | 録画済み判定の本体。EpgTimer と**同じソース**を、ビルドに取り込む(`EdcbLogMcp.csproj` の `Compile Include` + `Link`) |

net10.0。パッケージは、`ModelContextProtocol` 2.5.0(net10 / net11 向け)、`Microsoft.Data.SqlClient` 6.1.8、`Microsoft.Extensions.Hosting` 10.0.16。

別のフォルダに置くなら、`dotnet publish -c Release -o <フォルダ>` を使います(フレームワーク依存。.NET 10 ランタイムが必要)。

## ツール

`search_log_mark_checked` `search_log_edit` `search_log_reserve` `program_reserve` `reserve_set_enabled` `reserve_delete` は `readOnlyHint=false`、ほかは `readOnlyHint=true`。`search_log_edit` `reserve_set_enabled` `reserve_delete` だけ `destructiveHint=true`。全て `idempotentHint=true`、`openWorldHint=false`。結果は、JSON の文字列(日本語はエスケープしない)で返す。失敗は `{"error": "…"}`。

状態の名前: `予約済み` `録画完了` `視聴済み` `録画異常` `無効登録` `不明` `放送中止`、記録なしは `NONE`。状態の引数は、「録画完了,視聴済み」のように、名前(または数値)を `,` `、` 空白 `|` で区切る。

### 件数と続き

一覧を返すツール(`rec_log_search` `search_log_results` `search_log_check_recorded` `search_log_mark_checked` `reserve_list` `auto_add_list` `program_search` `recommend_comment_list`)は、既定で10件を返す。`total`(`search_log_mark_checked` は `matched`)が総数で、続きがある時だけ、次に指定する `offset` が `nextOffset` に入る。既定の件数と上限は、`Common.cs` の `Out.DefaultLimit` と `Out.MaxLimit`。

見せ方は、MCP の `instructions`(`Program.cs`)で、AI に伝える。指示が無ければ、総数と概要を10件ずつ見せ、件数の指示があれば従う。数える時や、条件に合うものを探す・点検する時は、最初の10件だけで答えず、件数の項目か、絞り込みの引数を使うか、`limit` を増やして最後まで調べる。

### 絞り込みと内訳

`reserve_list` `search_log_results` `search_log_check_recorded` に共通の、番組の絞り込み(`ProgramFilter.cs`)。指定した条件の、全てに合う番組だけを返す。`total` は、絞り込んだ後の数。

| 引数 | 内容 |
|---|---|
| `title` | 番組名に含まれる語。空白で区切ると AND、`\|` で区切ると OR。全角・半角と、大文字・小文字は区別しない |
| `station` | 放送局名の一部。`,` で区切ると、どれか。全角・半角と空白の違いは無視。無い局が1つでもあれば、エラーにする |
| `network` | `地デジ` `BS` `CS` `その他`。`,` で区切ると、どれか |
| `genre` | ジャンルの大分類の番号の配列(`rec_log_check` と同じ番号)。どれかに当たる番組 |
| `from` / `to` | 開始日時(`from` 以上、`to` 未満) |
| `days` | 始まる日の曜日(`土日`、`月水金`、`平日` など) |
| `time` | 始まる時刻の範囲(`19:00-23:00` など。終わりの時刻は含まない)。`22:00-02:00` や `24:00-27:00` のように、日付をまたいでもよい。その時の `days` は、範囲の始まりの日の曜日(`土` と `22:00-02:00` なら、土曜の22時から、日曜の2時まで) |

`program_search` にも、同じ引数がある(番組名の代わりに `keyword`)。開始時刻が未定の番組は、日時の条件を指定すると、含まれない。

総数が10件より多く、続きがある時は、最初の結果に `breakdown`(内訳)が付く。`dates`(日付ごと。15日以上にわたる時は月ごと、25か月以上なら年ごと)、`networks`、`genres`(ジャンルが複数の番組は、それぞれに数える)、`statuses`(録画ログと検索ログの状態)のうち、2種類以上に分かれるもの。どれも、引数で絞れる。`rec_log_search` では `dates` と `statuses`。

放送局の名前は、データベースには無いので、EpgTimerSrv のチャンネル一覧から取る。つながらない時、検索ログのツールは `stationError` を付けて、放送局名の無い結果を返す(`station` で絞ることはできない)。

### rec_log_check

番組名から、EpgTimer の「番組名を録画ログ検索」(TitleMatcher)が「同じ番組」とみなす録画ログを返す。番組名だけで判定し、番組の説明も使う判定(番組名が書き換えられた再放送)は含まない。

| 引数 | 内容 |
|---|---|
| `title` (必須) | 番組名(EPG のまま。`[新]` `[字]` などの記号も付けたままでよい) |
| `genre` | ジャンルの大分類の番号の配列(0=ニュース・報道 … 15=その他)。省略すると、ジャンルでは絞らない |
| `maxCandidates` | `matches` と `similarButDifferent` の最大件数(1〜50、既定5) |

返す値: `query`(番組名と、TitleMatcher が分解した `key`)、`judgedRecorded`、`judgedAs`(判定の根拠にした記録。最も新しい一致だが、それが「不明」などでも、同じ回を録画していれば、録画した記録)、`matchCount`、`matches`(一致。新しい順)、`similarButDifferent`(番組名が近いのに、別の回とされたもの。誤判定の点検用)、`cancelledMatchesIgnored`(一致したが、放送中止なので無視した件数)、`sameSeriesRejectedByGenre`、`scope`。シリーズ名が残らない番組名は、`{"comparable": false, "message": …}`。

### rec_log_search

| 引数 | 内容 |
|---|---|
| `title` | 番組名の部分一致(SQL の LIKE)。空白区切りで AND。表記ゆれは吸収しない |
| `keyword` | 番組名・説明・詳細情報のどれかの部分一致(SQL の LIKE)。空白区切りで AND、`\|` 区切りで OR。表記ゆれは吸収しない |
| `searchDetail` | `keyword` を、詳細情報からも探す(既定 `true`)。毎回同じ番組紹介に当たって、件数が多すぎる時は `false` |
| `status` | 状態で絞る |
| `from` / `to` | 放送日で絞る(`from` 以上、`to` 未満) |
| `includeDescription` | 説明文も返す(既定 `false`。400文字まで) |
| `includeDetail` | 詳細情報(番組内容、出演者など)も返す(既定 `false`。3000文字まで) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |

返す値: `total`、`offset`、`count`、`nextOffset`、`breakdown`、`results`(`id` `status` `start` `title` `genre` `description` `detail`)。新しい順。

- 条件は、全てに合うもの(`title` と `keyword` も、両方に合うもの)。
- `keyword` の対象は、EpgTimer の「録画ログ」タブの検索の「番組名」と「番組内容」と同じ。「コメント」と「録画ファイル名」は、探さない。

### rec_log_get

| 引数 | 内容 |
|---|---|
| `id` (必須) | 録画ログの ID |
| `includeDescription` | 番組情報の説明文も返す(既定 false。400文字まで) |

返す値: `id` `status` `epgAutoUpdate` `lastUpdate` `ids`(放送局 ID・イベント ID) `start` `durationMinutes` `title` `titleKey` `genre`、(求めた時だけ)`description`。

### search_log_list

| 引数 | 内容 |
|---|---|
| `broadcast` | 対象にする番組。`notEnded`=放送が終わっていない番組だけ(既定)、`ended`=放送が終わった番組だけ、`all`=全て |

返す値: `scope`、`stationError`、`searchLogs`(`id` `name`、検索条件、`tabId` `lastUpdate` `resultTotal` `resultUnchecked` `resultsByStatus` `notWordCount`)。件数は、`broadcast` に従う(「放送が終わった」の定義は、下の「検索ログの対象」)。

検索条件の項目は `auto_add_list` と同じ名前で、指定の無いものは出さない: `keyword` `notKeyword` `regex` `fuzzy` `titleOnly` `caseSensitive` `serviceCount` `services` `genres` `excludeGenres` `times` `excludeTimes` `durationMinutes` `broadcastType`。検索ログは、`services` の放送局だけを探す。放送局が20より多い時は、`services` の代わりに、放送の種類ごとの数 `servicesByNetwork` を返す。EpgTimerSrv につながらない時は、`stationError` が付き、放送局は `不明(32736-32736-1024)` のように番号で返す。

### search_log_results

| 引数 | 内容 |
|---|---|
| `searchLogId` (必須) | 検索ログの ID |
| `status` | 状態で絞る。記録なしは `NONE` |
| `onlyUnchecked` | チェック済みを除く(既定 false) |
| `title` `station` `network` `genre` `from` `to` `days` `time` | 絞り込み(上の「絞り込みと内訳」) |
| `broadcast` | `search_log_list` と同じ(`notEnded`(既定) / `ended` / `all`) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |
| `includeDescription` | 説明文も返す(既定 false) |

返す値: `scope`、`total`、`offset`、`count`、`breakdown`、`stationError`、`results`(`id` `status` `checked` `start` `title` `station` `genre`)。放送日時の順(`ended` の時だけ、新しい方から)。既定では、放送が終わっていない番組だけ。

### search_log_check_recorded

EpgTimer の「番組名を録画ログ検索」ボタンと同じ判定をして、結果を返す。何も書き込まないので、状態列は変わらない。対象は、ボタンと同じく、未チェックで状態が `NONE` の番組。

| 引数 | 内容 |
|---|---|
| `searchLogId` (必須) | 検索ログの ID |
| `show` | `found`=状態が付くものだけ(既定)、`notFound`=記録なしのままのもの、`all`=全て |
| `broadcast` | `search_log_list` と同じ(既定 `notEnded`) |
| `title` `station` `network` `genre` `from` `to` `days` `time` | 絞り込み(上の「絞り込みと内訳」) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |

番組名が書き換えられた再放送(`[再]`、または番組名に「選」が付いたもの)は、番組名が似ていて、番組の説明も同じ(40文字以上)録画があれば、同じ番組とみなす。

返す値: `judged`(絞り込んだ後の、判定した件数)、`found`、`notFound`、`foundByStatus`、`breakdown`、`stationError`、`results`(`id` `start` `title` `station` `status` `recLog`(根拠の録画))。

- 次の場合は、ボタンと結果が違うことがある: ジャンルの無い番組(`noGenre`。このツールでは一致しないが、EpgTimer で検索した直後のボタンは、ジャンルで絞らずに照合する)、EpgTimer が状態を変えて、まだ保存していない番組。

### search_log_edit

今ある検索ログ1件の、検索条件を変える。指定した項目だけを変える。検索ログの追加・削除、Notワード、ジャンルなどの変更はできない。

| 引数 | 内容 |
|---|---|
| `searchLogId` (必須) | 検索ログの ID |
| `name` (必須) | 検索ログの名前。違えば、何もしない |
| `addStations` / `removeStations` | 対象に加える / 外す放送局。名前(全体が同じ局があれば、その局だけ。無ければ、一部を含む局)か、番号(`4-16625-101`)。`,` で区切ると、複数 |
| `keyword` | 新しいキーワード。空にはできない |
| `notKeyword` | 新しい除外キーワード。空の文字列なら、除外を無くす |
| `apply` | `true` で書き込む。既定 `false` は内容の確認だけ |

返す値: `applied`、`changes`(変わる項目だけ。放送局は番号付き)、`serviceCount`、`matchCount`(変更前と後の、当たる番組の数。放送が終わっていないもので、Notワードで除く前)、`newPrograms` と `lostPrograms`(増える番組と減る番組の、総数と、早いものから10件)、書き込んだ時は `next`。

- 書き込みの直前に、読んだ時の条件と比べ、EpgTimer の画面などで変えられていたら、書き込まない。
- 検索結果を作るのは EpgTimer なので、書き込んだだけでは、検索結果は変わらない。EpgTimer の検索ログのタブで「全て検索」を押すと、条件を読み直して検索する(番組表が更新された後に、タブを開いた時も同じ)。
- EpgTimer は、条件を編集する時と Notワードを足す時に、データベースの今の条件を読み直す。編集画面を開いている間に、このツールで変えた時は、「更新」を押しても保存せずに知らせるので、変更は上書きされない。
- 正規表現の検索ログでは、キーワードの誤りを、書き込む前に確かめる。
- EpgTimerSrv への接続が必要。

### search_log_mark_checked

検索ログの検索結果をチェック済み(`confirmed`)にする。状態列は変えない。

| 引数 | 内容 |
|---|---|
| `apply` | `true` で書き込む。既定 `false` は対象を返すだけ |
| `searchLogId` | 検索ログの ID。省略すると全て |
| `statuses` | 対象にする状態。既定は「予約済み,録画完了,視聴済み,無効登録」 |
| `ids` | 検索結果の ID を指定してチェックする(状態・放送日時に関係なく)。指定すると、上の2つは使わない |
| `limit` / `offset` | `results` に返す件数。1〜200(既定10) / 既定0。チェックは、これに関係なく、`matched` の全てに付ける |

`ids` を省略した時の対象は、放送が終わっていない未チェックの番組のうち、状態が `statuses` のもの。状態が `NONE` の番組は、`search_log_check_recorded` と同じ照合で見つかった録画の状態で判断する。返す値: `applied`、`matched`、`marked`、`remainingUnchecked`、`results`。

### search_log_reserve

検索結果の番組を EpgTimerSrv に予約する。

| 引数 | 内容 |
|---|---|
| `resultId` (必須) | 検索結果の ID |
| `apply` | `true` で予約する。既定 `false` は内容を返すだけ |
| `presetId` | 録画プリセットの番号(既定0) |
| `disabled` | `true` で「無効」の予約にする(録画されない。既定 `false`) |

サーバーの現在の番組情報と照合し、番組が無い、番組名が違う(`[字]` などの記号と空白は無視。`[前]` `[後]` `[1]` などは区別する)、開始時刻が未定、放送が終わっている場合は、予約しない。同じ番組の予約があれば(サブチャンネルなどで同時に放送される、同じ番組の予約を含む)、追加しない。返す値: `reserved`、`program`、`preset`、`presets`(確認の時)、`reserve`、`alreadyReserved`、`warning`(予約が無効、チューナー不足)、`affected`(この予約のために、チューナーが足りなくなった、ほかの予約。サーバーは、時間が重なると、後から入れた予約を優先することがあるため)。

接続先: `EpgTimer.exe.xml` と同じフォルダに `EpgTimerSrv.exe` があれば、この PC のサーバー。無ければ、`NWServerIP` / `NWServerPort`。

### reserve_list

EpgTimerSrv の予約一覧を、開始時刻の順に返す。

| 引数 | 内容 |
|---|---|
| `show` | `all`=全て(既定)、`warning`=警告のあるもの(チューナー不足など)だけ、`recorded`=録画済みの同じ番組があるものだけ(`checkRecorded=true` とみなす)、`disabled`=無効のものだけ |
| `title` `station` `network` `genre` `from` `to` `days` `time` | 絞り込み(上の「絞り込みと内訳」) |
| `checkRecorded` | 同じ番組が録画済み(録画完了・視聴済み)かを、録画ログと照合する(既定 `false`。`false` なら SQL Server は使わない) |
| `includeSettings` | 録画設定も返す(既定 `false`) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |

返す値: `reserveCount`(全ての予約の数)、`disabledCount`、`warningCount`、`recordedCount`、`total`(`show` と絞り込みに合う数)、`breakdown`、`reserves`(`id` `start` `durationMinutes` `title` `station` `enabled` `kind` `matchedKeyword` `warning` `recorded` `recSetting`)。

- `kind` は、EpgTimer の予約方法と同じ(「キーワード予約」「プログラム自動予約」「個別予約(EPG)」「個別予約(プログラム)」)。`matchedKeyword` は、キーワード予約のコメントにあるキーワード。
- 録画済みの照合は、`search_log_check_recorded` と同じ規則。ただし、予約そのものが録画ログに「予約済み」で載っているので、録画完了・視聴済みだけを対象にする。ジャンルと番組の説明は、サーバーの番組情報から取る。ジャンルが無ければ、ジャンルでは絞らない。
- `recorded.episodeUnknown` は、予約の番組名に話数も副題も無く、番組の説明も同じではないもの(説明が40文字未満の場合を含む)。連続番組なら、別の回のことが多い。

### reserve_set_enabled

今ある予約1件を、無効(予約一覧に残るが、録画されない)にする、または有効に戻す。

| 引数 | 内容 |
|---|---|
| `reserveId` (必須) | 予約の ID(`reserve_list` の `id`) |
| `title` (必須) | 予約の番組名。違えば、何もしない(比べ方は `search_log_reserve` と同じ) |
| `enabled` (必須) | `false` で無効、`true` で有効 |
| `apply` | `true` で実行する。既定 `false` は対象を返すだけ |

サーバーから読んだ予約の、有効/無効だけを変えて送り返す。録画中か、間もなく始まる有効な予約は、無効にしない(下の「録画中の予約」)。放送が終わった予約は、有効にしない。返す値: `changed`、`alreadySet`、`reserve`、`warning`(チューナー不足と、「録画済みなら無効」の自動予約登録に当たるので、サーバーがまた無効にすることがある場合)、`affected`(`search_log_reserve` と同じ)、`settingChanged`(サーバーの設定 `FixNoRecToServiceOnly` により、録画モードが変わった時)。

### reserve_delete

今ある予約1件を削除する。

| 引数 | 内容 |
|---|---|
| `reserveId` (必須) | 予約の ID(`reserve_list` の `id`) |
| `title` (必須) | 予約の番組名。違えば、何もしない |
| `apply` | `true` で削除する。既定 `false` は対象を返すだけ |

次の予約は、削除しない。

- 録画中か、間もなく始まる、有効な予約。
- 有効な自動予約登録の条件に合う予約。消しても、サーバーが作り直すため。`kind` ではなく、条件をサーバーで検索して決めるので、個別に入れた予約でも、条件に合えば断る。条件から外れたキーワード予約と、放送が既に始まった無効の予約は、作り直されないので、削除できる。検索に失敗した時も、削除しない。

返す値: `deleted`、`reserve`(削除した予約の内容。`programId` と `title` を `program_reserve` に渡せば、予約し直せる。録画設定は、録画プリセットのものになる)。

### 録画中の予約

サーバーは、録画中の予約でも、削除と無効化を受け付け、録画を止める。そのため、**開始時刻 − 開始マージン − 60秒**を過ぎた有効な予約は、録画中とみなして断る。開始マージンは、予約に指定が無ければ、サーバーの既定値(`EpgTimerSrv.ini` の `StartMargin`)。現在時刻は、MCP サーバーを動かしている PC の時計。

### program_search

EpgTimerSrv の番組表から、放送が終わっていない番組を探し、開始時刻の順に返す。

| 引数 | 内容 |
|---|---|
| `keyword` | 検索語。空白で区切ると AND、`\|` で区切ると OR。全角・半角と、大文字・小文字は区別しない(サーバーの番組検索と同じ) |
| `notKeyword` | 除外する語。空白で区切ると、どれかを含む番組を除く |
| `titleOnly` | 番組名だけを探す(既定 `false`。番組の説明と詳細情報も探す) |
| `regex` | `keyword` と `notKeyword` を正規表現とみなす(既定 `false`)。英数字と記号は半角、カナは全角で書く(サーバーが、番組の側だけを、その形にそろえるため) |
| `station` | 放送局名の一部。`,` で区切ると、どれか。全角・半角と空白の違いは無視 |
| `network` | `地デジ` `BS` `CS` `その他`。`,` で区切ると、どれか |
| `genre` | ジャンルの大分類の番号の配列(`rec_log_check` と同じ番号)。どれかに当たる番組 |
| `from` / `to` / `days` / `time` | 開始日時で絞る(上の「絞り込みと内訳」) |
| `excludeReserved` | 予約済みの番組を除く(既定 `false`)。無効の予約も、予約済みとみなす |
| `excludeRecorded` | 同じ番組が録画済みのものを除く(既定 `false`)。`recorded.episodeUnknown` が付くもの(どの回か分からないもの)は、除かずに残す |
| `checkRecorded` | 録画済みかを、録画ログと照合する(既定 `true`) |
| `includeDescription` | 説明文も返す(既定 `false`。400文字まで) |
| `includeDetail` | 詳細情報(番組内容、出演者など)も返す(既定 `false`。3000文字まで) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |

条件は、1つ以上必要。返す値: `total`、`offset`、`count`、`excluded`(除いた数 `reserved` `recorded` と、残した数 `keptEpisodeUnknown`)、`breakdown`、`stationCount`(検索した放送局の数)、`recordedError`、`programs`(`id` `start` `durationMinutes` `title` `station` `genre` `pay`(有料放送) `reserved`(`reserveId` `enabled` `warning`) `recorded` `description` `detail`)。

- `id` は「ネットワーク-TS-サービス-イベント」の番号。
- 検索する放送局は、`ChSet5.txt` の検索対象(EpgTimer の番組検索で、最初から選ばれている局)。`station` で指定した局が、その中に無ければ、全ての局から探す。それでも無い局が1つでもあれば、エラーにする。
- `detail` の改行は LF にそろえる。詳細情報の無い番組には、付かない。
- サブチャンネルなどで同時に放送される同じ番組は、1件にまとめる(EpgTimer の `IsGroupMainEvent` と同じ区別)。
- `recorded` の照合の規則は、`reserve_list` と同じ。録画ログの SQL Server につながらない時は、`recordedError` を付けて、検索結果だけを返す。`excludeRecorded` の時は、除けないので、エラーにする。
- サーバーは、正規表現の誤りをエラーにせず、0件とする。そのため、誤りと、サーバーで使えない `\p{…}` など、全角の英数字・記号と半角カナは、検索の前にエラーにする。後読み `(?<=` `(?<!` やオプション `(?i)` は、サーバーが対応していれば使える(VBScript の正規表現を使う EpgTimerSrv では、エラーにする)。

### program_reserve

`program_search` で見つけた番組を、EpgTimerSrv に予約する。

| 引数 | 内容 |
|---|---|
| `programId` (必須) | 番組の ID(`program_search` の `id`) |
| `title` (必須) | 番組名。サーバーの番組名と違えば、予約しない |
| `apply` / `presetId` / `disabled` | `search_log_reserve` と同じ |

予約の処理と、返す値は、`search_log_reserve` と同じ(`ReserveTools.Reserve`)。

### auto_add_list

EpgTimerSrv の自動予約登録を返す。`keywordRules` はキーワード自動予約登録、`programRules` はプログラム自動予約登録。

| 引数 | 内容 |
|---|---|
| `keyword` | 登録の検索語・メモ・番組名(プログラム自動予約登録)に含まれる語。書き方は `title` の絞り込みと同じ |
| `show` | `all`=全て(既定)、`enabled`=有効のものだけ、`disabled`=無効のものだけ、`noMatch`=条件に合う番組が無い(`matchCount` が0の)キーワード自動予約登録だけ |
| `includeSettings` | 録画設定も返す(既定 `false`) |
| `limit` / `offset` | 1〜200(既定10) / 既定0。`keywordRules`、`programRules` の順に並べて数える |

返す値: `total`(`keyword` と `show` に合う数)、全体の数 `keywordCount` `programCount` `disabledCount`、検索条件(指定の無い項目は出さない。`services` は20件まで。全体の数は `serviceCount`)、`matchCount`(条件に合う、放送が終わっていない番組の数)、`reserves`(条件に合う番組の、今ある予約)。

- `matchCount` と `reserves` は、EpgTimer の自動予約登録の一覧と同じく、条件をサーバーで検索して求める。そのため、条件に合えば、手動で入れた予約も含む。無効の登録は、有効とみなして検索する。
- 検索に失敗した時は `searchFailed` が付き、`matchCount` と `reserves` は出ない。

### recommend_comment_list

検索ログの「おすすめ番組」に付けたコメントを、新しい順に返す。おすすめの選び方(`EpgTimer/EpgTimer/Common/Recommender.cs`)を直す時の資料。

| 引数 | 内容 |
|---|---|
| `version` | 選び方の版(`Recommender.Version`)で絞る。省略すると全て |
| `includeDetail` | 番組の詳細情報も返す(既定 `false`。選び方には使っていない) |
| `limit` / `offset` | 1〜200(既定10) / 既定0 |

返す値: `total`、`offset`、`count`、`nextOffset`、`byVersion`(版ごとの件数)、`comments`(`id` `comment` `commented` `updated`、コメントした時の `version` `kind` `rank` `score` `reason` `scoring`、番組の `start` `durationMinutes` `station` `title` `genre` `description` `detail`)。

- `scoring` は、点数の式と、手がかりにした番組(近さ、放送日、番組名、評価、重み、共通の言葉)。画面には出ない。
- `version` `kind` `rank` `score` `scoring` は、コメントした EpgTimer が、その理由で選んだ結果を覚えていない時(起動し直した後の、もう選ばれない番組など)は無い。
- 表(`recommendComment`)は、EpgTimer が作る。**`Recommender.cs` の選び方や点数の付け方を変えたら、`Recommender.Version` を1つ増やす。**

### 検索ログの対象

検索ログは、これから放送される番組に、録画すべきものが無いかを確かめるためのもの。放送が終わった番組は、確認しても意味がないので、`search_log_list` の件数にも、`search_log_results` `search_log_check_recorded` の結果にも、既定では含めない。`broadcast=ended`(終わった番組だけ)か `broadcast=all`(全て)で、含める。「放送終了分について調べて」のように、頼まれた時だけ使う。放送が終わった番組の検索結果は、既定では EpgTimer が残します。EpgTimer の検索ログの右クリックメニュー(検索ログ一覧、またはタブのタイトル)で、タブごとに「自動で削除」を有効にした時、または「削除…」を実行した時だけ、そのタブの、放送が終わって30日が過ぎたものが削除されるので、その場合、そのタブで読めるのは直近30日ほどです。

「放送が終わった」は、EpgTimer の `isBroadcasted` と同じく、**開始時刻 + 長さが、現在より前**。開始時刻が未定の番組は、まだ放送されていないので、含める。長さが未定の番組は、5分として扱う(EpgTimer の `PgDurationSecond` と同じ)。現在時刻は、MCP サーバーを動かしている PC の時計。

### search_log_notwords

引数: `searchLogId` (必須)。返す値: `notWords`(`word` `titleOnly` `regex`)。

## 接続先の決まり方

接続先は、EpgTimer の「録画ログ」の設定(`RecLog_DB_MachineName` / `RecLog_DB_InstanceName`)と同じ。この設定は、EpgTimer.exe と同じフォルダの `EpgTimer.exe.xml` に保存される。

| 環境変数 | 内容 |
|---|---|
| `EDCB_EPGTIMER_XML` | `EpgTimer.exe.xml` のパス(通常は、これだけ)。コンピュータ名が空ならこの PC、インスタンス名が空なら既定のインスタンス(EpgTimer と同じ扱い。要素が無い場合のインスタンス名は `SQLEXPRESS`) |
| `EDCB_SQL_DATASOURCE` | 例外用。`EpgTimer.exe.xml` を読めない場合だけ、接続先を直接指定する(例: `MYPC`、`MYPC\SQLEXPRESS`)。指定すると、こちらが優先 |

- データベース名は `EDCB` 固定(EpgTimer も固定で、設定項目は無い)。
- Windows 認証。`TrustServerCertificate=True`、`Encrypt=Optional`、`ApplicationIntent=ReadOnly`、`ApplicationName=EdcbLogMcp`、接続の待ち時間 10 秒(書き込みの時だけ `ApplicationIntent=ReadWrite`)。
- 環境変数は、起動時に1回だけ読む。設定を変えたら、MCP サーバーを起動し直す(Claude Code を再起動する)。

## 安全性

- EpgTimerSrv への変更は、予約の追加(`search_log_reserve` `program_reserve`)、有効/無効(`reserve_set_enabled`)、削除(`reserve_delete`)だけ。どれも1回に1件で、`apply=true` の時だけ。番組名も渡させ、サーバーの番組名と違えば、何もしない(`search_log_reserve` は、検索ログの番組名と比べる)。
- データベースへの書き込みは、`EdcbDb.cs` の固定の UPDATE だけ。`MarkCheckedAsync`(`searchLogResult.confirmed` を 1 にする)と、`UpdateSearchConditionAsync`(検索ログ1件の、キーワード、除外キーワード、放送局と、`lastUpdate`)。値は SQL のパラメータで渡し、1回の呼び出しを1つのトランザクションにする。
- 読み取りの SQL は SELECT だけ。`SELECT` で始まらない文、複数の文(`;`)、`SELECT … INTO` は、DB に接続する前に拒否する(`EdcbDb.QueryAsync`)。
- 値は、全て SQL のパラメータで渡す。連結するのは、固定の文と、整数だけの `IN (…)` のみ。`LIKE` の検索語は、`% _ [ \` をエスケープする。
- 録画ログの `comment` 列と `recFilePath` 列は、どの SQL でも読まない。`SELECT *` を使うのは、検索条件の表(`EpgSearchKeyInfo`)だけ(後から加わった列が、無いことがあるため)。
- `READ UNCOMMITTED` で読み、EpgTimer の書き込みを待たせない。
- 1回に返す件数は、200件まで(`rec_log_check` の候補は50件まで)。説明文は、400文字まで。詳細情報は、3000文字まで。
- SQL Server 側でも守るなら、読み取りだけを許したアカウント(`db_datareader`)で動かす(チェックを付けるには `searchLogResult`、検索条件を変えるには `EpgSearchKeyInfo` と `searchLog` の UPDATE 権限が要る)。

## 録画済み判定(rec_log_check)の仕様

- 判定の本体は、EpgTimer と同じ `TitleMatcher.cs`。EpgTimer(.NET Framework)と、このプログラム(.NET 10)で、実際の録画ログの番組名による、分解結果と判定結果が同じことを、確認してある。
- EpgTimer の「番組名を録画ログ検索」も、TitleMatcher だけで判定する(録画ログの SQL 検索は使わない)。
- 録画ログの一覧(状態・放送日時・番組名・ジャンル・番組の説明)は、最初に1回だけ読み、60秒間、保持する。
- 照合の条件(放送中止の記録を飛ばす、ジャンルの一致)と、同じ番組の記録がいくつもある時の選び方は、EpgTimer の `TitleIndex.cs` の `FindJudged` と同じ。**`FindSame` の条件を変えたら、`RecLogTools.cs` の `RecLogCheck` も合わせる。`FindJudged` `FindSame` `FindRecorded` `FindSameRerun` のどれかの条件を変えたら、`RecordedCheckTools.cs` の `FindSame` も合わせる。**
- `Common.cs` の `RecStatus` の値は、EpgTimer の `RecLogItem.RecodeStatuses` と同じ(DB にそのまま保存されている値)。

## 返す情報(個人の記録)

返す: 番組名、状態、放送日時、ジャンル、放送局 ID・イベント ID、録画ログの ID と更新日時、番組表の番組、予約、自動予約登録の条件、(求められた時だけ)説明文・詳細情報と録画設定、「おすすめ番組」へのコメントと、その時の理由・点数の内訳(手がかりにした番組の評価を含む)。返さない: 録画ログのコメント、評価の表(`programRating`)、録画ファイルのパス。テストの出力には、番組名などを出さない。
