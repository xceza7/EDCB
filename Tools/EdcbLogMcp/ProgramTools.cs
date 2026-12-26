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
        const int MaxLimit = 200;
        static readonly char[] Separators = { ',', '、' };

        readonly RecLogIndex _index;
        readonly SrvConnection _srv;

        public ProgramTools(RecLogIndex index, SrvConnection srv)
        {
            _index = index;
            _srv = srv;
        }

        [McpServerTool(Name = "program_search", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("EpgTimerSrv の番組表から、これから放送される番組(放送中を含む)を探し、開始時刻の順に返す。検索ログとは関係なく、番組表の全体が対象。読むだけで、何も変更しない。" +
                     "条件は、1つ以上指定する。全ての条件に合う番組を返す。" +
                     "reserved が付いた番組は予約済み。recorded が付いた番組は、録画ログに、録画済みの同じ番組がある。" +
                     "ただし recorded.episodeUnknown=true は、番組名に話数も副題も無く、番組の説明も違うので、どの回か分からないもの。「録画済み」とは言わず、別の回かもしれないと伝える。" +
                     "予約するには、id と title を program_reserve に渡す。")]
        public async Task<string> ProgramSearch(
            [Description("検索語。空白で区切ると、全てを含む番組。「|」で区切ると、どれかを含む番組。全角・半角と、大文字・小文字は区別しない")] string keyword = null,
            [Description("除外する語(空白で区切ると、どれかを含む番組を除く)")] string notKeyword = null,
            [Description("true で、番組名だけを探す。既定 false は、番組の説明も探す")] bool titleOnly = false,
            [Description("true で、keyword と notKeyword を正規表現とみなす。英数字と記号は半角で書く(番組名の全角の英数字は、半角にそろえて比べられる)。既定 false")] bool regex = false,
            [Description("放送局名の一部(例: NHK総合)。「,」で区切ると、どれかの局")] string station = null,
            [Description("放送の種類。地デジ、BS、CS。「,」で区切ると、どれか")] string network = null,
            [Description("ジャンル(大分類の番号の配列。0=ニュース・報道 1=スポーツ 2=情報・ワイドショー 3=ドラマ 4=音楽 5=バラエティ 6=映画 7=アニメ・特撮 8=ドキュメンタリー・教養 9=劇場・公演 10=趣味・教育 11=福祉 15=その他)。どれかに当たる番組")] int[] genre = null,
            [Description("この日時以後に始まる番組(例: 2026-12-27、2026-12-27 19:00)")] string from = null,
            [Description("この日時より前に始まる番組。日付だけなら、その日は含まない")] string to = null,
            [Description("true(既定)で、同じ番組が録画済みかを、録画ログと照合する")] bool checkRecorded = true,
            [Description("true で、番組の説明も返す(既定 false。長いので、必要な時だけ)")] bool includeDescription = false,
            [Description("件数(1〜200、既定50)")] int limit = 50,
            [Description("読み飛ばす件数(既定0)")] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, MaxLimit);
                offset = Math.Max(0, offset);
                genre = genre ?? Array.Empty<int>();
                if (new[] { regex ? keyword : NormalizeOr(keyword), station, network, from, to }.All(string.IsNullOrWhiteSpace) && genre.Length == 0)
                {
                    return Out.Error("条件(keyword、station、network、genre、from、to)を、1つ以上指定してください。");
                }
                if (genre.Any(g => g < 0 || (11 < g && g != 15))) { return Out.Error("genre は、0〜11 か 15 で指定してください。"); }
                if (!TryParseTime(from, out DateTime? fromTime)) { return Out.Error("from は日時で指定してください(例: 2026-12-27、2026-12-27 19:00)。"); }
                if (!TryParseTime(to, out DateTime? toTime)) { return Out.Error("to は日時で指定してください(例: 2026-12-28)。"); }
                string regexError = regex ? CheckRegex(keyword) ?? CheckRegex(notKeyword) : null;
                if (regexError != null) { return Out.Error(regexError); }

                CtrlCmdUtil cmd = _srv.Create();
                List<SrvConnection.Channel> channels = SelectChannels(SrvConnection.LoadChannels(cmd), station, network);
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
                    .Where(e => e.StartTimeFlag != 0 && !ReserveListTools.IsOver(e) && !string.IsNullOrEmpty(e.ShortInfo?.event_name) &&
                                (fromTime == null || fromTime <= e.start_time) && (toTime == null || e.start_time < toTime)))
                    .OrderBy(e => e.start_time).ThenBy(ReserveListTools.EventKey).ToList();
                List<EpgEventInfo> page = programs.Skip(offset).Take(limit).ToList();

                ILookup<ulong, ReserveData> reserves = ReserveListTools.EnumReserve(cmd).Where(ReserveListTools.IsEpgReserve).ToLookup(ReserveListTools.EventKey);

                // 録画ログ(SQL Server)につながらなくても、番組の検索はできるようにする
                List<RecEntry> index = null;
                string recordedError = null;
                if (checkRecorded && page.Count > 0)
                {
                    try { index = await _index.GetAsync(ct, reload: true).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { recordedError = "録画済みかは、確かめられませんでした: " + ex.Message; }
                }

                var rows = page.Select(e =>
                {
                    ReserveData reserve = new[] { ReserveListTools.EventKey(e) }.Concat(ReserveListTools.SharedEventKeys(e)).SelectMany(k => reserves[k]).FirstOrDefault();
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
                    };
                }).ToList();

                return Out.Json(new
                {
                    total = programs.Count,
                    offset,
                    count = rows.Count,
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

        /// <summary>
        /// 検索する放送局を選ぶ。EpgTimer の番組検索で最初から選ばれている局(ChSet5.txt の検索対象)から選び、
        /// 局名を指定されて、その中に無ければ、全ての局から選ぶ。
        /// </summary>
        static List<SrvConnection.Channel> SelectChannels(List<SrvConnection.Channel> channels, string station, string network)
        {
            string[] networks = Split(network).Select(NormalizeName).ToArray();
            if (networks.Length > 0)
            {
                string[] known = { "地デジ", "BS", "CS" };
                string unknown = networks.FirstOrDefault(n => !known.Contains(n));
                if (unknown != null) { throw new InvalidOperationException("network「" + unknown + "」は解釈できません。使える値: " + string.Join("、", known)); }
                channels = channels.Where(c => networks.Contains(c.Network)).ToList();
            }

            List<SrvConnection.Channel> targets = channels.Where(c => c.IsSearchTarget).ToList();
            string[] names = Split(station).Select(NormalizeName).Where(n => n.Length > 0).ToArray();
            if (names.Length > 0)
            {
                var found = new List<SrvConnection.Channel>();
                foreach (string n in names)
                {
                    List<SrvConnection.Channel> match = targets.Where(c => NormalizeName(c.Name).Contains(n)).ToList();
                    if (match.Count == 0) { match = channels.Where(c => NormalizeName(c.Name).Contains(n)).ToList(); }
                    if (match.Count == 0)
                    {
                        throw new InvalidOperationException("放送局「" + n + "」は見つかりません。放送局: " + string.Join("、", targets.Select(c => c.Name).Distinct()));
                    }
                    found.AddRange(match);
                }
                return found;
            }
            // サーバーは、放送局の指定が空だと何も探さない
            if (targets.Count == 0) { throw new InvalidOperationException("検索する放送局がありません。EpgTimerSrv のチャンネル設定(ChSet5.txt)を確かめてください。"); }
            return targets;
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

        static IEnumerable<string> Split(string text)
        {
            return (text ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s));
        }

        /// <summary>全角・半角、大文字・小文字、空白の違いを無くす(放送局名の「ＮＨＫ総合１」と「NHK総合1」など)</summary>
        static string NormalizeName(string name)
        {
            return Regex.Replace((name ?? string.Empty).Normalize(NormalizationForm.FormKC), @"\s", string.Empty).ToUpperInvariant();
        }

        /// <summary>
        /// サーバーは、前後に空白のある「|」だけを「どれか」とみなすので、そろえる。
        /// 「A |」のように片側が空だと、サーバーでは全ての番組に当たってしまうので、空の側は除く。
        /// </summary>
        static string NormalizeOr(string keyword)
        {
            return string.Join(" | ", (keyword ?? string.Empty).Split('|', '｜').Select(s => s.Trim()).Where(s => s.Length > 0));
        }

        /// <summary>正規表現の誤りを探す(サーバーは、誤りや使えない書き方を、エラーにせず「0件」で返すため)。問題が無ければ null</summary>
        static string CheckRegex(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) { return null; }
            // サーバーは、番組の側だけを半角の英数字・記号と全角のカナにそろえて比べるので、逆の幅の文字は、決して当たらない
            if (Regex.IsMatch(pattern, @"[\uFF01-\uFF9F\uFFE5\u2019\u201D]")) { return "正規表現では、英数字と記号は半角、カナは全角で書いてください(番組名は、その形にそろえてから比べられます)。"; }
            // サーバーの正規表現(VBScript)で使える (? は、(?: (?= (?! だけ
            if (Regex.IsMatch(pattern, @"(?<!\\)\(\?[^:=!]")) { return "この正規表現の書き方は使えません(後読み (?<= や、オプション (?i) など)。大文字・小文字は、指定しなくても区別しません。"; }
            try { _ = new Regex(pattern, RegexOptions.ECMAScript); }
            catch (ArgumentException ex) { return "正規表現が正しくありません: " + ex.Message; }
            return null;
        }

        static bool TryParseTime(string text, out DateTime? value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(text)) { return true; }
            if (!DateTime.TryParse(text, out DateTime time)) { return false; }
            value = time;
            return true;
        }
    }
}
