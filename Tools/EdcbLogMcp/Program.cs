using EdcbLogMcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;

// stdio で動く、ローカル専用のMCPサーバー。標準出力はMCPの通信に使うので、ログは標準エラーへ出す。
HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.AddSingleton<EdcbDb>();
builder.Services.AddSingleton<RecLogIndex>();
builder.Services.AddSingleton<SrvConnection>();
builder.Services
    .AddMcpServer(options => options.ServerInstructions =
        "TV録画ソフト EDCB の、録画ログ・検索ログ・番組表・予約を調べ、頼まれた時だけ予約などを操作する。\n" +
        "一覧や検索結果の見せ方: 特に指示が無ければ、まず総数を伝え、概要(日時、番組名、放送局と、予約済み・録画済み・警告の印)を10件ずつ見せる。" +
        "続き(nextOffset)があれば、残りの件数を伝え、頼まれたら offset に nextOffset を指定して取る。番組の説明や録画設定は、頼まれた時だけ見せる。" +
        "「全部」「20件」のように指示があれば、それに従う。\n" +
        "絞り込み: 「BSだけ」「土日の夜だけ」のように続けて頼まれたら、前の条件に足して、同じツールをもう一度呼び、新しい総数を伝える。" +
        "件数が多い時は、結果に breakdown(日付・放送の種類・ジャンル・状態ごとの件数)が付くので、それを元に、どう絞れるかを短く添える。\n" +
        "数える時や、条件に合うものを探す・点検する時は、最初の10件だけで答えない。件数の項目か、絞り込みの引数を使う。無ければ、limit を増やして最後まで調べる。")
    .WithStdioServerTransport()
    .WithTools<RecLogTools>()
    .WithTools<SearchLogTools>()
    .WithTools<SearchLogEditTools>()
    .WithTools<RecordedCheckTools>()
    .WithTools<ReserveTools>()
    .WithTools<ReserveListTools>()
    .WithTools<ReserveChangeTools>()
    .WithTools<ProgramTools>()
    .WithTools<RecommendTools>();

await builder.Build().RunAsync();
