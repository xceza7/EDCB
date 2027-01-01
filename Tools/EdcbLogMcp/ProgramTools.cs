using EpgTimer;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// サーバーの番組表の検索と、見つけた番組の予約。検索ログに無い番組も対象。
    /// </summary>
    [McpServerToolType]
    public sealed class ProgramTools
    {
        readonly RecLogIndex _index;
        readonly SrvConnection _srv;

        public ProgramTools(RecLogIndex index, SrvConnection srv)
        {
            _index = index;
            _srv = srv;
        }

        [McpServerTool(Name = "program_search", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("EpgTimerSrv の番組表から、これから放送される番組(放送中を含む)を探し、開始時刻の順に返す。検索ログとは関係なく、番組表の全体が対象。読むだけで、何も変更しない。" +
                     "条件は、1つ以上指定する。全ての条件に合う番組を返す。「まだ録っていないものだけ」は excludeRecorded、「予約していないものだけ」は excludeReserved。" +
                     "reserved が付いた番組は予約済み。recorded が付いた番組は、録画ログに、録画済みの同じ番組がある。" +
                     "ただし recorded.episodeUnknown=true は、番組名に話数も副題も無く、番組の説明も違うので、どの回か分からないもの。「録画済み」とは言わず、別の回かもしれないと伝える。" +
                     "予約するには、id と title を program_reserve に渡す。")]
        public async Task<string> ProgramSearch(
            [Description("検索語。空白で区切ると、全てを含む番組。「|」で区切ると、どれかを含む番組。全角・半角と、大文字・小文字は区別しない")] string keyword = null,
            [Description("除外する語(空白で区切ると、どれかを含む番組を除く)")] string notKeyword = null,
            [Description("true で、番組名だけを探す。既定 false は、番組の説明も探す")] bool titleOnly = false,
            [Description("true で、keyword と notKeyword を正規表現とみなす。英数字と記号は半角で書く(番組名の全角の英数字は、半角にそろえて比べられる)。既定 false")] bool regex = false,
            [Description(ProgramFilter.StationDescription)] string station = null,
            [Description(ProgramFilter.NetworkDescription)] string network = null,
            [Description(ProgramFilter.GenreDescription)] int[] genre = null,
            [Description(TimeFilter.FromDescription)] string from = null,
            [Description(TimeFilter.ToDescription)] string to = null,
            [Description(TimeFilter.DaysDescription)] string days = null,
            [Description(TimeFilter.TimeDescription)] string time = null,
            [Description("true で、予約済みの番組(無効の予約も含む)を除く。既定 false")] bool excludeReserved = false,
            [Description("true で、同じ番組が録画済みのものを除く。どの回か分からないもの(recorded.episodeUnknown)は、除かずに残す。既定 false")] bool excludeRecorded = false,
            [Description("true(既定)で、同じ番組が録画済みかを、録画ログと照合する")] bool checkRecorded = true,
            [Description("true で、番組の説明も返す(既定 false。長いので、必要な時だけ)")] bool includeDescription = false,
            [Description("true で、番組の詳細情報(番組内容、出演者など)も返す(既定 false)。keyword は詳細情報にも当たるので、なぜ当たったか分からない時や、内容が頼みに合う番組を選ぶ時に使う。利用者には、頼まれた時だけ見せる。詳細情報の無い番組も多く、その時は detail が付かない")] bool includeDetail = false,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);
                genre = Genre.Check(genre);
                if (new[] { regex ? keyword : NormalizeOr(keyword), station, network, from, to, days, time }.All(string.IsNullOrWhiteSpace) && genre.Length == 0)
                {
                    return Out.Error("条件(keyword、station、network、genre、from、to、days、time)を、1つ以上指定してください。");
                }
                var timeFilter = new TimeFilter(from, to, days, time);
                string regexError = regex ? CheckRegex(keyword) ?? CheckRegex(notKeyword) : null;
                if (regexError != null) { return Out.Error(regexError); }

                CtrlCmdUtil cmd = _srv.Create();
                if (regex && (NeedsSrell(keyword) || NeedsSrell(notKeyword)) && !SrvConnection.UsesSrell(cmd))
                {
                    return Out.Error(SrellError);
                }
                List<SrvConnection.Channel> channels = Stations.Select(SrvConnection.LoadChannels(cmd), station, network);
                Dictionary<long, string> stationNames = channels.GroupBy(c => c.ServiceKey).ToDictionary(g => g.Key, g => g.First().Name);

                var key = new EpgSearchKeyInfo
                {
                    andKey = regex ? (keyword ?? string.Empty).Trim() : NormalizeOr(keyword),
                    notKey = (notKeyword ?? string.Empty).Trim(),
                    titleOnlyFlag = titleOnly ? 1 : 0,
                    regExpFlag = regex ? 1 : 0,
                    // 中分類は 0xFF で「全て」
                    contentList = genre.Select(g => new EpgContentData((uint)g << 24 | 0x00FF0000)).ToList(),
                    serviceList = stationNames.Keys.ToList(),
                };
                var hits = new List<EpgEventInfo>();
                ErrCode err = cmd.SendSearchPg(new List<EpgSearchKeyInfo> { key }, ref hits);
                if (err == ErrCode.CMD_ERR_BUSY) { return Out.Error("サーバーが、番組表を読み込み中です。少し待ってから、もう一度実行してください。"); }
                ReserveListTools.Check(err, "番組の検索結果");

                List<EpgEventInfo> programs = RemoveShared(hits
                    .Where(e => e.StartTimeFlag != 0 && !ReserveListTools.IsOver(e) && !string.IsNullOrEmpty(e.ShortInfo?.event_name) && timeFilter.IsMatch(e.start_time)))
                    .OrderBy(e => e.start_time).ThenBy(ReserveListTools.EventKey).ToList();

                ILookup<ulong, ReserveData> reserves = ReserveListTools.EnumReserve(cmd).Where(ReserveListTools.IsEpgReserve).ToLookup(ReserveListTools.EventKey);
                ReserveData FindReserve(EpgEventInfo e) { return new[] { ReserveListTools.EventKey(e) }.Concat(ReserveListTools.SharedEventKeys(e)).SelectMany(k => reserves[k]).FirstOrDefault(); }
                int found = programs.Count;
                if (excludeReserved) { programs = programs.Where(e => FindReserve(e) == null).ToList(); }
                int notReserved = programs.Count;

                // 録画ログ(SQL Server)につながらなくても、番組の検索はできるようにする
                List<RecEntry> index = null;
                string recordedError = null;
                if ((checkRecorded || excludeRecorded) && programs.Count > 0)
                {
                    try { index = await _index.GetAsync(ct, reload: true).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException && !excludeRecorded) { recordedError = "録画済みかは、確かめられませんでした: " + ex.Message; }
                }
                int? episodeUnknown = null;
                if (excludeRecorded && index != null)
                {
                    var judged = programs.AsParallel().AsOrdered().WithCancellation(ct)
                        .Select(e => (Program: e, Found: ReserveListTools.FindRecorded(index, e.ShortInfo.event_name, e)))
                        .Where(p => p.Found.Entry == null || p.Found.EpisodeUnknown).ToList();
                    programs = judged.Select(p => p.Program).ToList();
                    episodeUnknown = judged.Count(p => p.Found.Entry != null);
                }
                List<EpgEventInfo> page = programs.Skip(offset).Take(limit).ToList();

                var rows = page.Select(e =>
                {
                    ReserveData reserve = FindReserve(e);
                    return new
                    {
                        id = new ProgramId(e.original_network_id, e.transport_stream_id, e.service_id, e.event_id).ToString(),
                        start = Out.Time(e.start_time),
                        durationMinutes = e.DurationFlag == 0 ? (uint?)null : e.durationSec / 60,
                        title = e.ShortInfo.event_name,
                        station = stationNames[(long)ReserveListTools.ServiceKey(e.original_network_id, e.transport_stream_id, e.service_id)],
                        genre = Genre.ToNames(Genre.Level1(e.ContentInfo?.nibbleList)),
                        pay = ReserveListTools.TrueOrNull(e.FreeCAFlag != 0),
                        reserved = reserve == null ? null : new { reserveId = reserve.ReserveID, enabled = reserve.RecSetting.IsEnable, warning = ReserveTools.Warning(reserve) },
                        recorded = index == null ? null : ReserveListTools.DescribeRecorded(ReserveListTools.FindRecorded(index, e.ShortInfo.event_name, e)),
                        description = includeDescription ? Out.Cut(e.ShortInfo.text_char, 400) : null,
                        detail = includeDetail ? Detail(e) : null,
                    };
                }).ToList();

                return Out.Json(new
                {
                    total = programs.Count,
                    offset,
                    count = rows.Count,
                    nextOffset = Out.NextOffset(programs.Count, offset, rows.Count),
                    excluded = !excludeReserved && !excludeRecorded ? null : new
                    {
                        reserved = excludeReserved ? found - notReserved : (int?)null,
                        recorded = excludeRecorded ? notReserved - programs.Count : (int?)null,
                        // 除かずに残した、どの回か分からないものの数
                        keptEpisodeUnknown = episodeUnknown,
                    },
                    breakdown = !Breakdown.IsNeeded(programs.Count, offset, rows.Count) ? null : Breakdown.Of(
                        programs.Select(e => ((DateTime?)e.start_time, (long)ReserveListTools.ServiceKey(e.original_network_id, e.transport_stream_id, e.service_id), Genre.Level1(e.ContentInfo?.nibbleList))).ToList()),
                    stationCount = stationNames.Count,
                    recordedError,
                    programs = rows,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "program_reserve", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("program_search で見つけた番組を、EpgTimerSrv に予約する。" +
                     "「予約して」と頼まれた時だけ使う。apply=false(既定)は、予約せずに、予約する番組と録画プリセットを返す。番組を利用者に見せ、了承を得てから、apply=true で予約する。" +
                     "予約の前に、サーバーの現在の番組情報と照合し、番組名が違う、放送が終わっている、予約済みの場合は、追加しない。" +
                     "結果の warning があれば、必ず利用者に伝える(チューナー不足で録画できない等)。affected があれば、この予約のためにチューナーが足りなくなった、ほかの予約なので、必ず伝え、どちらを録画するかを尋ねる。")]
        public string ProgramReserve(
            [Description("番組のID(program_search の id。例: 4-16625-101-1234)")] string programId,
            [Description("番組名(program_search の title)。取り違えを防ぐため、サーバーの番組名と違う時は、予約しない")] string title,
            [Description("true で予約する。既定 false は内容の確認だけ")] bool apply = false,
            [Description("録画プリセットの番号(既定0=デフォルト)。使える番号は結果の presets")] int presetId = 0,
            [Description("true で「無効」の予約として登録する(予約一覧に載るが、録画されない)。「無効で」「無効登録」と頼まれた時だけ。既定 false")] bool disabled = false)
        {
            try
            {
                if (!ProgramId.TryParse(programId, out ProgramId id)) { return Out.Error("programId は、program_search の id をそのまま指定してください(例: 4-16625-101-1234)。"); }
                return ReserveTools.Reserve(_srv.Create(), id, title, apply, presetId, disabled);
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        /// <summary>サービス2・3 などで同時に放送される同じ番組は、元の番組も見つかっている時だけ省く</summary>
        static IEnumerable<EpgEventInfo> RemoveShared(IEnumerable<EpgEventInfo> programs)
        {
            List<EpgEventInfo> list = programs.ToList();
            // 元の番組は、イベント共有の情報が無いか、その中に自分自身がある(EpgTimer の EpgEventInfo.IsGroupMainEvent と同じ)
            bool IsMain(EpgEventInfo e) { return e.EventGroupInfo == null || ReserveListTools.SharedEventKeys(e).Contains(ReserveListTools.EventKey(e)); }
            HashSet<ulong> mains = list.Where(IsMain).Select(ReserveListTools.EventKey).ToHashSet();
            return list.Where(e => IsMain(e) || !ReserveListTools.SharedEventKeys(e).Any(mains.Contains));
        }

        /// <summary>詳細情報の長さの上限。EpgTimer が DB に保存する長さと同じで、ふつうは全文が収まる</summary>
        const int DetailMaxLength = 3000;

        /// <summary>番組の詳細情報(番組内容、出演者など)。無ければ null。改行は LF にそろえる</summary>
        static string Detail(EpgEventInfo e)
        {
            string text = e.ExtInfo?.text_char?.Replace("\r\n", "\n").Trim();
            return string.IsNullOrEmpty(text) ? null : Out.Cut(text, DetailMaxLength);
        }

        /// <summary>
        /// サーバーは、前後に空白のある「|」だけを「どれか」とみなすので、そろえる。
        /// 「A |」のように片側が空だと、サーバーでは全ての番組に当たってしまうので、空の側は除く。
        /// </summary>
        internal static string NormalizeOr(string keyword)
        {
            return string.Join(" | ", (keyword ?? string.Empty).Split('|', '｜').Select(s => s.Trim()).Where(s => s.Length > 0));
        }

        internal const string SrellError = "今の EpgTimerSrv では、正規表現の後読み (?<= (?<! や、オプション (?i) などを使えません。先読み (?= (?! か、notKeyword を使ってください。";

        /// <summary>VBScript の正規表現では使えない書き方(後読み (?<= や、オプション (?i) など)があるか</summary>
        internal static bool NeedsSrell(string pattern)
        {
            return pattern != null && Regex.IsMatch(pattern, @"(?<!\\)\(\?[^:=!]");
        }

        /// <summary>正規表現の誤りを探す(サーバーは、誤りや使えない書き方を、エラーにせず「0件」で返すため)。問題が無ければ null</summary>
        internal static string CheckRegex(string pattern)
        {
            string error = RegexChecker.Check(pattern);
            if (error != null) { return "正規表現が正しくありません: " + error; }
            if (RegexChecker.FindUnmatchable(pattern) != null) { return "正規表現では、英数字と記号は半角、カナは全角で書いてください(番組名は、その形にそろえてから比べられます)。"; }
            return null;
        }
    }
}
