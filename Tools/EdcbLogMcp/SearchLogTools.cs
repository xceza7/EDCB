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
        const int MaxLimit = 200;
        readonly EdcbDb _db;

        public SearchLogTools(EdcbDb db)
        {
            _db = db;
        }

        static bool Flag(SqlDataReader r, int ordinal)
        {
            return !r.IsDBNull(ordinal) && Convert.ToBoolean(r.GetValue(ordinal));
        }

        static string Text(SqlDataReader r, int ordinal)
        {
            return r.IsDBNull(ordinal) ? null : r.GetString(ordinal);
        }

        [McpServerTool(Name = "search_log_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("「検索ログ」(EpgTimerの検索ログタブ)の一覧。各検索ログの、名前・検索キーワード・除外キーワード、" +
                     "検索結果の件数(状態別・未チェックの件数)、Notワードの件数を返す。何も書き込まない。")]
        public async Task<string> SearchLogList(CancellationToken ct = default)
        {
            try
            {
                var logs = await _db.QueryAsync(
                    "SELECT sl.ID, sl.name, sl.tabID, sl.lastUpdate, k.andKey, k.notKey, k.regExpFlag, k.titleOnlyFlag " +
                    "FROM searchLog sl LEFT JOIN EpgSearchKeyInfo k ON sl.EpgSearchKeyInfoID = k.ID " +
                    "ORDER BY sl.listOrder, sl.ID",
                    r => new
                    {
                        Id = Convert.ToInt64(r.GetValue(0)),
                        Name = Text(r, 1),
                        TabId = r.IsDBNull(2) ? (long?)null : Convert.ToInt64(r.GetValue(2)),
                        LastUpdate = r.IsDBNull(3) ? null : Out.Time(r.GetDateTime(3)),
                        AndKey = Text(r, 4),
                        NotKey = Text(r, 5),
                        Regex = Flag(r, 6),
                        TitleOnly = Flag(r, 7),
                    }, ct).ConfigureAwait(false);

                // 検索結果の件数(状態別、チェック済みか)
                var counts = await _db.QueryAsync(
                    "SELECT searchLogID, recodeStatus, confirmed, COUNT(*) FROM searchLogResult GROUP BY searchLogID, recodeStatus, confirmed",
                    r => new
                    {
                        LogId = Convert.ToInt64(r.GetValue(0)),
                        Status = Convert.ToInt32(r.GetValue(1)),
                        Confirmed = Flag(r, 2),
                        Count = Convert.ToInt64(r.GetValue(3)),
                    }, ct).ConfigureAwait(false);

                var notWords = await _db.QueryAsync(
                    "SELECT searchLogID, COUNT(*) FROM searchLogNotWord GROUP BY searchLogID",
                    r => new { LogId = Convert.ToInt64(r.GetValue(0)), Count = Convert.ToInt64(r.GetValue(1)) }, ct).ConfigureAwait(false);

                var list = logs.Select(l =>
                {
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
                        keyword = l.AndKey,
                        notKeyword = string.IsNullOrEmpty(l.NotKey) ? null : l.NotKey,
                        regex = l.Regex ? true : (bool?)null,
                        titleOnly = l.TitleOnly ? true : (bool?)null,
                        tabId = l.TabId,
                        lastUpdate = l.LastUpdate,
                        resultTotal = mine.Sum(c => c.Count),
                        resultUnchecked = mine.Where(c => !c.Confirmed).Sum(c => c.Count),
                        resultsByStatus = byStatus,
                        notWordCount = notWords.Where(n => n.LogId == l.Id).Sum(n => n.Count),
                    };
                }).ToList();
                return Out.Json(new { count = list.Count, searchLogs = list });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "search_log_results", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("1つの検索ログの検索結果(放送日時の順)。各番組の、状態(録画済み判定の結果。NONE=記録なし)・チェック済みか・番組名・ジャンルを返す。" +
                     "「録画済みと表示されているのに別の回では」「録画済みと表示されないのに録画済みでは」のような点検に使う。" +
                     "疑わしい番組名は rec_log_check で、録画ログとの照合を確かめられる。")]
        public async Task<string> SearchLogResults(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            [Description("状態で絞る。「録画完了,予約済み」のように名前で指定。記録なしだけを見るときは NONE。省略すると全て")] string status = null,
            [Description("チェック済みを除く(既定false)")] bool onlyUnchecked = false,
            [Description("件数(1〜200、既定50)")] int limit = 50,
            [Description("読み飛ばす件数(既定0)")] int offset = 0,
            [Description("番組情報の説明文も返す(既定false。長いので、必要な時だけ)")] bool includeDescription = false,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, MaxLimit);
                offset = Math.Max(0, offset);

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

                string from1 = "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID WHERE " + where;
                var countParams = new[] { new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId } };
                long total = await _db.ScalarAsync("SELECT COUNT(*) " + from1, ct, countParams).ConfigureAwait(false);

                var rows = await _db.QueryAsync(
                    "SELECT slr.ID, slr.recodeStatus, slr.confirmed, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, eei.ShortInfo_text_char " +
                    from1 + " ORDER BY eei.start_time, slr.ID OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY",
                    r => (object)new
                    {
                        id = Convert.ToInt64(r.GetValue(0)),
                        status = Status.Name(Convert.ToInt32(r.GetValue(1))),
                        @checked = Flag(r, 2),
                        start = Out.Time(r.GetDateTime(3)),
                        title = Text(r, 4) ?? string.Empty,
                        genre = Genre.ToNames(Genre.ParseLevel1(r.GetValue(5))),
                        description = includeDescription ? Out.Cut(Text(r, 6), 400) : null,
                    }, ct,
                    new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId },
                    new SqlParameter("@offset", SqlDbType.Int) { Value = offset },
                    new SqlParameter("@limit", SqlDbType.Int) { Value = limit }).ConfigureAwait(false);

                return Out.Json(new { searchLogId, total, offset, count = rows.Count, results = rows });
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
