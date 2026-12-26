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
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<RecLogTools>()
    .WithTools<SearchLogTools>()
    .WithTools<RecordedCheckTools>()
    .WithTools<ReserveTools>()
    .WithTools<ReserveListTools>()
    .WithTools<ReserveChangeTools>()
    .WithTools<ProgramTools>();

await builder.Build().RunAsync();
