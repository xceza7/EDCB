using EpgTimer.Common;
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
    /// <summary>録画ログの1件(タイトルの比較用に、解析済みのキーを持つ)</summary>
    public sealed class RecEntry
    {
        public long Id;
        public int Status;
        public DateTime Start;
        public string Title;
        public int[] Genre;
        public TitleKey Key;
        /// <summary>番組の説明(ShortInfo)。番組名が書き換えられた再放送の判定だけに使う</summary>
        public string Description;
    }

    /// <summary>
    /// 録画ログの全件の、タイトル一覧。毎回読むと遅いので、短い間だけ覚えておく。
    /// 新しい順(EpgTimerの loadTitleIndex と同じ並び)。
    /// </summary>
    public sealed class RecLogIndex
    {
        readonly EdcbDb _db;
        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        List<RecEntry> _entries;
        DateTime _loadedAt = DateTime.MinValue;
        static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

        public RecLogIndex(EdcbDb db) { _db = db; }

        public async Task<List<RecEntry>> GetAsync(CancellationToken ct, bool reload = false)
        {
            await _lock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (reload || _entries == null || Ttl < DateTime.UtcNow - _loadedAt)
                {
                    // コメント・録画ファイルのパスは読まない
                    _entries = await _db.QueryAsync(
                        "SELECT rl.ID, rl.recodeStatus, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, eei.ShortInfo_text_char " +
                        "FROM recLog rl INNER JOIN EpgEventInfo eei ON rl.epgEventInfoID = eei.ID " +
                        "ORDER BY eei.start_time DESC",
                        r =>
                        {
                            string title = r.IsDBNull(3) ? string.Empty : r.GetString(3);
                            return new RecEntry
                            {
                                Id = Convert.ToInt64(r.GetValue(0)),
                                Status = Convert.ToInt32(r.GetValue(1)),
                                Start = r.GetDateTime(2),
                                Title = title,
                                Genre = Genre.ParseLevel1(r.GetValue(4)),
                                Key = TitleMatcher.Parse(title),
                                Description = r.IsDBNull(5) ? string.Empty : r.GetString(5),
                            };
                        }, ct).ConfigureAwait(false);
                    _loadedAt = DateTime.UtcNow;
                }
                return _entries;
            }
            finally
            {
                _lock.Release();
            }
        }
    }

    [McpServerToolType]
    public sealed class RecLogTools
    {
        readonly EdcbDb _db;
        readonly RecLogIndex _index;

        public RecLogTools(EdcbDb db, RecLogIndex index)
        {
            _db = db;
            _index = index;
        }

        static object Brief(RecEntry e)
        {
            return new { id = e.Id, status = Status.Name(e.Status), start = Out.Time(e.Start), title = e.Title };
        }

        [McpServerTool(Name = "rec_log_check", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("録画済み判定の確認。番組名から、EpgTimerの「番組名を録画ログ検索」(TitleMatcherによる、表記ゆれを吸収した判定)が、" +
                     "録画ログのどの番組と「同じ番組」とみなすかを返す。判定が正しいかを人間やAIが点検するための道具で、何も書き込まない。" +
                     "matches=同じ番組とみなされたもの(新しい順)。similarButDifferent=番組名が近いのに別の回とみなされたもの(誤って別の回とされていないかの点検用)。" +
                     "番組名だけで判定する。番組の説明も使う判定(番組名が書き換えられた再放送)は含まない。" +
                     "検索ログの番組が録画済みかを調べる時は、ボタンと同じ対象を判定する search_log_check_recorded を使う。")]
        public async Task<string> RecLogCheck(
            [Description("確認する番組名(EPGの番組名そのまま。[新][字]などの記号も付けたままでよい)")] string title,
            [Description("番組のジャンル(大分類の番号の配列。" + Genre.Numbers + ")。省略すると、ジャンルでは絞らない")] int[] genre = null,
            [Description("matches と similarButDifferent に載せる、それぞれの最大件数(1〜50、既定5)")] int maxCandidates = 5,
            CancellationToken ct = default)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(title)) { return Out.Error("番組名を指定してください。"); }
                maxCandidates = Out.Clamp(maxCandidates, 1, 50);
                TitleKey query = TitleMatcher.Parse(title);
                if (!query.IsComparable)
                {
                    return Out.Json(new
                    {
                        query = new { title, key = Out.Key(query) },
                        comparable = false,
                        message = "この番組名は、記号などを除くと名前が残らないため、判定に使えません(EpgTimerでも「録画済み」にはなりません)。",
                    });
                }

                List<RecEntry> index = await _index.GetAsync(ct).ConfigureAwait(false);
                int[] queryGenre = (genre == null || genre.Length == 0) ? null : genre;
                var matches = new List<object>();
                var similar = new List<object>();
                int matchCount = 0, cancelledMatchCount = 0, genreRejectedSameSeries = 0;
                RecEntry first = RecordedCheckTools.FindSame(index, query, queryGenre, null, (int)Status.SearchLogTargets);
                foreach (RecEntry e in index)
                {
                    bool isSame = TitleMatcher.IsSame(query, e.Key);
                    // EpgTimer の TitleMatcher.FindSame と同じ順序・同じ条件(TitleIndex.cs)。
                    // 放送中止の記録は録画していないので、根拠にしない
                    if ((e.Status & (int)Status.SearchLogTargets) == 0)
                    {
                        if (isSame) { cancelledMatchCount++; }
                        continue;
                    }
                    if (queryGenre != null && !Genre.IsMatch(queryGenre, e.Genre))
                    {
                        if (IsNearSeries(query, e.Key)) { genreRejectedSameSeries++; }
                        continue;
                    }
                    if (isSame)
                    {
                        matchCount++;
                        if (matches.Count < maxCandidates) { matches.Add(Brief(e)); }
                    }
                    else if (similar.Count < maxCandidates && IsNearSeries(query, e.Key))
                    {
                        similar.Add(new
                        {
                            id = e.Id,
                            status = Status.Name(e.Status),
                            start = Out.Time(e.Start),
                            title = e.Title,
                            key = Out.Key(e.Key),
                        });
                    }
                }

                return Out.Json(new
                {
                    query = new { title, genre = queryGenre, key = Out.Key(query) },
                    judgedRecorded = first != null,
                    judgedAs = first == null ? null : Brief(first),
                    matchCount,
                    matches,
                    similarButDifferent = similar,
                    cancelledMatchesIgnored = cancelledMatchCount == 0 ? (int?)null : cancelledMatchCount,
                    sameSeriesRejectedByGenre = genreRejectedSameSeries == 0 ? (int?)null : genreRejectedSameSeries,
                    scope = "録画ログ " + index.Count + " 件を照合",
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        /// <summary>番組名が近いか(シリーズ名が同じ、または一方がもう一方で始まる)。点検用の候補を出すために使う</summary>
        static bool IsNearSeries(TitleKey a, TitleKey b)
        {
            if (!a.IsComparable || !b.IsComparable) { return false; }
            if (a.Series == b.Series) { return true; }
            string shorter = a.Series.Length <= b.Series.Length ? a.Series : b.Series;
            string longer = a.Series.Length <= b.Series.Length ? b.Series : a.Series;
            return 2 <= shorter.Length && longer.StartsWith(shorter, StringComparison.Ordinal);
        }

        [McpServerTool(Name = "rec_log_search", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("録画ログを、番組名・番組の説明・状態・放送日で検索する(新しい順)。過去のニュースの見出しや、番組の内容から探す時は keyword、番組名だけから探す時は title。" +
                     "どちらもSQLの部分一致で、表記ゆれは吸収しないので、言い換えを「|」で並べるとよい。" +
                     "表記ゆれを吸収した「同じ番組」の判定は rec_log_check を使う。コメントと録画ファイルのパスは返さない。")]
        public async Task<string> RecLogSearch(
            [Description("番組名に含まれる語。空白で区切ると、全てを含むもの(AND)。省略可")] string title = null,
            [Description("番組名・説明・詳細情報(番組内容、出演者など)のどれかに含まれる語。空白で区切ると、全てを含むもの。「|」で区切ると、どれかを含むもの。title と両方を指定すると、両方に合うもの。省略可")] string keyword = null,
            [Description("false で、keyword を、番組名と説明だけから探す。詳細情報の、毎回同じ番組紹介に当たって、件数が多すぎる時に使う。既定 true")] bool searchDetail = true,
            [Description("状態。「録画完了,視聴済み」のように名前で指定(予約済み/録画完了/視聴済み/録画異常/無効登録/不明/放送中止)。省略すると全て")] string status = null,
            [Description("この日以降(例: 2026-12-01)。省略可")] string from = null,
            [Description("この日より前(例: 2026-12-18)。省略可")] string to = null,
            [Description("true で、番組の説明も返す(既定 false)。keyword で探した時に、どこに当たったかや、ニュースの見出しを見るのに使う")] bool includeDescription = false,
            [Description("true で、番組の詳細情報(番組内容、出演者など)も返す(既定 false。長いので、説明を見ても分からない時だけ)。無い番組には付かない")] bool includeDetail = false,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);
                int? mask = Status.ParseList(status, out string statusError);
                if (statusError != null) { return Out.Error(statusError); }

                var where = new StringBuilder("1=1");
                var parameters = new List<SqlParameter>();
                if (!string.IsNullOrWhiteSpace(title))
                {
                    int n = 0;
                    foreach (string word in title.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string name = "@w" + n++;
                        where.Append(" AND eei.ShortInfo_event_name LIKE " + name + " ESCAPE '\\'");
                        parameters.Add(new SqlParameter(name, SqlDbType.NVarChar, 400) { Value = Out.LikePattern(word) });
                    }
                }
                if (!string.IsNullOrWhiteSpace(keyword))
                {
                    string condition = KeywordCondition(keyword, searchDetail, parameters);
                    if (condition == null) { return Out.Error("keyword に、検索する語がありません。"); }
                    where.Append(" AND " + condition);
                }
                if (mask.HasValue)
                {
                    where.Append(" AND rl.recodeStatus IN (" + Status.ToSqlInList(mask.Value) + ")");
                }
                if (!string.IsNullOrWhiteSpace(from))
                {
                    if (!DateTime.TryParse(from, out DateTime fromTime)) { return Out.Error("from は日付で指定してください(例: 2026-12-01)。"); }
                    where.Append(" AND eei.start_time >= @from");
                    parameters.Add(new SqlParameter("@from", SqlDbType.DateTime) { Value = fromTime });
                }
                if (!string.IsNullOrWhiteSpace(to))
                {
                    if (!DateTime.TryParse(to, out DateTime toTime)) { return Out.Error("to は日付で指定してください(例: 2026-12-18)。"); }
                    where.Append(" AND eei.start_time < @to");
                    parameters.Add(new SqlParameter("@to", SqlDbType.DateTime) { Value = toTime });
                }

                string from1 = "FROM recLog rl INNER JOIN EpgEventInfo eei ON rl.epgEventInfoID = eei.ID WHERE " + where;
                long total = await _db.ScalarAsync("SELECT COUNT(*) " + from1, ct, Clone(parameters)).ConfigureAwait(false);

                object breakdown = null;
                if (Breakdown.IsNeeded(total, offset, limit))
                {
                    var counts = await _db.QueryAsync(
                        "SELECT rl.recodeStatus, CONVERT(date, eei.start_time), COUNT(*) " + from1 + " GROUP BY rl.recodeStatus, CONVERT(date, eei.start_time)",
                        r => (Status: Convert.ToInt32(r.GetValue(0)), Date: r.GetDateTime(1), Count: Convert.ToInt32(r.GetValue(2))), ct, Clone(parameters)).ConfigureAwait(false);
                    breakdown = Breakdown.Create(Breakdown.Dates(counts.Select(c => (c.Date, c.Count))), null, null, Breakdown.Statuses(counts.Select(c => (c.Status, c.Count))));
                }

                parameters.Add(new SqlParameter("@offset", SqlDbType.Int) { Value = offset });
                parameters.Add(new SqlParameter("@limit", SqlDbType.Int) { Value = limit });
                var rows = await _db.QueryAsync(
                    "SELECT rl.ID, rl.recodeStatus, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, eei.ShortInfo_text_char, eei.ExtInfo_text_char " + from1 +
                    " ORDER BY eei.start_time DESC, rl.ID DESC OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY",
                    r => (object)new
                    {
                        id = Convert.ToInt64(r.GetValue(0)),
                        status = Status.Name(Convert.ToInt32(r.GetValue(1))),
                        start = Out.Time(r.GetDateTime(2)),
                        title = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                        genre = Genre.ToNames(Genre.ParseLevel1(r.GetValue(4))),
                        description = includeDescription && !r.IsDBNull(5) ? Out.Cut(r.GetString(5), 400) : null,
                        detail = includeDetail && !r.IsDBNull(6) ? Out.Detail(r.GetString(6)) : null,
                    }, ct, parameters.ToArray()).ConfigureAwait(false);

                return Out.Json(new { total, offset, count = rows.Count, nextOffset = Out.NextOffset(total, offset, rows.Count), breakdown, results = rows });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "rec_log_get", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("録画ログ1件の詳細(番組名・状態・放送日時・ジャンル・放送局ID、番組名をTitleMatcherが分解した結果)を返す。" +
                     "コメントと録画ファイルのパスは返さない。")]
        public async Task<string> RecLogGet(
            [Description("録画ログのID(rec_log_search などで得られる id)")] long id,
            [Description("番組情報の説明文も返す(既定false。長いので、必要な時だけ)")] bool includeDescription = false,
            CancellationToken ct = default)
        {
            try
            {
                var rows = await _db.QueryAsync(
                    "SELECT rl.ID, rl.recodeStatus, rl.epgAllowOverWrite, rl.lastUpdate, " +
                    "eei.original_network_id, eei.transport_stream_id, eei.service_id, eei.event_id, " +
                    "eei.start_time, eei.DurationFlag, eei.durationSec, eei.ShortInfo_event_name, eei.ContentInfo, eei.ShortInfo_text_char " +
                    "FROM recLog rl INNER JOIN EpgEventInfo eei ON rl.epgEventInfoID = eei.ID WHERE rl.ID = @id",
                    r =>
                    {
                        string title = r.IsDBNull(11) ? string.Empty : r.GetString(11);
                        bool hasDuration = !r.IsDBNull(9) && Convert.ToInt32(r.GetValue(9)) != 0;
                        return (object)new
                        {
                            id = Convert.ToInt64(r.GetValue(0)),
                            status = Status.Name(Convert.ToInt32(r.GetValue(1))),
                            epgAutoUpdate = r.IsDBNull(2) ? (bool?)null : Convert.ToBoolean(r.GetValue(2)),
                            lastUpdate = r.IsDBNull(3) ? null : Out.Time(r.GetDateTime(3)),
                            ids = EventIds.Read(r, 4),
                            start = Out.Time(r.GetDateTime(8)),
                            durationMinutes = hasDuration && !r.IsDBNull(10) ? Convert.ToInt32(r.GetValue(10)) / 60 : (int?)null,
                            title,
                            titleKey = Out.Key(TitleMatcher.Parse(title)),
                            genre = Genre.ToNames(Genre.ParseLevel1(r.GetValue(12))),
                            description = includeDescription && !r.IsDBNull(13) ? Out.Cut(r.GetString(13), 400) : null,
                        };
                    }, ct, new SqlParameter("@id", SqlDbType.BigInt) { Value = id }).ConfigureAwait(false);
                if (rows.Count == 0) { return Out.Error("ID " + id + " の録画ログはありません。"); }
                return Out.Json(rows[0]);
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        /// <summary>
        /// 番組名・説明・詳細情報(searchDetail の時だけ)のどれかに、検索語を含む条件。空白で区切ると AND、「|」で区切ると OR。検索語が1つも無ければ null。
        /// 対象の列は、EpgTimer の「録画ログ」タブの検索の「番組名」と「番組内容」と同じ
        /// </summary>
        static string KeywordCondition(string keyword, bool searchDetail, List<SqlParameter> parameters)
        {
            var columns = new List<string> { "eei.ShortInfo_event_name", "eei.ShortInfo_text_char" };
            if (searchDetail) { columns.Add("eei.ExtInfo_text_char"); }
            int n = 0;
            var groups = new List<string>();
            foreach (string group in keyword.Split('|', '｜'))
            {
                var words = new List<string>();
                foreach (string word in group.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string name = "@k" + n++;
                    words.Add("(" + string.Join(" OR ", columns.Select(c => c + " LIKE " + name + " ESCAPE '\\'")) + ")");
                    parameters.Add(new SqlParameter(name, SqlDbType.NVarChar, 400) { Value = Out.LikePattern(word) });
                }
                if (words.Count != 0) { groups.Add("(" + string.Join(" AND ", words) + ")"); }
            }
            return groups.Count == 0 ? null : "(" + string.Join(" OR ", groups) + ")";
        }

        /// <summary>COUNT用に、パラメータを複製する(1つのSqlParameterを2つのコマンドで使い回せないため)</summary>
        static SqlParameter[] Clone(List<SqlParameter> parameters)
        {
            return parameters.Select(p => new SqlParameter(p.ParameterName, p.SqlDbType, p.Size) { Value = p.Value }).ToArray();
        }
    }
}
