using EpgTimer.Common;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// 「検索ログ」の「番組名を録画ログ検索」ボタンと同じ判定を行う(状態列は書き換えない)。
    /// その判定などを使って、確認の要らない番組を「チェック済み」にすることもできる。
    /// 手順は EpgTimer の DB_SearchLog.searchTitleByRecLog と同じ: 録画ログの番組名と、
    /// 表記ゆれを吸収した照合(TitleMatcher)をする。番組名が書き換えられた再放送は、番組の説明も使って照合する。
    /// </summary>
    [McpServerToolType]
    public sealed class RecordedCheckTools
    {
        readonly EdcbDb _db;
        readonly RecLogIndex _index;
        readonly SrvConnection _srv;

        public RecordedCheckTools(EdcbDb db, RecLogIndex index, SrvConnection srv)
        {
            _db = db;
            _index = index;
            _srv = srv;
        }

        sealed class Target
        {
            public long Id;
            public DateTime Start;
            public string Title;
            public int[] Genre;
            public string Description;
            public bool HasStart;
            public long ServiceKey;
        }

        sealed class Found
        {
            public long RecLogId;
            public int Status;
            public DateTime Start;
            public string Title;
        }

        /// <summary>各番組と「同じ番組」が録画ログにあるかを調べる。あった番組だけを返す(キーは検索結果のID)。</summary>
        async Task<Dictionary<long, Found>> JudgeAsync(IEnumerable<Target> targets, CancellationToken ct)
        {
            var found = new Dictionary<long, Found>();
            List<RecEntry> index = null;
            foreach (Target target in targets)
            {
                TitleKey key = TitleMatcher.Parse(target.Title);
                if (!key.IsComparable) { continue; }
                if (index == null) { index = await _index.GetAsync(ct, reload: true).ConfigureAwait(false); }
                RecEntry e = FindSame(index, key, target.Genre, target.Description, (int)Status.SearchLogTargets);
                if (e != null)
                {
                    found[target.Id] = new Found { RecLogId = e.Id, Status = e.Status, Start = e.Start, Title = e.Title };
                }
            }
            return found;
        }

        /// <summary>
        /// 録画ログ(新しい順)から、同じ番組のうち、状態が statuses のどれかで、最も新しいもの(録画済みの同じ回があれば、それを優先)を探す。無ければ null。
        /// genre が null なら、ジャンルでは絞らない。
        /// </summary>
        internal static RecEntry FindSame(List<RecEntry> index, TitleKey key, int[] genre, string description, int statuses)
        {
            if (!key.IsComparable) { return null; }
            // EpgTimer の TitleMatcher.FindSame と同じ条件(TitleIndex.cs)
            RecEntry e = index.FirstOrDefault(x =>
                (x.Status & statuses) != 0 &&
                (genre == null || Genre.IsMatch(genre, x.Genre)) &&
                TitleMatcher.IsSame(key, x.Key));
            if (e != null)
            {
                // TitleMatcher.FindJudged と同じ条件(TitleIndex.cs)。最も新しいものが「不明」などでも、同じ回を録画していれば、そちらを採る。
                // これから放送される番組の「不明」「録画異常」は、利用者が手動で付けたものなので、そのまま採る
                if (IsRecorded(e)) { return e; }
                if ((e.Status == (int)RecStatus.不明 || e.Status == (int)RecStatus.録画異常) && DateTime.Now < e.Start) { return e; }
                RecEntry recorded = index.FirstOrDefault(x =>
                    IsRecorded(x) &&
                    (genre == null || Genre.IsMatch(genre, x.Genre)) &&
                    TitleMatcher.IsSameEpisode(key, description, x.Key, x.Description));
                if (recorded != null) { return recorded; }
            }
            // 無ければ、TitleMatcher.FindSameRerun と同じ条件(TitleIndex.cs)
            if ( TitleMatcher.IsRerunOrSelection(key))
            {
                e = index.FirstOrDefault(x =>
                    IsRecorded(x) &&
                    (genre == null || Genre.IsMatch(genre, x.Genre)) &&
                    TitleMatcher.IsSameRerun(key, description, x.Key, x.Description)) ?? e;
            }
            return e;
        }

        static bool IsRecorded(RecEntry e) { return e.Status == (int)RecStatus.録画完了 || e.Status == (int)RecStatus.視聴済み; }

        const string DefaultMarkStatuses = "予約済み,録画完了,視聴済み,無効登録";

        sealed class Candidate
        {
            public Target Target;
            public long SearchLogId;
            public string SearchLogName;
            public int Status;
        }

        [McpServerTool(Name = "search_log_mark_checked", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("検索ログの検索結果を「チェック済み」にする(データベースに書き込む。変えるのはチェックだけで、状態列は変えない)。" +
                     "「録画済みや予約済みはチェック済みにして」のように、利用者が頼んだ時だけ使う。" +
                     "ids を省略すると、放送が終わっていない未チェックの番組のうち、状態が statuses のもの" +
                     "(状態が NONE でも、録画ログ照合で statuses の状態の同じ番組が見つかるものを含む)が対象。" +
                     "apply=false(既定)は、対象を返すだけで書き込まない。利用者がチェックを頼んでいれば apply=true にする。" +
                     "matched は対象の総数で、results は、そのうちの limit 件。apply=true は、limit に関係なく、matched の全てをチェック済みにする。" +
                     "EpgTimer が開いている場合は、検索ログを読み直すよう、利用者に伝える。")]
        public async Task<string> SearchLogMarkChecked(
            [Description("true で実際にチェック済みにする。false(既定)は対象の確認だけ")] bool apply = false,
            [Description("検索ログのID。省略すると、全ての検索ログ")] long? searchLogId = null,
            [Description("対象にする状態。省略時は「" + DefaultMarkStatuses + "」。録画異常・不明は、頼まれた時だけ加える")] string statuses = null,
            [Description("この検索結果のIDだけを、状態に関係なくチェック済みにする(利用者が番組を指定した時)。指定すると searchLogId と statuses は使わない")] long[] ids = null,
            [Description("results に返す件数(1〜200、既定10)。返す件数だけで、チェックは、matched の全てに付ける")] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);
                if (ids != null)
                {
                    long[] wanted = ids.Distinct().ToArray();
                    if (!apply) { return Out.Json(new { applied = false, ids = wanted }); }
                    List<long> done = await _db.MarkCheckedAsync(wanted, ct).ConfigureAwait(false);
                    return Out.Json(new { applied = true, marked = done.Count, ids = done, notChanged = wanted.Except(done).ToArray() });
                }

                int? parsed = Status.ParseList(statuses ?? DefaultMarkStatuses, out string statusError);
                if (statusError != null) { return Out.Error(statusError); }
                int mask = parsed ?? Status.ParseList(DefaultMarkStatuses, out _).Value;

                var parameters = new List<SqlParameter> { SearchLogTools.NowParameter() };
                string logFilter = string.Empty;
                if (searchLogId.HasValue)
                {
                    logFilter = " AND slr.searchLogID = @logId";
                    parameters.Add(new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId.Value });
                }
                List<Candidate> candidates = await _db.QueryAsync(
                    "SELECT slr.ID, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, slr.searchLogID, sl.name, slr.recodeStatus, eei.ShortInfo_text_char " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID " +
                    "INNER JOIN searchLog sl ON slr.searchLogID = sl.ID " +
                    "WHERE slr.confirmed = 0 AND " + SearchLogTools.NotYetEnded + logFilter +
                    " ORDER BY sl.listOrder, sl.ID, eei.start_time, slr.ID",
                    r => new Candidate
                    {
                        Target = new Target
                        {
                            Id = Convert.ToInt64(r.GetValue(0)),
                            Start = r.GetDateTime(1),
                            Title = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                            Genre = Genre.ParseLevel1(r.GetValue(3)),
                            Description = r.IsDBNull(7) ? string.Empty : r.GetString(7),
                        },
                        SearchLogId = Convert.ToInt64(r.GetValue(4)),
                        SearchLogName = r.IsDBNull(5) ? null : r.GetString(5),
                        Status = Convert.ToInt32(r.GetValue(6)),
                    }, ct, parameters.ToArray()).ConfigureAwait(false);

                Dictionary<long, Found> found = await JudgeAsync(candidates.Where(c => c.Status == 0).Select(c => c.Target), ct).ConfigureAwait(false);

                var matched = new List<(Candidate c, int status, Found recLog)>();
                foreach (Candidate c in candidates)
                {
                    found.TryGetValue(c.Target.Id, out Found f);
                    int status = c.Status != 0 ? c.Status : (f?.Status ?? 0);
                    if ((status & mask) != 0) { matched.Add((c, status, f)); }
                }

                List<long> changed = apply && matched.Count > 0
                    ? await _db.MarkCheckedAsync(matched.Select(m => m.c.Target.Id).ToList(), ct).ConfigureAwait(false)
                    : new List<long>();

                List<(Candidate c, int status, Found recLog)> page = matched.Skip(offset).Take(limit).ToList();
                return Out.Json(new
                {
                    applied = apply,
                    scope = "放送が終わっていない未チェックの番組だけ",
                    matched = matched.Count,
                    marked = apply ? changed.Count : (int?)null,
                    remainingUnchecked = candidates.Count - matched.Count,
                    offset,
                    count = page.Count,
                    nextOffset = Out.NextOffset(matched.Count, offset, page.Count),
                    results = page.Select(m => new
                    {
                        id = m.c.Target.Id,
                        searchLogId = m.c.SearchLogId,
                        searchLog = m.c.SearchLogName,
                        start = Out.Time(m.c.Target.Start),
                        title = m.c.Target.Title,
                        status = Status.Name(m.status),
                        // 録画ログ照合で状態が分かった番組は、根拠の録画を示す
                        recLog = m.recLog == null ? null : new { id = m.recLog.RecLogId, start = Out.Time(m.recLog.Start), title = m.recLog.Title },
                    }).ToList(),
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "search_log_check_recorded", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("1つの検索ログについて、EpgTimerの「番組名を録画ログ検索」ボタンと同じ判定をして、結果を返す(何も書き込まないので、" +
                     "検索ログの状態列は変わらない)。「録画済みを除いて」「録画済みか確認して」と頼まれた時は、このツールを使う。" +
                     "判定の対象は、ボタンと同じく、未チェックで状態が「記録なし(NONE)」の番組だけ。状態が付くと、録画ログに同じ番組がある。" +
                     "ただし、状態が「予約済み」「録画異常」「無効登録」「不明」のものは、録画できているとは限らない。" +
                     "既定では、放送が終わっていない番組だけを対象にする。")]
        public async Task<string> SearchLogCheckRecorded(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            [Description("返す番組。found=状態が付くものだけ(既定)、notFound=記録なしのままのものだけ、all=全て")] string show = "found",
            [Description(ProgramFilter.TitleDescription)] string title = null,
            [Description(ProgramFilter.StationDescription)] string station = null,
            [Description(ProgramFilter.NetworkDescription)] string network = null,
            [Description(ProgramFilter.GenreDescription)] int[] genre = null,
            [Description(TimeFilter.FromDescription)] string from = null,
            [Description(TimeFilter.ToDescription)] string to = null,
            [Description(TimeFilter.DaysDescription)] string days = null,
            [Description(TimeFilter.TimeDescription)] string time = null,
            [Description("対象にする番組。notEnded=放送が終わっていない番組だけ(既定)、ended=放送が終わった番組だけ(頼まれた時だけ)、all=全て")] string broadcast = null,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);
                string show1 = (show ?? "").Trim().ToLowerInvariant();
                if (show1.Length == 0) { show1 = "found"; }
                if (show1 != "found" && show1 != "notfound" && show1 != "all")
                {
                    return Out.Error("show は found / notFound / all のどれかで指定してください: " + show);
                }
                SearchLogTools.ParseBroadcast(broadcast, out string broadcastFilter, out string scope, out string broadcastError);
                if (broadcastError != null) { return Out.Error(broadcastError); }

                List<SrvConnection.Channel> channels = _srv.TryLoadChannels(out string stationError);
                ProgramFilter filter = ProgramFilter.Create(title, station, network, genre, from, to, days, time,
                    () => channels ?? throw new InvalidOperationException("放送局で絞るには、EpgTimerSrv への接続が必要です: " + stationError));

                List<Target> targets = (await _db.QueryAsync(
                    "SELECT slr.ID, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo, eei.ShortInfo_text_char, eei.StartTimeFlag, " + SearchLogTools.ServiceColumns + " " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID " +
                    "WHERE slr.searchLogID = @logId AND slr.confirmed = 0 AND slr.recodeStatus = 0" +
                    (broadcastFilter == null ? "" : " AND " + broadcastFilter) +
                    " ORDER BY eei.start_time, slr.ID",
                    r => new Target
                    {
                        Id = Convert.ToInt64(r.GetValue(0)),
                        Start = r.GetDateTime(1),
                        Title = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                        Genre = Genre.ParseLevel1(r.GetValue(3)),
                        Description = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                        HasStart = SearchLogTools.Flag(r, 5),
                        ServiceKey = SearchLogTools.ReadServiceKey(r, 6),
                    }, ct,
                    new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId },
                    SearchLogTools.NowParameter()).ConfigureAwait(false))
                    .Where(t => filter.IsMatch(t.Title, t.HasStart ? t.Start : null, t.ServiceKey, () => t.Genre)).ToList();

                Dictionary<long, Found> found = await JudgeAsync(targets, ct).ConfigureAwait(false);

                var countsByStatus = new SortedDictionary<string, int>();
                foreach (Found f in found.Values)
                {
                    string name = Status.Name(f.Status);
                    countsByStatus[name] = (countsByStatus.TryGetValue(name, out int v) ? v : 0) + 1;
                }

                List<Target> listed = targets.Where(t => show1 == "all" || (show1 == "found" ? found.ContainsKey(t.Id) : !found.ContainsKey(t.Id))).ToList();
                Dictionary<long, string> stationNames = SearchLogTools.StationNames(channels);
                var rows = listed.Skip(offset).Take(limit).Select(t =>
                {
                    found.TryGetValue(t.Id, out Found f);
                    return new
                    {
                        id = t.Id,
                        start = Out.Time(t.Start),
                        title = t.Title,
                        station = stationNames.GetValueOrDefault(t.ServiceKey),
                        status = f == null ? "NONE" : Status.Name(f.Status),
                        noGenre = t.Genre.Length == 0 ? true : (bool?)null,
                        recLog = f == null ? null : new { id = f.RecLogId, start = Out.Time(f.Start), title = f.Title },
                    };
                }).ToList();

                return Out.Json(new
                {
                    searchLogId,
                    scope,
                    judged = targets.Count,
                    found = found.Count,
                    notFound = targets.Count - found.Count,
                    noGenre = targets.Count(t => t.Genre.Length == 0),
                    foundByStatus = countsByStatus,
                    show = show1 == "notfound" ? "notFound" : show1,
                    total = listed.Count,
                    offset,
                    count = rows.Count,
                    nextOffset = Out.NextOffset(listed.Count, offset, rows.Count),
                    breakdown = !Breakdown.IsNeeded(listed.Count, offset, rows.Count) ? null :
                        Breakdown.Of(listed.Select(t => (t.HasStart ? t.Start : (DateTime?)null, t.ServiceKey, t.Genre)).ToList()),
                    stationError,
                    results = rows,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }
    }
}
