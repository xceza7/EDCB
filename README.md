EpgDataCap_Bon
==============
**BonDriver based multifunctional EPG software**

Documents are stored in the 'Document' directory.  
Configuration files are stored in the 'ini' directory.

**このForkについて**

EPGTimerに以下の機能を追加  

　1.「録画ログ」 

　・録画した番組情報をデータベースへ保存、その検索や編集  
　・「予約一覧」、「番組表」、「検索ウインドウ」などの右クリック・メニューからタイトルをキーワードにした録画済み番組の検索  
　・予約が無効かどうかや、録画の成否（予約済み、録画完了、録画異常など）を記録  

　2.「検索ログ」  

　・検索キーワードの登録  
　・検索結果が録画済みかどうかの表示（表記ゆれを吸収する、決まった規則による判定。AIは使いません）  
　・チェックした番組の非表示  
　・検索結果の「Notワード」「Notジャンル」によるフィルタリング  

　使い方は、EpgTimerの「録画ログ」タブ - 「設定」を開いた欄のHOWTOと、「検索ログ」の「ヘルプ」を参照してください。  
　データベースにはSQL Server（フルテキスト検索が使えるもの）が必要です。録画ログの更新は、ネットワークモードではないEpgTimerだけが行います。  

　3.「録画ログ」「検索ログ」を、AI（MCPクライアント）から読み取る、読み取り専用のMCPサーバー  

　・`Tools/EdcbLogMcp`（任意。無くてもEDCBは今までどおり使えます）  
　・検索ログの録画済み判定が正しいかの点検などに使えます。使い方は、そのフォルダのREADME.mdを参照してください。  
