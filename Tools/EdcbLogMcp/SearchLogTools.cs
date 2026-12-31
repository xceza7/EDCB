using EpgTimer;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    [McpServerToolType]
    public sealed class SearchLogTools
    {
        readonly EdcbDb _db;
        readonly SrvConnection _srv;

        public SearchLogTools(EdcbDb db, SrvConnection srv)
        {
            _db = db;
            _srv = srv;
        }

        /// <summary>
        /// 放送が終わっていない番組(@now は呼び出し側で渡す)。EpgTimerの isBroadcasted と同じく、開始+長さが現在より前なら終了。
        /// 開始時刻が未定(StartTimeFlag=0)のものは、まだ放送されていないので含める。長さが未定なら5分として扱う(EpgTimerの PgDurationSecond と同じ)。
        /// </summary>
        internal const string NotYetEnded =
            "(eei.StartTimeFlag = 0 OR DATEADD(SECOND, " +
            "CASE WHEN eei.DurationFlag = 0 THEN 300 WHEN eei.durationSec > 2000000000 THEN 2000000000 ELSE eei.durationSec END, " +
            "eei.start_time) >= @now)";

        internal static SqlParameter NowParameter()
        {
            return new SqlParameter("@now", SqlDbType.DateTime) { Value = DateTime.Now };
        }

        const string BroadcastDescription =
            "対象にする番組。notEnded=放送が終わっていない番組だけ(既定。省略した時はこれ)、" +
            "ended=放送が終わった番組だけ(「放送終了分」「過去分」「放送済み」について尋ねられた時)、all=全て";

        /// <summary>broadcast 引数を解釈する。SQL の絞り込み(無ければ null)と、返す scope の文を返す。不正なら error。</summary>
        internal static void ParseBroadcast(string broadcast, out string sqlFilter, out string scope, out string error)
        {
            sqlFilter = null; scope = null; error = null;
            switch ((broadcast ?? "").Trim().ToLowerInvariant())
            {
                case "":
                case "notended":
                    sqlFilter = NotYetEnded; scope = "放送が終わっていない番組だけ"; break;
                case "ended":
                    sqlFilter = "NOT " + NotYetEnded; scope = "放送が終わった番組だけ"; break;
                case "all":
                    scope = "放送が終わった番組も含む全て"; break;
                default:
                    error = "broadcast は notEnded / ended / all のどれかで指定してください: " + broadcast; break;
            }
        }

        /// <summary>放送局を特定する3つの列。読んだ値は ReadServiceKey で、チャンネル一覧(Channel.ServiceKey)と同じ形にする</summary>
        internal const string ServiceColumns = "eei.original_network_id, eei.transport_stream_id, eei.service_id";

        internal static long ReadServiceKey(SqlDataReader r, int ordinal)
        {
            return Convert.ToInt64(r.GetValue(ordinal)) << 32 | Convert.ToInt64(r.GetValue(ordinal + 1)) << 16 | Convert.ToInt64(r.GetValue(ordinal + 2));
        }

        /// <summary>放送局の名前(データベースには番号しか無い)。channels が null なら空</summary>
        internal static Dictionary<long, string> StationNames(List<SrvConnection.Channel> channels)
        {
            return (channels ?? new List<SrvConnection.Channel>()).GroupBy(c => c.ServiceKey).ToDictionary(g => g.Key, g => g.First().Name);
        }

        sealed class Row
        {
            public long Id;
            public int Status;
            public bool Checked;
            public DateTime Start;
            public bool HasStart;
            public string Title;
            public long ServiceKey;
            public int[] Genre;
            public string Description;
        }

        internal static bool Flag(SqlDataReader r, int ordinal)
        {
            return !r.IsDBNull(ordinal) && Convert.ToBoolean(r.GetValue(ordinal));
        }

        static string Text(SqlDataReader r, int ordinal)
        {
            return r.IsDBNull(ordinal) ? null : r.GetString(ordinal);
        }

        // 検索条件の列は、EpgTimer の DB_EpgSearchKeyInfo と同じ形で保存されている。条件が無ければ、長さの足りない 0 が入っている

        static List<long> ReadServiceList(SqlDataReader r, string column)
        {
            byte[] bytes = r[column] as byte[] ?? Array.Empty<byte>();
            return Enumerable.Range(0, bytes.Length / 8).Select(i => BitConverter.ToInt64(bytes, i * 8)).ToList();
        }

        /// <summary>4バイトの0だけなら「ジャンル無し」。「定時・総合」だけの時は、4バイトの0が2つ並んでいる</summary>
        static List<EpgContentData> ReadContentList(SqlDataReader r, string column)
        {
            byte[] bytes = r[column] as byte[] ?? Array.Empty<byte>();
            if (bytes.Length == 4 && bytes.All(b => b == 0)) { return new List<EpgContentData>(); }
            return Enumerable.Range(0, bytes.Length / 4).Select(i => new EpgContentData
            {
                content_nibble_level_1 = bytes[i * 4],
                content_nibble_level_2 = bytes[i * 4 + 1],
                user_nibble_1 = bytes[i * 4 + 2],
                user_nibble_2 = bytes[i * 4 + 3],
            }).ToList();
        }

        /// <summary>1件10バイト: 開始の曜日(1)・時(2)・分(2)、終了の曜日(1)・時(2)・分(2)</summary>
        static List<EpgSearchDateInfo> ReadDateList(SqlDataReader r, string column)
        {
            byte[] bytes = r[column] as byte[] ?? Array.Empty<byte>();
            return Enumerable.Range(0, bytes.Length / 10).Select(i => i * 10).Select(p => new EpgSearchDateInfo
            {
                startDayOfWeek = bytes[p],
                startHour = BitConverter.ToUInt16(bytes, p + 1),
                startMin = BitConverter.ToUInt16(bytes, p + 3),
                endDayOfWeek = bytes[p + 5],
                endHour = BitConverter.ToUInt16(bytes, p + 6),
                endMin = BitConverter.ToUInt16(bytes, p + 8),
            }).ToList();
        }

        static List<ushort> ReadUShortList(SqlDataReader r, string column)
        {
            byte[] bytes = r[column] as byte[] ?? Array.Empty<byte>();
            return Enumerable.Range(0, bytes.Length / 2).Select(i => BitConverter.ToUInt16(bytes, i * 2)).ToList();
        }

        /// <summary>EpgSearchKeyInfo の行(SELECT k.*)を、サーバーでの検索に使える形にする</summary>
        internal static EpgSearchKeyInfo ReadSearchKey(SqlDataReader r)
        {
            byte ReadFlag(string column) { return (byte)(Flag(r, r.GetOrdinal(column)) ? 1 : 0); }
            ushort ReadMinutes(string column) { return r[column] is DBNull ? (ushort)0 : Convert.ToUInt16(r[column]); }

            var key = new EpgSearchKeyInfo
            {
                andKey = Text(r, r.GetOrdinal("andKey")) ?? string.Empty,
                notKey = Text(r, r.GetOrdinal("notKey")) ?? string.Empty,
                regExpFlag = ReadFlag("regExpFlag"),
                aimaiFlag = ReadFlag("aimaiFlag"),
                titleOnlyFlag = ReadFlag("titleOnlyFlag"),
                caseFlag = ReadFlag("caseFlag"),
                serviceList = ReadServiceList(r, "serviceList"),
                contentList = ReadContentList(r, "contentList"),
                notContetFlag = ReadFlag("notContetFlag"),
                dateList = ReadDateList(r, "dateList"),
                notDateFlag = ReadFlag("notDateFlag"),
                videoList = ReadUShortList(r, "videoList"),
                audioList = ReadUShortList(r, "audioList"),
                freeCAFlag = ReadFlag("freeCAFlag"),
                chkDurationMin = ReadMinutes("chkDurationMin"),
                chkDurationMax = ReadMinutes("chkDurationMax"),
            };
            // 列は bit なので、無料のみ(1)と有料のみ(2)は isPaidOnly で区別する。isPaidOnly は後から加わった列で、無いことがある
            int paid = Enumerable.Range(0, r.FieldCount).FirstOrDefault(i => r.GetName(i) == "isPaidOnly", -1);
            if (key.freeCAFlag == 1 && 0 <= paid && Flag(r, paid)) { key.freeCAFlag = 2; }
            return key;
        }

        [McpServerTool(Name = "search_log_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("「検索ログ」(EpgTimerの検索ログタブ)の一覧。各検索ログの、名前・検索条件(キーワード、対象の放送局、ジャンル、日時、番組の長さなど。指定の無い項目は出ない)、" +
                     "検索結果の件数(状態別・未チェックの件数)、Notワードの件数を返す。何も書き込まない。" +
                     "検索ログは、これから放送される番組に録画すべきものが無いかを確かめるためのもの。件数は、既定(broadcast を省略した時)では、放送が終わっていない番組だけを数える" +
                     "(放送済みの番組は、確認しても意味がないので、含めない)。「放送終了分について」と頼まれた時だけ、broadcast=ended にする。" +
                     "検索ログは、services の放送局だけを探す(serviceCount が放送局の数。多い時は、services の代わりに、放送の種類ごとの数 servicesByNetwork を返す)。" +
                     "「検索漏れがある」「出てこない番組がある」と言われたら、まず検索条件を見て、program_search で全ての放送局を探した結果と比べる。")]
        public async Task<string> SearchLogList(
            [Description(BroadcastDescription)] string broadcast = null,
            CancellationToken ct = default)
        {
            try
            {
                ParseBroadcast(broadcast, out string broadcastFilter, out string scope, out string broadcastError);
                if (broadcastError != null) { return Out.Error(broadcastError); }

                var logs = await _db.QueryAsync(
                    "SELECT sl.ID AS logID, sl.name AS logName, sl.tabID AS logTabID, sl.lastUpdate AS logLastUpdate, k.* " +
                    "FROM searchLog sl LEFT JOIN EpgSearchKeyInfo k ON sl.EpgSearchKeyInfoID = k.ID " +
                    "ORDER BY sl.listOrder, sl.ID",
                    r => new
                    {
                        Id = Convert.ToInt64(r.GetValue(0)),
                        Name = Text(r, 1),
                        TabId = r.IsDBNull(2) ? (long?)null : Convert.ToInt64(r.GetValue(2)),
                        LastUpdate = r.IsDBNull(3) ? null : Out.Time(r.GetDateTime(3)),
                        Key = ReadSearchKey(r),
                    }, ct).ConfigureAwait(false);

                // 検索結果の件数(状態別、チェック済みか)
                var counts = await _db.QueryAsync(
                    "SELECT slr.searchLogID, slr.recodeStatus, slr.confirmed, COUNT(*) " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID " +
                    (broadcastFilter == null ? "" : "WHERE " + broadcastFilter + " ") +
                    "GROUP BY slr.searchLogID, slr.recodeStatus, slr.confirmed",
                    r => new
                    {
                        LogId = Convert.ToInt64(r.GetValue(0)),
                        Status = Convert.ToInt32(r.GetValue(1)),
                        Confirmed = Flag(r, 2),
                        Count = Convert.ToInt64(r.GetValue(3)),
                    }, ct, NowParameter()).ConfigureAwait(false);

                var notWords = await _db.QueryAsync(
                    "SELECT searchLogID, COUNT(*) FROM searchLogNotWord GROUP BY searchLogID",
                    r => new { LogId = Convert.ToInt64(r.GetValue(0)), Count = Convert.ToInt64(r.GetValue(1)) }, ct).ConfigureAwait(false);

                Dictionary<long, string> stationNames = StationNames(_srv.TryLoadChannels(out string stationError));
                var list = logs.Select(l =>
                {
                    EpgSearchKeyInfo key = l.Key;
                    var mine = counts.Where(c => c.LogId == l.Id).ToList();
                    var byStatus = new SortedDictionary<string, long>();
                    foreach (var c in mine)
                    {
                        string name = Status.Name(c.Status);
                        byStatus[name] = (byStatus.TryGetValue(name, out long v) ? v : 0) + c.Count;
                    }
                    return new
                    {
                        id = l.Id,
                        name = l.Name,
                        keyword = key.andKey,
                        notKeyword = ReserveListTools.NullIfEmpty(key.notKey),
                        regex = ReserveListTools.TrueOrNull(key.regExpFlag != 0),
                        fuzzy = ReserveListTools.TrueOrNull(key.aimaiFlag != 0),
                        titleOnly = ReserveListTools.TrueOrNull(key.titleOnlyFlag != 0),
                        caseSensitive = ReserveListTools.TrueOrNull(key.caseFlag != 0),
                        serviceCount = key.serviceList.Count,
                        services = key.serviceList.Count > ReserveListTools.MaxServices ? null : key.serviceList.Select(s => ReserveListTools.ServiceName(s, stationNames)),
                        servicesByNetwork = key.serviceList.Count <= ReserveListTools.MaxServices ? null :
                            key.serviceList.GroupBy(SrvConnection.NetworkName).ToDictionary(g => g.Key, g => g.Count()),
                        genres = ReserveListTools.NullIfEmpty(key.contentList.Select(Genre.FullName).Distinct()),
                        excludeGenres = ReserveListTools.TrueOrNull(key.contentList.Count > 0 && key.notContetFlag != 0),
                        times = ReserveListTools.NullIfEmpty(key.dateList.Select(ReserveListTools.TimeRange)),
                        excludeTimes = ReserveListTools.TrueOrNull(key.dateList.Count > 0 && key.notDateFlag != 0),
                        durationMinutes = key.chkDurationMin == 0 && key.chkDurationMax == 0 ? null : new
                        {
                            min = key.chkDurationMin == 0 ? (int?)null : key.chkDurationMin,
                            max = key.chkDurationMax == 0 ? (int?)null : key.chkDurationMax,
                        },
                        broadcastType = key.freeCAFlag == 1 ? "無料のみ" : key.freeCAFlag == 2 ? "有料のみ" : null,
                        tabId = l.TabId,
                        lastUpdate = l.LastUpdate,
                        resultTotal = mine.Sum(c => c.Count),
                        resultUnchecked = mine.Where(c => !c.Confirmed).Sum(c => c.Count),
                        resultsByStatus = byStatus,
                        notWordCount = notWords.Where(n => n.LogId == l.Id).Sum(n => n.Count),
                    };
                }).ToList();
                return Out.Json(new
                {
                    count = list.Count,
                    scope,
                    stationError,
                    searchLogs = list,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "search_log_results", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("1つの検索ログの検索結果(放送日時の順)。各番組の、状態(録画済み判定の結果。NONE=記録なし)・チェック済みか・番組名・ジャンルを返す。" +
                     "「録画済みと表示されているのに別の回では」「録画済みと表示されないのに録画済みでは」のような点検に使う。" +
                     "疑わしい番組名は rec_log_check で、録画ログとの照合を確かめられる。" +
                     "検索ログは、これから放送される番組に録画すべきものが無いかを確かめるためのもの。既定(broadcast を省略した時)では、放送が終わっていない番組だけを返す" +
                     "(放送済みの番組は、確認しても意味がないので、含めない)。「放送終了分について調べて」のように頼まれた時だけ、broadcast=ended にする。")]
        public async Task<string> SearchLogResults(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            [Description("状態で絞る。「録画完了,予約済み」のように名前で指定。記録なしだけを見るときは NONE。省略すると全て")] string status = null,
            [Description("チェック済みを除く(既定false)")] bool onlyUnchecked = false,
            [Description(ProgramFilter.TitleDescription)] string title = null,
            [Description(ProgramFilter.StationDescription)] string station = null,
            [Description(ProgramFilter.NetworkDescription)] string network = null,
            [Description(ProgramFilter.GenreDescription)] int[] genre = null,
            [Description(TimeFilter.FromDescription)] string from = null,
            [Description(TimeFilter.ToDescription)] string to = null,
            [Description(TimeFilter.DaysDescription)] string days = null,
            [Description(TimeFilter.TimeDescription)] string time = null,
            [Description(BroadcastDescription)] string broadcast = null,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            [Description("番組情報の説明文も返す(既定false。長いので、必要な時だけ)")] bool includeDescription = false,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);
                ParseBroadcast(broadcast, out string broadcastFilter, out string scope, out string broadcastError);
                if (broadcastError != null) { return Out.Error(broadcastError); }

                var where = new StringBuilder("slr.searchLogID = @logId");
                if (!string.IsNullOrWhiteSpace(status))
                {
                    // NONE(=0) を含められるよう、先に NONE を取り除いて解釈する
                    bool wantsNone = false;
                    var rest = new List<string>();
                    foreach (string word in status.Split(new[] { ',', '、', ' ', '　', '|' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (string.Equals(word, "NONE", StringComparison.OrdinalIgnoreCase) || word == "0") { wantsNone = true; }
                        else { rest.Add(word); }
                    }
                    int? mask = Status.ParseList(string.Join(",", rest), out string statusError);
                    if (statusError != null) { return Out.Error(statusError); }
                    var values = new List<string>();
                    if (wantsNone) { values.Add("0"); }
                    if (mask.HasValue && mask.Value != 0) { values.Add(Status.ToSqlInList(mask.Value)); }
                    if (values.Count > 0) { where.Append(" AND slr.recodeStatus IN (" + string.Join(",", values) + ")"); }
                }
                if (onlyUnchecked) { where.Append(" AND slr.confirmed = 0"); }
                if (broadcastFilter != null) { where.Append(" AND " + broadcastFilter); }

                List<SrvConnection.Channel> channels = _srv.TryLoadChannels(out string stationError);
                ProgramFilter filter = ProgramFilter.Create(title, station, network, genre, from, to, days, time,
                    () => channels ?? throw new InvalidOperationException("放送局で絞るには、EpgTimerSrv への接続が必要です: " + stationError));

                // 放送済みだけを見る時は、新しい方から(件数で切っても、直近のものが見える)
                bool ended = broadcastFilter != null && broadcastFilter != NotYetEnded;
                List<Row> listed = (await _db.QueryAsync(
                    "SELECT slr.ID, slr.recodeStatus, slr.confirmed, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, eei.StartTimeFlag, " +
                    ServiceColumns + (includeDescription ? ", eei.ShortInfo_text_char" : "") +
                    " FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID WHERE " + where +
                    (ended ? " ORDER BY eei.start_time DESC, slr.ID DESC" : " ORDER BY eei.start_time, slr.ID"),
                    r => new Row
                    {
                        Id = Convert.ToInt64(r.GetValue(0)),
                        Status = Convert.ToInt32(r.GetValue(1)),
                        Checked = Flag(r, 2),
                        Start = r.GetDateTime(3),
                        Title = Text(r, 4) ?? string.Empty,
                        Genre = Genre.ParseLevel1(r.GetValue(5)),
                        HasStart = Flag(r, 6),
                        ServiceKey = ReadServiceKey(r, 7),
                        Description = includeDescription ? Text(r, 10) : null,
                    }, ct,
                    new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId }, NowParameter()).ConfigureAwait(false))
                    .Where(r => filter.IsMatch(r.Title, r.HasStart ? r.Start : null, r.ServiceKey, () => r.Genre)).ToList();

                Dictionary<long, string> stationNames = StationNames(channels);
                var rows = listed.Skip(offset).Take(limit).Select(r => new
                {
                    id = r.Id,
                    status = Status.Name(r.Status),
                    @checked = r.Checked,
                    start = Out.Time(r.Start),
                    title = r.Title,
                    station = stationNames.GetValueOrDefault(r.ServiceKey),
                    genre = Genre.ToNames(r.Genre),
                    description = Out.Cut(r.Description, 400),
                }).ToList();

                return Out.Json(new
                {
                    searchLogId,
                    scope,
                    total = listed.Count,
                    offset,
                    count = rows.Count,
                    nextOffset = Out.NextOffset(listed.Count, offset, rows.Count),
                    breakdown = !Breakdown.IsNeeded(listed.Count, offset, rows.Count) ? null :
                        Breakdown.Of(listed.Select(r => (r.HasStart ? r.Start : (DateTime?)null, r.ServiceKey, r.Genre)).ToList(), listed.Select(r => r.Status)),
                    stationError,
                    results = rows,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "search_log_notwords", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("1つの検索ログの「Notワード」(検索結果から除外する語)の一覧。titleOnly=番組名だけを対象にする(単語の境界で比べる)、" +
                     "regex=正規表現。何も書き込まない。")]
        public async Task<string> SearchLogNotWords(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            CancellationToken ct = default)
        {
            try
            {
                var rows = await _db.QueryAsync(
                    "SELECT word, isTitleOnly, isRegex FROM searchLogNotWord WHERE searchLogID = @logId ORDER BY ID",
                    r => (object)new
                    {
                        word = Text(r, 0) ?? string.Empty,
                        titleOnly = Flag(r, 1) ? true : (bool?)null,
                        regex = Flag(r, 2) ? true : (bool?)null,
                    }, ct, new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId }).ConfigureAwait(false);
                return Out.Json(new { searchLogId, count = rows.Count, notWords = rows });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }
    }
}
